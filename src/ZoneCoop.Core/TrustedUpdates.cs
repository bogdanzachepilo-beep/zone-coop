using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace ZoneCoop;

public sealed class TrustedUpdates(string publicKeyPem, HttpClient http, TimeSpan? networkIdleTimeout = null)
{
    private TimeSpan NetworkIdleTimeout => networkIdleTimeout ?? TimeSpan.FromSeconds(20);
    public const long MaxArtifactBytes = 512L * 1024 * 1024;
    public static Version VersionOf(string text) => Version.TryParse(text, out var value) && value.Build >= 0 && value.Revision < 0
        ? value : throw new InvalidDataException("Некоректний номер версії.");
    public static bool IsHash(string value) => Regex.IsMatch(value, "\\A[0-9a-fA-F]{64}\\z");
    public static string Hash(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }
    public static Uri Https(string value)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme != "https" || uri.UserInfo.Length > 0 || uri.Fragment.Length > 0)
            throw new InvalidDataException("Адреса оновлень має бути HTTPS без пароля в посиланні.");
        return uri;
    }
    public VerifiedChannel Verify(byte[] payload, string signature, Uri? origin = null, string? localDirectory = null)
    {
        if (payload.Length is 0 or > 65536 || signature.Length > 2048) throw new InvalidDataException("Пошкоджений опис оновлення.");
        using var rsa = RSA.Create(); rsa.ImportFromPem(publicKeyPem);
        byte[] sig;
        try { sig = Convert.FromBase64String(signature.Trim()); }
        catch (FormatException) { throw new InvalidDataException("Підпис оновлення пошкоджений."); }
        if (!rsa.VerifyData(payload, sig, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1)) throw new InvalidDataException("Оновлення не має правильного підпису Zone Coop.");
        var channel = Json.Read<Channel>(Encoding.UTF8.GetString(payload));
        if (channel.Schema != 1 || channel.Product != "zone-coop") throw new InvalidDataException("Цей пакет призначений для іншого лаунчера.");
        VersionOf(channel.GameVersion); VersionOf(channel.MinimumLauncherVersion); GameFiles.ValidateServer(channel.Server);
        CheckArtifact(channel.Package);
        if (channel.Launcher is not null) { CheckArtifact(channel.Launcher); VersionOf(channel.Launcher.Version ?? ""); }
        if (channel.Installation is not null) CheckArtifact(channel.Installation);
        if (channel.Content is not null) CheckArtifact(channel.Content);
        return new(channel, payload, signature.Trim(), origin, localDirectory);
    }
    private static void CheckArtifact(Artifact artifact)
    {
        if (!IsHash(artifact.Sha256) || artifact.Bytes is <= 0 or > MaxArtifactBytes || string.IsNullOrWhiteSpace(artifact.Url))
            throw new InvalidDataException("Некоректний файл у списку оновлення.");
    }
    public VerifiedChannel LoadLocal(string folder) => Verify(File.ReadAllBytes(Path.Combine(folder, "channel.json")), File.ReadAllText(Path.Combine(folder, "channel.sig")), localDirectory: Path.GetFullPath(folder));
    public async Task<VerifiedChannel> LoadOnlineAsync(string url, CancellationToken token)
    {
        var uri = Https(url);
        var payload = await SmallAsync(uri, 65536, token);
        var signature = Encoding.ASCII.GetString(await SmallAsync(new Uri(uri, "channel.sig"), 2048, token));
        return Verify(payload, signature, uri);
    }
    private async Task<byte[]> SmallAsync(Uri url, int max, CancellationToken token)
    {
        using var response = await GetAsync(url, token); response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength > max) throw new InvalidDataException("Опис оновлення завеликий.");
        await using var stream = await response.Content.ReadAsStreamAsync(token);
        using var output = new MemoryStream(); var buffer = new byte[4096];
        int read; while ((read = await ReadNetworkAsync(stream, buffer, token)) > 0) { if (output.Length + read > max) throw new InvalidDataException("Опис оновлення завеликий."); output.Write(buffer, 0, read); }
        return output.ToArray();
    }
    private async Task<HttpResponseMessage> GetAsync(Uri uri, CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(NetworkIdleTimeout);
        try { return await http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, deadline.Token); }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { throw new TimeoutException("Сервер оновлень не відповідає. Можна повторити пізніше або відкрити пакет з диска."); }
    }
    private async Task<int> ReadNetworkAsync(Stream stream, Memory<byte> buffer, CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(NetworkIdleTimeout);
        try { return await stream.ReadAsync(buffer, deadline.Token); }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { throw new TimeoutException("Завантаження призупинилося: немає даних від сервера. Попередні файли збережені."); }
    }
    public async Task<string> FetchAsync(VerifiedChannel channel, Artifact artifact, string cache, IProgress<int>? progress, CancellationToken token, bool localOnly = false)
    {
        token.ThrowIfCancellationRequested(); CheckArtifact(artifact); Directory.CreateDirectory(cache);
        var final = Path.Combine(cache, artifact.Sha256.ToLowerInvariant() + ".download");
        if (File.Exists(final) && Matches(final, artifact)) { progress?.Report(100); return final; }
        var temp = final + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            if (channel.LocalDirectory is not null)
            {
                if (Path.GetFileName(artifact.Url) != artifact.Url || artifact.Url.Contains(':')) throw new InvalidDataException("Некоректне ім'я локального пакета.");
                File.Copy(Path.Combine(channel.LocalDirectory, artifact.Url), temp);
            }
            else
            {
                if (localOnly) throw new FileNotFoundException("Пакет ще не завантажений. Відкрийте стартовий ZIP з диска або завантажте його у вкладці «Завантаження».");
                var uri = Uri.TryCreate(artifact.Url, UriKind.Absolute, out var absolute) ? Https(absolute.ToString()) : Https(new Uri(channel.Origin!, artifact.Url).ToString());
                using var response = await GetAsync(uri, token); response.EnsureSuccessStatusCode();
                if (response.Content.Headers.ContentLength is long length && length != artifact.Bytes) throw new InvalidDataException("Розмір оновлення не збігається з підписаним описом.");
                await using var source = await response.Content.ReadAsStreamAsync(token);
                await using (var target = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, true))
                {
                    var buffer = new byte[65536]; long total = 0; int read;
                    while ((read = await ReadNetworkAsync(source, buffer, token)) > 0)
                    {
                        total += read; if (total > artifact.Bytes) throw new InvalidDataException("Завантаження перевищило очікуваний розмір.");
                        await target.WriteAsync(buffer.AsMemory(0, read), token); progress?.Report((int)(total * 100 / artifact.Bytes));
                    }
                }
            }
            token.ThrowIfCancellationRequested();
            if (!Matches(temp, artifact)) throw new InvalidDataException("Файл завантажився не повністю або пошкоджений. Попередні файли гри збережені.");
            File.Move(temp, final, true); progress?.Report(100); return final;
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
    public static bool Matches(string path, Artifact artifact) => new FileInfo(path).Length == artifact.Bytes && Hash(path).Equals(artifact.Sha256, StringComparison.OrdinalIgnoreCase);
    public static string Extract(string zip, string stagingParent)
    {
        Directory.CreateDirectory(stagingParent);
        var root = Path.Combine(Path.GetFullPath(stagingParent), Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase); long total = 0;
        using var archive = ZipFile.OpenRead(zip);
        if (archive.Entries.Count is 0 or > 6000) throw new InvalidDataException("Неприпустимий архів оновлення.");
        foreach (var entry in archive.Entries)
        {
            var name = entry.FullName;
            if (name.Contains('\\') || name.Contains(':') || name.StartsWith('/') || name.Split('/').Any(part => part is "." or "..") || !names.Add(name.TrimEnd('/'))
                || ((entry.ExternalAttributes >> 16) & 0xF000) == 0xA000 || (entry.ExternalAttributes & 0x400) != 0)
                throw new InvalidDataException("Небезпечний шлях в архіві оновлення.");
            if (entry.Length < 0 || (total += entry.Length) > MaxArtifactBytes) throw new InvalidDataException("Архів оновлення завеликий.");
            var target = Path.GetFullPath(Path.Combine(root, name));
            if (!target.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Архів виходить за папку оновлення.");
            if (name.EndsWith('/')) { Directory.CreateDirectory(target); continue; }
            Directory.CreateDirectory(Path.GetDirectoryName(target)!); entry.ExtractToFile(target, false);
        }
        return root;
    }
    public static PackManifest InspectPackage(string folder, string expectedVersion)
    {
        var manifest = Json.Read<PackManifest>(File.ReadAllText(Path.Combine(folder, "manifest.json")));
        if (manifest.Version != expectedVersion || manifest.Base != "b73" || manifest.Files.Count is 0 or > 5000) throw new InvalidDataException("Пакет не відповідає вибраній версії.");
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in manifest.Files)
        {
            ValidatePayloadPath(file.File);
            if (!seen.Add(file.File) || !IsHash(file.Sha256) || !File.Exists(Path.Combine(folder, file.File)) || !Hash(Path.Combine(folder, file.File)).Equals(file.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Перевірка файлів пакета не пройдена: " + file.File);
        }
        if (!seen.Contains("bin/AnomalyCoopDX11AVX.exe") || !File.Exists(Path.Combine(folder, "install.ps1"))) throw new InvalidDataException("Пакет не містить рушія або інсталятора.");
        return manifest;
    }
    public static void ValidatePayloadPath(string path)
    {
        var parts = path.Split('/');
        if (parts.Any(part => part is "." or ".." || !Regex.IsMatch(part, "\\A[a-zA-Z0-9_.-]+\\z")) || path.Contains('\\') || path.Contains(':')) throw new InvalidDataException("Неприпустимий шлях файлу.");
        var allowed = path == "bin/AnomalyCoopDX11AVX.exe" || path.StartsWith("gamedata/scripts/", StringComparison.Ordinal) && path.EndsWith(".script", StringComparison.Ordinal)
            || path.StartsWith("gamedata/configs/", StringComparison.Ordinal) && path.EndsWith(".ltx", StringComparison.Ordinal)
            || Regex.IsMatch(path, "\\Agamedata/configs/text/(eng|rus)/[a-zA-Z0-9_.-]+\\.xml\\z");
        if (!allowed || path.EndsWith(".key", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Недозволений файл у пакеті мода: " + path);
    }
}
