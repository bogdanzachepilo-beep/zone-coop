using System.Diagnostics;
using System.IO.Compression;
using System.Text.Json;
using System.Text;

namespace ZoneCoop;

public static class FirstInstallation
{
    private static bool IsArchive(string name) => new[] { ".zip", ".7z", ".rar", ".part", ".receipt.json" }.Any(s => name.EndsWith(s, StringComparison.OrdinalIgnoreCase));
    private static string? ReadyArchiveRoot(string? gameDirectory)
    {
        if (string.IsNullOrWhiteSpace(gameDirectory) || !Path.GetFileName(Path.TrimEndingDirectorySeparator(gameDirectory)).Equals("game", StringComparison.OrdinalIgnoreCase)) return null;
        var root = Path.GetDirectoryName(Path.GetFullPath(gameDirectory))!;
        if (Path.TrimEndingDirectorySeparator(root) == Path.TrimEndingDirectorySeparator(Path.GetPathRoot(root)!)) return null;
        var marker = Path.Combine(root, ".zone-install.json");
        if (!File.Exists(marker)) return null;
        RefuseLinks(marker);
        using var json = JsonDocument.Parse(File.ReadAllText(marker));
        if (!json.RootElement.TryGetProperty("product", out var product) || product.ValueKind != JsonValueKind.String || product.GetString() != "zone-coop" || !json.RootElement.TryGetProperty("status", out var status) || status.ValueKind != JsonValueKind.String || status.GetString() != "ready") return null;
        var cache = Path.Combine(root, "downloads");
        if (!Directory.Exists(cache)) return null;
        RefuseLinks(cache);
        return cache;
    }
    public static bool CanCleanArchives(string? gameDirectory)
    {
        try { var cache = ReadyArchiveRoot(gameDirectory); return cache is not null && Directory.EnumerateFiles(cache).Any(path => IsArchive(Path.GetFileName(path))); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or JsonException) { return false; }
    }
    public static CacheCleanupResult CleanArchives(string? gameDirectory)
    {
        var cache = ReadyArchiveRoot(gameDirectory); if (cache is null) return new(0,0,0);
        long bytes=0;int removed=0,skipped=0;
        foreach(var file in Directory.EnumerateFiles(cache))
        {
            var name=Path.GetFileName(file);if(!IsArchive(name))continue;
            try{RefuseLinks(file);var size=new FileInfo(file).Length;File.Delete(file);bytes+=size;removed++;}
            catch(Exception error)when(error is IOException or UnauthorizedAccessException or InvalidDataException){skipped++;}
        }
        return new(bytes,removed,skipped);
    }
    public static string ValidateRoot(string directory)
    {
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
        if (root == Path.TrimEndingDirectorySeparator(Path.GetPathRoot(root)!)) throw new InvalidDataException("Оберіть окрему порожню папку Zone Coop.");
        RefuseLinks(root);
        if (Directory.Exists(root) && Directory.EnumerateFileSystemEntries(root).Any())
        {
            var marker = Path.Combine(root, ".zone-install.json");
            if (!File.Exists(marker)) throw new InvalidDataException("Оберіть порожню папку. Наявну GAMMA можна підключити через налаштування.");
            using var json = JsonDocument.Parse(File.ReadAllText(marker));
            if (json.RootElement.GetProperty("product").GetString() != "zone-coop") throw new InvalidDataException("Ця папка не належить інсталятору Zone Coop.");
        }
        return root;
    }
    private static void RefuseLinks(string path)
    {
        for (var p = path; p is not null; p = Path.GetDirectoryName(p))
            if ((Directory.Exists(p) || File.Exists(p)) && (File.GetAttributes(p) & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("Встановлення через папку-посилання заборонене.");
    }
    public static string ExtractRuntime(string archive, string parent)
    {
        RefuseLinks(parent); Directory.CreateDirectory(parent);
        var root = Path.Combine(parent, "runtime-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        using var zip = ZipFile.OpenRead(archive); long bytes = 0; var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in zip.Entries)
        {
            var name = entry.FullName.Replace('\\', '/'); var parts = name.TrimEnd('/').Split('/');
            if (name.StartsWith('/') || parts.Any(p => p is "" or "." or ".." || p.Contains(':') || p.EndsWith('.') || p.EndsWith(' ') || p.Any(char.IsControl)) || !seen.Add(name.TrimEnd('/'))
                || (entry.ExternalAttributes >> 16 & 0xf000) == 0xa000 || (entry.ExternalAttributes & 0x400) != 0 || (bytes += entry.Length) > TrustedUpdates.MaxArtifactBytes)
                throw new InvalidDataException("Небезпечний або пошкоджений архів інсталятора.");
            var target = Path.GetFullPath(Path.Combine(root, name));
            if (!target.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Файл інсталятора поза папкою.");
            if (name.EndsWith('/')) { Directory.CreateDirectory(target); continue; }
            Directory.CreateDirectory(Path.GetDirectoryName(target)!); entry.ExtractToFile(target, false);
        }
        foreach (var name in new[] { "python/python.exe", "sevenzip/7z.exe", "zone_install.py", "archive-lock.json", "online/manifest.json", "online/bin/AnomalyCoopDX11AVX.exe" })
            if (!File.Exists(Path.Combine(root, name))) throw new InvalidDataException("Неповний інсталятор GAMMA.");
        return root;
    }
    public static async Task<string> RunAsync(string runtime, string directory, IProgress<string>? progress, CancellationToken token, string? baseGame = null)
    {
        var root = ValidateRoot(directory); Directory.CreateDirectory(root);
        var info = new ProcessStartInfo(Path.Combine(runtime, "python/python.exe")) { WorkingDirectory = runtime, UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8 };
        foreach (var value in new[] { "-X", "utf8", Path.Combine(runtime, "zone_install.py"), "--root", root }) info.ArgumentList.Add(value);
        if (baseGame is not null) { PlayerProfiles.ValidateGame(baseGame); info.ArgumentList.Add("--base-game"); info.ArgumentList.Add(baseGame); }
        using var process = Process.Start(info) ?? throw new IOException("Не вдалося запустити інсталятор GAMMA.");
        using var cancel = token.Register(() => { try { if (!process.HasExited) process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { } });
        string? error = null, game = null;
        var stderr = process.StandardError.ReadToEndAsync();
        while (await process.StandardOutput.ReadLineAsync() is string line)
        {
            if (line.Length > 16384) continue;
            try
            {
                using var json = JsonDocument.Parse(line); var row = json.RootElement;
                if (row.TryGetProperty("message", out var message)) { progress?.Report(message.GetString() ?? ""); if (row.TryGetProperty("error", out var fail) && fail.ValueKind == JsonValueKind.True) error = message.GetString(); }
                if (row.TryGetProperty("complete", out var done) && done.ValueKind == JsonValueKind.True) game = row.GetProperty("game").GetString();
            }
            catch (JsonException) { }
        }
        await process.WaitForExitAsync(CancellationToken.None); var diagnostic = await stderr; token.ThrowIfCancellationRequested();
        if (process.ExitCode != 0 || game is null) throw new IOException(error ?? "Встановлення зупинилося. Архіви збережено; повторіть спробу. " + diagnostic[^Math.Min(diagnostic.Length, 500)..]);
        if (!Path.GetFullPath(game).Equals(Path.Combine(root, "game"), StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Інсталятор повернув неправильну папку гри.");
        return PlayerProfiles.ValidateGame(game);
    }
}
