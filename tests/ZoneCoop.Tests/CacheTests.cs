using System.Diagnostics;
using System.Text;
using ZoneCoop;

internal static class CacheTests
{
    private static void Require(bool value) { if (!value) throw new Exception("Cache retention/scope failed"); }
    private static string Put(string path) { Directory.CreateDirectory(Path.GetDirectoryName(path)!); File.WriteAllText(path, "disposable test cache"); return path; }
    public static void Run(Action<string, Action> test, Func<string, string> folder)
    {
        test("full installer runtime cache is removable without touching installed game", () =>
        {
            var root=folder("installer-cache");var runtime=Path.Combine(root,"cache/installation/runtime-"+new string('a',32));Put(Path.Combine(runtime,"zone_install.py"));
            var unrelated=Put(Path.Combine(root,"cache/installation/my-game/keep.txt"));
            var plan=UpdateCache.Plan(root,null,[],null);var result=UpdateCache.Clean(root,plan);
            Require(result.Removed==1 && !Directory.Exists(runtime) && File.Exists(unrelated));
        });
        test("cache cleanup retains current files and latest rollback", () =>
        {
            var root = folder("cache-cleanup"); var a = new string('a', 64); var b = new string('b', 64);
            var currentDownload = Put(Path.Combine(root, "cache/downloads", a + ".download")); var oldDownload = Put(Path.Combine(root, "cache/downloads", b + ".download"));
            var partial = Put(Path.Combine(root, "cache/downloads", b + ".download." + new string('c', 32) + ".tmp"));
            var active = Path.Combine(root, "cache/packages", new string('a', 32)); var activeFile = Put(Path.Combine(active, "file.bin"));
            var old = Path.Combine(root, "cache/packages", new string('b', 32)); var oldFile = Put(Path.Combine(old, "file.bin"));
            var currentChannel = Path.Combine(root, "cache/channels", a); var currentFeed = Put(Path.Combine(currentChannel, "channel.json")); var oldFeed = Put(Path.Combine(root, "cache/channels", b, "channel.json"));
            var oldBackup = Path.Combine(root, "self-updates", new string('d', 32)); var newBackup = Path.Combine(root, "self-updates", new string('e', 32));
            Put(Path.Combine(oldBackup, "ZoneCoop.previous.exe")); Put(Path.Combine(oldBackup, "ready")); Put(Path.Combine(newBackup, "ZoneCoop.previous.exe")); Put(Path.Combine(newBackup, "ready")); Directory.SetLastWriteTimeUtc(oldBackup, DateTime.UtcNow.AddHours(-2)); Directory.SetLastWriteTimeUtc(newBackup, DateTime.UtcNow);
            var privateProfile = Put(Path.Combine(root, "profile/coop_player.key")); var userFile = Put(Path.Combine(root, "cache/packages/my-files/keep.txt")); var repairBackup = Put(Path.Combine(root, "backups/repair/user.script"));
            var plan = UpdateCache.Plan(root, active, [a], currentChannel); var result = UpdateCache.Clean(root, plan);
            Require(result.Removed == 5 && result.Bytes > 0 && result.Skipped == 0);
            Require(File.Exists(currentDownload) && File.Exists(activeFile) && File.Exists(currentFeed) && Directory.Exists(newBackup));
            Require(!File.Exists(oldDownload) && !File.Exists(partial) && !File.Exists(oldFile) && !File.Exists(oldFeed) && !Directory.Exists(oldBackup));
            Require(File.Exists(privateProfile) && File.Exists(userFile) && File.Exists(repairBackup));
            Require(UpdateCache.Plan(root, active, [a], currentChannel).Count == 0);
        });
        test("cache cleanup refuses forged external paths and roots", () =>
        {
            var root = folder("cache-outside"); var outside = Put(Path.Combine(folder("unrelated"), "keep.txt"));
            var result = UpdateCache.Clean(root, [new(outside, false, 1), new(root, true, 1)]);
            Require(result.Removed == 0 && result.Skipped == 2 && File.Exists(outside) && Directory.Exists(root));
        });
        test("cache cleanup refuses junction swapped after planning", () =>
        {
            var root = folder("cache-junction"); var candidate = Path.Combine(root, "cache/packages", new string('f', 32)); var payload = Put(Path.Combine(candidate, "keep.bin"));
            var plan = UpdateCache.Plan(root, null, [], null); Require(plan.Count == 1);
            var moved = Path.Combine(root, "outside-cache"); var boundary = Path.GetFullPath(root) + Path.DirectorySeparatorChar;
            Require(Path.GetFullPath(candidate).StartsWith(boundary, StringComparison.OrdinalIgnoreCase) && Path.GetFullPath(moved).StartsWith(boundary, StringComparison.OrdinalIgnoreCase)); Directory.Move(candidate, moved);
            var code = "New-Item -ItemType Junction -Path '" + candidate.Replace("'", "''") + "' -Target '" + moved.Replace("'", "''") + "' -ErrorAction Stop | Out-Null";
            var info = new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "System32/WindowsPowerShell/v1.0/powershell.exe")) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true };
            foreach (var argument in new[] { "-NoProfile", "-NonInteractive", "-EncodedCommand", Convert.ToBase64String(Encoding.Unicode.GetBytes(code)) }) info.ArgumentList.Add(argument);
            using var process = Process.Start(info)!; process.WaitForExit(); Require(process.ExitCode == 0);
            var result = UpdateCache.Clean(root, plan); Require(result.Removed == 0 && result.Skipped == 1 && File.Exists(Path.Combine(moved, "keep.bin")) && File.Exists(payload));
            Require(UpdateCache.Plan(root, null, [], null).Count == 0);
        });
    }
}
