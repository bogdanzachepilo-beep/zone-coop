using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace ZoneCoop;

public sealed class ContentFile
{
    public string File { get; set; } = "";
    public long Bytes { get; set; }
    public string Sha256 { get; set; } = "";
    public bool Utf8Bom { get; set; }
}
public sealed class ContentSnapshot
{
    public int Schema { get; set; } = 1;
    public string Product { get; set; } = "zone-coop";
    public string GameVersion { get; set; } = "";
    public string Server { get; set; } = "";
    public List<ContentFile> Files { get; set; } = [];
}
public sealed record ManagedPlan(string Source, string Destination, ContentSnapshot Snapshot, IReadOnlyDictionary<string, string> Sources, IReadOnlyList<string> Missing, IReadOnlyList<string> Extra);
public sealed record ManagedReceipt(string Product, string Source, string ContentHash);

public static class ManagedGame
{
    private static readonly HashSet<string> TextExtensions = new(".ltx .xml .script .lua .pe .pg .ini .h .s .ps .vs .gs .cs .hs .ds .hlsl .fx .json .csv".Split(' '), StringComparer.OrdinalIgnoreCase);
    private static readonly string[] WrittenTails = [".log", ".txt", ".bak", ".tmp", ".flag", "_user.ltx", "_cache.ltx"];
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)] private static extern bool CreateHardLink(string name, string existing, IntPtr attributes);

    // Matches the native protocol's scope. Text/sound artwork and player-written
    // settings are deliberately outside the host's gameplay comparison.
    public static bool Included(string file)
    {
        file = file.Replace('\\', '/').ToLowerInvariant();
        if (file == "bin/anomalycoopdx11avx.exe" || file.StartsWith("bin/") && Path.GetExtension(file) == ".dll") return true;
        if (file.StartsWith("db/")) { var extension = Path.GetExtension(file); return extension.StartsWith(".db", StringComparison.Ordinal) || extension == ".xdb"; }
        if (!file.StartsWith("gamedata/")) return false;
        var name = file[9..];
        return !name.StartsWith("textures/") && !name.StartsWith("sounds/")
            && name is not ("configs/axr_options.ltx" or "configs/cache_dbg.ltx" or "configs/localization.ltx")
            && !WrittenTails.Any(name.EndsWith) && !name.Contains("/cached/");
    }
    public static void ValidatePath(string file)
    {
        if (!Included(file) || file.Contains('\\') || file.Contains(':') || file.StartsWith('/') || file.Split('/').Any(part => part is "" or "." or ".." || part.EndsWith('.') || part.EndsWith(' ') || part.Any(char.IsControl)) || file.EndsWith(".key", StringComparison.OrdinalIgnoreCase) || file.EndsWith(".pem", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Неприпустимий шлях у списку серверних файлів: " + file);
    }
    public static void NoLinks(string path)
    {
        for (var item = Path.GetFullPath(path); item is not null; item = Path.GetDirectoryName(item))
            if ((Directory.Exists(item) || File.Exists(item)) && (File.GetAttributes(item) & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("Папка містить посилання: " + item);
    }
    private static bool NormalizedText(string file) => file.StartsWith("gamedata/", StringComparison.OrdinalIgnoreCase) && TextExtensions.Contains(Path.GetExtension(file));
    private static byte[] TextBytes(string path)
    {
        return NormalizeLines(File.ReadAllBytes(path));
    }
    private static byte[] NormalizeLines(byte[] bytes)
    {
        var output = new byte[bytes.Length]; int used = 0;
        for (int i = 0; i < bytes.Length; i++) { if (bytes[i] == 13 && i + 1 < bytes.Length && bytes[i + 1] == 10) continue; output[used++] = bytes[i]; }
        return output.AsSpan(0, used).ToArray();
    }
    private static bool HasBom(byte[] bytes) => bytes.Length >= 3 && bytes[0] == 239 && bytes[1] == 187 && bytes[2] == 191;
    private static byte[] CanonicalText(string path, ContentFile file)
    {
        var bytes = File.ReadAllBytes(path); bool bom = HasBom(bytes);
        if (bom == file.Utf8Bom) return bytes;
        return bom ? bytes[3..] : [239, 187, 191, ..bytes];
    }
    public static ContentFile Describe(string root, string file)
    {
        ValidatePath(file); var path = Path.Combine(root, file); NoLinks(path);
        if (NormalizedText(file)) { var data = TextBytes(path); return new() { File = file, Bytes = data.LongLength, Sha256 = Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant(), Utf8Bom = HasBom(data) }; }
        return new() { File = file, Bytes = new FileInfo(path).Length, Sha256 = file.StartsWith("bin/", StringComparison.OrdinalIgnoreCase) ? TrustedUpdates.Hash(path) : "" };
    }
    public static bool Matches(string path, ContentFile file, bool canonicalizeSource = false)
    {
        if (!File.Exists(path)) return false; NoLinks(path);
        if (NormalizedText(file.File)) { if (new FileInfo(path).Length > file.Bytes * 2 + 5) return false; var data = canonicalizeSource ? NormalizeLines(CanonicalText(path, file)) : TextBytes(path); return data.LongLength == file.Bytes && Convert.ToHexString(SHA256.HashData(data)).Equals(file.Sha256, StringComparison.OrdinalIgnoreCase); }
        return new FileInfo(path).Length == file.Bytes && (file.Sha256.Length == 0 || TrustedUpdates.Hash(path).Equals(file.Sha256, StringComparison.OrdinalIgnoreCase));
    }
    private static IEnumerable<string> Scan(string root)
    {
        foreach (var area in new[] { "bin", "db", "gamedata" })
        {
            var start = Path.Combine(root, area); if (!Directory.Exists(start)) continue;
            var pending = new Stack<string>(); pending.Push(start);
            while (pending.Count != 0)
            {
                var directory = pending.Pop(); NoLinks(directory);
                foreach (var file in Directory.EnumerateFiles(directory)) { if ((File.GetAttributes(file) & FileAttributes.Hidden) != 0 || Path.GetFileName(file) == "Thumbs.db") continue; var relative = Path.GetRelativePath(root, file).Replace('\\', '/'); if (Included(relative)) { ValidatePath(relative); yield return relative; } }
                foreach (var child in Directory.EnumerateDirectories(directory))
                {
                    var relative = Path.GetRelativePath(root, child).Replace('\\', '/').ToLowerInvariant();
                    if ((File.GetAttributes(child) & FileAttributes.Hidden) != 0 || Path.GetFileName(child) == ".svn") continue;
                    if (relative is "gamedata/textures" or "gamedata/sounds" || relative.EndsWith("/cached")) continue;
                    pending.Push(child);
                }
            }
        }
    }
    public static ContentSnapshot Capture(string root, string version, string server)
    {
        root = Path.GetFullPath(root); NoLinks(root); var files = Scan(root).Order(StringComparer.OrdinalIgnoreCase).ToArray();
        var result = new ContentFile[files.Length]; Parallel.For(0, files.Length, new ParallelOptions { MaxDegreeOfParallelism = 4 }, i => result[i] = Describe(root, files[i]));
        return new() { GameVersion = version, Server = GameFiles.ValidateServer(server), Files = result.ToList() };
    }
    public static ContentSnapshot Load(string folder, string version, string server)
    {
        var snapshot = Json.Read<ContentSnapshot>(File.ReadAllText(Path.Combine(folder, "content.json")));
        if (snapshot.Schema != 1 || snapshot.Product != "zone-coop" || snapshot.GameVersion != version || snapshot.Server != server || snapshot.Files.Count is 0 or > 250000) throw new InvalidDataException("Список серверних модів не відповідає випуску.");
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in snapshot.Files) { ValidatePath(file.File); if (!names.Add(file.File) || file.Bytes < 0 || file.Sha256.Length != 0 && !TrustedUpdates.IsHash(file.Sha256) || NormalizedText(file.File) && file.Sha256.Length == 0) throw new InvalidDataException("Пошкоджений список серверних модів."); }
        if (!names.Contains("bin/AnomalyCoopDX11AVX.exe") || !names.Contains("gamedata/configs/system.ltx") || !File.Exists(Path.Combine(folder, "fsgame-template.ltx"))) throw new InvalidDataException("Неповний опис онлайн-гри.");
        return snapshot;
    }
    public static string Destination(string source)
    {
        source = Path.TrimEndingDirectorySeparator(Path.GetFullPath(source));
        var id = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(source.ToLowerInvariant())))[..12].ToLowerInvariant();
        return Path.Combine(Path.GetDirectoryName(source)!, "Zone Coop Online", id, "game");
    }
    public static ManagedPlan Plan(string source, ContentSnapshot snapshot, string package, string content)
    {
        source = PlayerProfiles.ValidateGame(source); NoLinks(source);
        foreach (var file in snapshot.Files) ValidatePath(file.File);
        var expected = snapshot.Files.Select(file => file.File).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var extra = Scan(source).Where(file => !expected.Contains(file)).ToArray(); var missing = new List<string>(); var sources = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var fallbacks = new List<string>(); var parent = Path.GetDirectoryName(source)!;
        foreach (var mods in new[] { Path.Combine(parent, "mo2/mods"), Path.Combine(parent, "mods") }) if (Directory.Exists(mods)) { NoLinks(mods); fallbacks.AddRange(Directory.EnumerateDirectories(mods).Where(path => (File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0)); }
        fallbacks.Add(Path.Combine(parent, "anomaly"));
        foreach (var file in snapshot.Files)
        {
            var choices = new[] { Path.Combine(package, file.File), Path.Combine(content, "repairs", file.File), Path.Combine(source, file.File) };
            var found = choices.FirstOrDefault(path => Matches(path, file, canonicalizeSource: true));
            found ??= fallbacks.Select(root => Path.Combine(root, file.File)).FirstOrDefault(path => Matches(path, file, canonicalizeSource: true));
            if (found is null) missing.Add(file.File); else sources.Add(file.File, found);
        }
        return new(source, Destination(source), snapshot, sources, missing, extra);
    }
    public static bool Ready(ManagedPlan plan, string contentHash)
    {
        var marker = Path.Combine(plan.Destination, ".zone-online.json");
        if (!File.Exists(marker)) return false; NoLinks(marker);
        var receipt = Json.Read<ManagedReceipt>(File.ReadAllText(marker));
        if (receipt.Product != "zone-coop" || receipt.Source != plan.Source || receipt.ContentHash != contentHash) return false;
        var actual = Scan(plan.Destination).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return actual.SetEquals(plan.Snapshot.Files.Select(file => file.File)) && plan.Snapshot.Files.All(file => Matches(Path.Combine(plan.Destination, file.File), file));
    }
    public static string Build(ManagedPlan plan, string contentFolder, string contentHash, IProgress<string>? progress = null, Action<int>? afterFile = null)
    {
        if (plan.Missing.Count != 0) throw new InvalidDataException("У базовій GAMMA немає потрібних серверу файлів. Відновіть відповідні моди у своїй GAMMA:\n" + string.Join("\n", plan.Missing.Take(20)));
        var destination = Path.GetFullPath(plan.Destination); if (destination != Destination(plan.Source)) throw new InvalidDataException("Неприпустима папка онлайн-гри.");
        NoLinks(destination); AssertNotRunning(destination);
        foreach (var file in plan.Snapshot.Files) ValidatePath(file.File);
        var parent = Path.GetDirectoryName(destination)!; Directory.CreateDirectory(parent);
        if (Directory.Exists(destination)) CheckOwned(destination, plan.Source);
        var stage = Path.Combine(parent, "building-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(stage);
        Json.Save(Path.Combine(stage, ".zone-online.json"), new ManagedReceipt("zone-coop", plan.Source, contentHash));
        try
        {
            int count = 0;
            foreach (var file in plan.Snapshot.Files)
            {
                var target = Path.Combine(stage, file.File); Directory.CreateDirectory(Path.GetDirectoryName(target)!); var source = plan.Sources[file.File];
                // Text is private to the online view. Immutable large assets use
                // hardlinks on the same disk; never overwrite a shared inode.
                if (NormalizedText(file.File)) File.WriteAllBytes(target, CanonicalText(source, file));
                else if (file.File.StartsWith("bin/", StringComparison.OrdinalIgnoreCase) || (File.GetAttributes(source) & FileAttributes.Hidden) != 0 || !CreateHardLink(target, source, IntPtr.Zero)) { File.Copy(source, target, false); File.SetAttributes(target, File.GetAttributes(target) & ~FileAttributes.Hidden); }
                if (!Matches(target, file)) throw new IOException("Під час підготовки змінився файл: " + file.File);
                ++count; afterFile?.Invoke(count); if (count % 400 == 0) progress?.Report("Онлайн-гра: " + count + " / " + plan.Snapshot.Files.Count);
            }
            foreach (var visual in new[] { "textures", "sounds" })
            {
                var original = Path.Combine(plan.Source, "gamedata", visual); if (!Directory.Exists(original)) continue; NoLinks(original);
                var link = Path.Combine(stage, "gamedata", visual); Directory.CreateDirectory(Path.GetDirectoryName(link)!); Junction(link, original);
            }
            foreach (var settings in Directory.EnumerateFiles(Path.Combine(plan.Source, "bin"), "*.ini")) { NoLinks(settings); File.Copy(settings, Path.Combine(stage, "bin", Path.GetFileName(settings)), false); }
            foreach (var personal in new[] { "gamedata/configs/axr_options.ltx", "gamedata/configs/localization.ltx" })
            {
                var existing = Path.Combine(destination, personal); var original = File.Exists(existing) ? existing : Path.Combine(plan.Source, personal);
                if (File.Exists(original)) { NoLinks(original); var target = Path.Combine(stage, personal); Directory.CreateDirectory(Path.GetDirectoryName(target)!); File.Copy(original, target, false); }
            }
            File.Copy(Path.Combine(contentFolder, "fsgame-template.ltx"), Path.Combine(stage, "fsgame_a.ltx"));
            string? previous = null;
            if (Directory.Exists(destination)) { previous = Path.Combine(parent, "previous-" + Guid.NewGuid().ToString("N")); Directory.Move(destination, previous); Directory.SetLastWriteTimeUtc(previous, DateTime.UtcNow); }
            try { Directory.Move(stage, destination); }
            catch { if (previous is not null) Directory.Move(previous, destination); throw; }
            foreach (var older in Directory.EnumerateDirectories(parent, "previous-*").OrderByDescending(Directory.GetLastWriteTimeUtc).Skip(1))
                try { DeleteOwned(older, parent, plan.Source); } catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException) { }
            return destination;
        }
        finally { if (Directory.Exists(stage)) DeleteOwned(stage, parent, plan.Source); }
    }
    private static void CheckOwned(string folder, string source)
    {
        var marker = Path.Combine(folder, ".zone-online.json"); if (!File.Exists(marker)) throw new InvalidDataException("Папка онлайн-гри містить сторонні файли.");
        var receipt = Json.Read<ManagedReceipt>(File.ReadAllText(marker)); if (receipt.Product != "zone-coop" || !Path.GetFullPath(receipt.Source).Equals(Path.GetFullPath(source), StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Ця папка належить іншій установці.");
    }
    public static void DeleteOwned(string folder, string parent, string source)
    {
        folder = Path.GetFullPath(folder); parent = Path.TrimEndingDirectorySeparator(Path.GetFullPath(parent));
        if (!folder.StartsWith(parent + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) || Path.GetDirectoryName(folder) != parent || parent != Path.GetDirectoryName(Destination(source)) || !System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(folder), "\\A(?:building|previous)-[a-f0-9]{32}\\z")) throw new InvalidDataException("Неприпустимий шлях очищення онлайн-гри.");
        NoLinks(folder); CheckOwned(folder, source); DeleteTree(folder);
    }
    private static void DeleteTree(string folder)
    {
        foreach (var file in Directory.EnumerateFiles(folder)) File.Delete(file);
        foreach (var child in Directory.EnumerateDirectories(folder)) { if ((File.GetAttributes(child) & FileAttributes.ReparsePoint) != 0) Directory.Delete(child); else DeleteTree(child); }
        Directory.Delete(folder);
    }
    private static void AssertNotRunning(string target)
    {
        foreach (var process in Process.GetProcessesByName("AnomalyCoopDX11AVX")) using (process) { try { if (string.Equals(Path.GetDirectoryName(Path.GetDirectoryName(process.MainModule?.FileName)), target, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Закрийте запущену онлайн-гру перед відновленням."); } catch (System.ComponentModel.Win32Exception) { throw new InvalidOperationException("Закрийте інші процеси GAMMA перед підготовкою онлайн-гри."); } }
    }
    private static void Junction(string link, string original)
    {
        var code = "New-Item -ItemType Junction -Path '" + link.Replace("'", "''") + "' -Target '" + original.Replace("'", "''") + "' -ErrorAction Stop | Out-Null";
        var info = new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "System32/WindowsPowerShell/v1.0/powershell.exe")) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true };
        foreach (var argument in new[] { "-NoProfile", "-NonInteractive", "-EncodedCommand", Convert.ToBase64String(Encoding.Unicode.GetBytes(code)) }) info.ArgumentList.Add(argument);
        using var process = Process.Start(info) ?? throw new IOException("Не вдалося підключити графіку GAMMA."); var error = process.StandardError.ReadToEnd(); process.WaitForExit(); if (process.ExitCode != 0) throw new IOException("Не вдалося підключити графіку GAMMA: " + error);
    }
}
