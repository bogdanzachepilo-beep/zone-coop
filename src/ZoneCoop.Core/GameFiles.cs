using System.Diagnostics;
using System.Net;
using System.Text.RegularExpressions;

namespace ZoneCoop;

public static class GameFiles
{
    public static string ValidateServer(string text)
    {
        var match = Regex.Match(text, "\\A([^:]+):(\\d{1,5})\\z");
        if (!match.Success || !IPAddress.TryParse(match.Groups[1].Value, out var ip) || ip.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork
            || !int.TryParse(match.Groups[2].Value, out int port) || port is < 1 or > 65535) throw new InvalidDataException("Некоректна адреса сервера.");
        return text;
    }
    public static GameProfile ReadProfile(string gameDirectory)
    {
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(gameDirectory));
        if (root == Path.TrimEndingDirectorySeparator(Path.GetPathRoot(root)!) || !File.Exists(Path.Combine(root, "bin", "AnomalyCoopDX11AVX.exe"))
            || !File.Exists(Path.Combine(root, "fsgame_a.ltx"))) throw new InvalidDataException("Оберіть папку підготовленої гри GAMMA / Zone Coop з bin, gamedata і fsgame_a.ltx.");
        var line = File.ReadLines(Path.Combine(root, "fsgame_a.ltx")).FirstOrDefault(value => value.TrimStart().StartsWith("$app_data_root$", StringComparison.Ordinal));
        var parts = line?.Split('|');
        if (parts is null || parts.Length < 3) throw new InvalidDataException("Профіль гравця не вказаний у fsgame_a.ltx.");
        var profile = parts[2].Trim().Trim('"').TrimEnd('\\', '/');
        if (!Path.IsPathFullyQualified(profile) || profile.Contains('$')) throw new InvalidDataException("Оберіть папку готової GAMMA та свій профіль Zone Coop.");
        profile = Path.GetFullPath(profile);
        var nick = Directory.GetParent(profile)?.Name ?? "";
        if (!Path.GetFileName(profile).Equals("gamma", StringComparison.OrdinalIgnoreCase) || !Regex.IsMatch(nick, "\\A[A-Za-z0-9_.-]{2,24}\\z"))
            throw new InvalidDataException("Не вдалося визначити ваш наявний профіль GAMMA.");
        var key = Path.Combine(profile, "coop_player.key");
        // PlayerKey is 16 binary bytes in the native b73 protocol. Never copy,
        // regenerate, display or include it in an update.
        if (!File.Exists(key) || new FileInfo(key).Length != 16) throw new InvalidDataException("У профілі немає правильного ключа гравця. Виберіть готову гру й наявний профіль Zone Coop.");
        return new(root, nick, profile);
    }
    public static InstallState Inspect(string gameRoot, PackManifest manifest)
    {
        var different = new List<string>();
        foreach (var file in manifest.Files)
        {
            TrustedUpdates.ValidatePayloadPath(file.File);
            var path = Path.Combine(gameRoot, file.File);
            if (!File.Exists(path) || !TrustedUpdates.Hash(path).Equals(file.Sha256, StringComparison.OrdinalIgnoreCase)) different.Add(file.File);
        }
        return new(manifest.Version, different);
    }
    public static void AssertNotBusy()
    {
        foreach (var name in new[] { "AnomalyCoopDX11AVX", "RayLinkDedicatedServer", "ModOrganizer" })
        {
            var processes = Process.GetProcessesByName(name);
            try { if (processes.Length > 0) throw new InvalidOperationException("Закрийте GAMMA і MO2 перед оновленням. Якщо на цьому ПК працює ваш сервер, спочатку штатно зупиніть його."); }
            finally { foreach (var process in processes) process.Dispose(); }
        }
    }
    public static void AssertWritableTargets(string gameRoot, PackManifest manifest)
    {
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(gameRoot));
        foreach (var entry in manifest.Files)
        {
            TrustedUpdates.ValidatePayloadPath(entry.File);
            var target = Path.GetFullPath(Path.Combine(root, entry.File));
            if (!target.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Файл поза папкою гри.");
            for (var dir = Path.GetDirectoryName(target); dir is not null && dir.Length >= root.Length; dir = Path.GetDirectoryName(dir))
                if (Directory.Exists(dir) && (File.GetAttributes(dir) & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidDataException("Папка для оновлення є посиланням на іншу папку: " + dir + ". Потрібна окрема підготовлена гра.");
        }
    }
    public static ProcessStartInfo PlayInfo(GameProfile profile, string server)
    {
        ValidateServer(server);
        var info = new ProcessStartInfo(Path.Combine(profile.GameDir, "bin", "AnomalyCoopDX11AVX.exe")) { WorkingDirectory = profile.GameDir, UseShellExecute = false };
        foreach (var arg in new[] { "-fsltx", profile.FileSystemConfig ?? "fsgame_a.ltx", "-smap2048", "-silent_error_mode", "-coop_nick", profile.Nick, "-coop_connect", server }) info.ArgumentList.Add(arg);
        foreach (var key in info.Environment.Keys.Where(value => value.StartsWith("RAYLINK_STEAM_", StringComparison.OrdinalIgnoreCase)).ToArray()) info.Environment.Remove(key);
        return info;
    }
    public static string? FindRememberedGame()
    {
        try
        {
            var remembered = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RayLinkCoopPack", "client.json");
            using var document = System.Text.Json.JsonDocument.Parse(File.ReadAllText(remembered));
            return document.RootElement.TryGetProperty("gameDir", out var value) ? value.GetString() : null;
        }
        catch (Exception error) when (error is IOException or System.Text.Json.JsonException or UnauthorizedAccessException) { return null; }
    }
}

public static class PackageInstall
{
    public static async Task<string> InstallAsync(string packageFolder, GameProfile profile, PackManifest manifest)
    {
        if (GameFiles.Inspect(profile.GameDir, manifest).Matches) return "Усі файли вже відповідають версії " + manifest.Version;
        GameFiles.AssertNotBusy(); GameFiles.AssertWritableTargets(profile.GameDir, manifest);
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var info = new ProcessStartInfo(Path.Combine(windows, "System32", "WindowsPowerShell", "v1.0", "powershell.exe"))
        { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = packageFolder };
        foreach (var arg in new[] { "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", Path.Combine(packageFolder, "install.ps1"), "-Action", "Install", "-GameDir", profile.GameDir }) info.ArgumentList.Add(arg);
        using var process = Process.Start(info) ?? throw new IOException("Не вдалося запустити інсталятор.");
        var stdout = process.StandardOutput.ReadToEndAsync(); var stderr = process.StandardError.ReadToEndAsync();
        // Cancellation is deliberately not allowed during the installer's commit.
        await process.WaitForExitAsync();
        var output = await stdout; var error = await stderr;
        if (process.ExitCode != 0) throw new IOException("Інсталятор зберіг попередні файли й відхилив оновлення. " + error[..Math.Min(error.Length, 1800)]);
        if (!GameFiles.Inspect(profile.GameDir, manifest).Matches) throw new IOException("Після встановлення файли не пройшли перевірку.");
        return output.Trim();
    }

    public static string Repair(string packageFolder, GameProfile profile, PackManifest manifest, string backupParent, Action? busyGuard = null, Action<int>? afterWrite = null)
    {
        var different = GameFiles.Inspect(profile.GameDir, manifest).Different.ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (different.Count == 0) return "Усі файли справні.";
        (busyGuard ?? GameFiles.AssertNotBusy)(); GameFiles.AssertWritableTargets(profile.GameDir, manifest);
        var backup = Path.Combine(backupParent, DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(backup);
        var selected = manifest.Files.Where(file => different.Contains(file.File)).ToList();
        var existed = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        // Every backup is complete and verified before the first target changes.
        foreach (var file in selected)
        {
            var target = Path.Combine(profile.GameDir, file.File); existed[file.File] = File.Exists(target);
            if (!existed[file.File]) continue;
            var saved = Path.Combine(backup, file.File); Directory.CreateDirectory(Path.GetDirectoryName(saved)!); File.Copy(target, saved);
            if (TrustedUpdates.Hash(target) != TrustedUpdates.Hash(saved)) throw new IOException("Помилка перевірки резервної копії.");
        }
        Json.Save(Path.Combine(backup, "repair-receipt.json"), new { gameRoot = profile.GameDir, version = manifest.Version, files = selected, existed });
        var changed = new List<PackFile>();
        try
        {
            foreach (var file in selected)
            {
                var target = Path.Combine(profile.GameDir, file.File); Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                var temp = target + ".zone-" + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    File.Copy(Path.Combine(packageFolder, file.File), temp);
                    if (!TrustedUpdates.Hash(temp).Equals(file.Sha256, StringComparison.OrdinalIgnoreCase)) throw new IOException("Файл відновлення пошкоджений.");
                    changed.Add(file);
                    // Delete the directory entry first: Copy(overwrite) would
                    // modify every hardlink of the original GAMMA/MO2 file.
                    if (File.Exists(target)) File.Delete(target); File.Move(temp, target);
                    afterWrite?.Invoke(changed.Count);
                }
                finally { if (File.Exists(temp)) File.Delete(temp); }
            }
        }
        catch
        {
            foreach (var file in changed.AsEnumerable().Reverse())
            {
                var target = Path.Combine(profile.GameDir, file.File); if (File.Exists(target)) File.Delete(target);
                if (existed[file.File]) File.Copy(Path.Combine(backup, file.File), target);
            }
            throw;
        }
        return "Відновлено файлів: " + changed.Count + ". Резервна копія: " + backup;
    }
}
