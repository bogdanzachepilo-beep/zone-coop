using System.Text.RegularExpressions;

namespace ZoneCoop;
public sealed record CacheCandidate(string Path, bool Directory, long Bytes);
public sealed record CacheCleanupResult(long Bytes, int Removed, int Skipped);

public static class UpdateCache
{
    public static IReadOnlyList<CacheCandidate> Plan(string dataRoot, string? activePackage, IEnumerable<string> currentHashes, string? activeChannel)
    {
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(dataRoot));
        var keep = currentHashes.Where(TrustedUpdates.IsHash).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var result = new List<CacheCandidate>();
        if (!Directory.Exists(root) || IsLink(root)) return result;
        string? active = activePackage is null ? null : Path.TrimEndingDirectorySeparator(Path.GetFullPath(activePackage));
        string? channel = activeChannel is null ? null : Path.TrimEndingDirectorySeparator(Path.GetFullPath(activeChannel));
        var downloads = Path.Combine(root, "cache", "downloads");
        if (SafeTree(root, downloads))
            foreach (var file in Directory.EnumerateFiles(downloads))
            {
                var name = Path.GetFileName(file);
                if (!Regex.IsMatch(name, "\\A[a-fA-F0-9]{64}\\.download(?:\\.[a-fA-F0-9]{32}\\.tmp)?\\z") || IsLink(file)) continue;
                if (name.EndsWith(".download", StringComparison.OrdinalIgnoreCase) && keep.Contains(name[..64])) continue;
                result.Add(new(file, false, new FileInfo(file).Length));
            }
        foreach (var area in new[] { "packages", "channels", "installation" })
        {
            var folder = Path.Combine(root, "cache", area); if (!SafeTree(root, folder)) continue;
            foreach (var candidate in Directory.EnumerateDirectories(folder))
            {
                var name = Path.GetFileName(candidate); var length = area == "packages" ? 32 : 64;
                if (area == "installation") { if (Regex.IsMatch(name, "\\Aruntime-[a-fA-F0-9]{32}\\z") && SafeTree(root, candidate)) result.Add(new(candidate, true, TreeBytes(candidate))); continue; }
                if (!Regex.IsMatch(name, "\\A[a-fA-F0-9]{" + length + "}\\z") || string.Equals(candidate, active, StringComparison.OrdinalIgnoreCase) || string.Equals(candidate, channel, StringComparison.OrdinalIgnoreCase) || area == "channels" && keep.Contains(name)) continue;
                if (SafeTree(root, candidate)) result.Add(new(candidate, true, TreeBytes(candidate)));
            }
        }
        var self = Path.Combine(root, "self-updates");
        if (SafeTree(root, self))
        {
            var completed = Directory.EnumerateDirectories(self).Where(path => Regex.IsMatch(Path.GetFileName(path), "\\A[a-fA-F0-9]{32}\\z") && SafeTree(root, path) && File.Exists(Path.Combine(path, "ZoneCoop.previous.exe")) && File.Exists(Path.Combine(path, "ready"))).OrderByDescending(Directory.GetLastWriteTimeUtc).ToArray();
            // Keep the most recent launcher rollback, even when explicitly cleaning.
            foreach (var old in completed.Skip(1)) result.Add(new(old, true, TreeBytes(old)));
        }
        return result;
    }
    public static CacheCleanupResult Clean(string dataRoot, IReadOnlyList<CacheCandidate> plan)
    {
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(dataRoot)); long bytes = 0; int removed = 0, skipped = 0;
        foreach (var item in plan)
        {
            var target = Path.GetFullPath(item.Path);
            // Never accept an arbitrary path, a root, a link, or an unknown area.
            if (!Owned(root, target) || !SafeTree(root, target)) { skipped++; continue; }
            try { if (item.Directory) Directory.Delete(target, true); else File.Delete(target); bytes += item.Bytes; removed++; }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { skipped++; }
        }
        return new(bytes, removed, skipped);
    }
    private static bool Owned(string root, string path)
    {
        if (!path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) return false;
        var relative = Path.GetRelativePath(root, path).Replace('\\', '/');
        return Regex.IsMatch(relative, "\\Acache/downloads/[a-fA-F0-9]{64}\\.download(?:\\.[a-fA-F0-9]{32}\\.tmp)?\\z") || Regex.IsMatch(relative, "\\Acache/packages/[a-fA-F0-9]{32}\\z") || Regex.IsMatch(relative, "\\Acache/channels/[a-fA-F0-9]{64}\\z") || Regex.IsMatch(relative, "\\Acache/installation/runtime-[a-fA-F0-9]{32}\\z") || Regex.IsMatch(relative, "\\Aself-updates/[a-fA-F0-9]{32}\\z");
    }
    private static bool IsLink(string path) => (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
    private static bool SafeTree(string root, string path)
    {
        var full = Path.GetFullPath(path); if (!full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) || !Directory.Exists(root) || IsLink(root)) return false;
        for (var current = full; current.Length > root.Length; current = Path.GetDirectoryName(current)!)
            if ((!Directory.Exists(current) && !File.Exists(current)) || IsLink(current)) return false;
        if (Directory.Exists(full))
        {
            var pending = new Stack<string>(); pending.Push(full);
            while (pending.Count > 0)
                foreach (var child in Directory.EnumerateFileSystemEntries(pending.Pop())) { if (IsLink(child)) return false; if (Directory.Exists(child)) pending.Push(child); }
        }
        return true;
    }
    private static long TreeBytes(string path) => Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories).Sum(file => new FileInfo(file).Length);
}
