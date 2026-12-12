using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Runtime.InteropServices;

namespace ZoneCoop;
public sealed class ProfileIndex { public List<string> Directories { get; set; } = []; }
public sealed class PlayerProfiles(string dataRoot)
{
    public const int MaximumProfiles = 3;
    private readonly string _root = Path.GetFullPath(dataRoot);
    public static string ValidateNick(string nick)
    {
        nick = nick.Trim();
        if (!Regex.IsMatch(nick, "\\A[A-Za-z0-9][A-Za-z0-9_.-]{1,23}\\z") || nick.EndsWith('.') || Regex.IsMatch(nick.Split('.')[0], "\\A(CON|PRN|AUX|NUL|COM[0-9]|LPT[0-9])\\z", RegexOptions.IgnoreCase)) throw new InvalidDataException("Нік: 2–24 латинські літери, цифри, _, - або крапка; почніть із літери чи цифри.");
        return nick;
    }
    public static string ValidateGame(string gameDirectory)
    {
        var game = Path.TrimEndingDirectorySeparator(Path.GetFullPath(gameDirectory));
        if (game == Path.TrimEndingDirectorySeparator(Path.GetPathRoot(game)!) || !File.Exists(Path.Combine(game, "bin/AnomalyCoopDX11AVX.exe")) || !File.Exists(Path.Combine(game, "fsgame_a.ltx"))) throw new InvalidDataException("Оберіть папку підготовленої GAMMA з bin, gamedata та fsgame_a.ltx.");
        return game;
    }
    public GameProfile Existing(string gameDirectory, string profileDirectory)
    {
        var game = ValidateGame(gameDirectory); var path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(profileDirectory));
        var nick = Directory.GetParent(path)?.Name ?? "";
        if (!Regex.IsMatch(nick, "\\A[A-Za-z0-9_.-]{2,24}\\z") || nick is "." or "..") throw new InvalidDataException("Не вдалося визначити нік наявного профілю.");
        if (!Path.GetFileName(path).Equals("gamma", StringComparison.OrdinalIgnoreCase) || !File.Exists(Path.Combine(path, "coop_player.key")) || new FileInfo(Path.Combine(path, "coop_player.key")).Length != 16) throw new InvalidDataException("У профілі немає правильного ключа гравця. Новий ключ для цього профілю не створюється.");
        return new(game, nick, path);
    }
    public IReadOnlyList<GameProfile> List(string gameDirectory)
    {
        var paths = LoadIndex().Directories;
        var owned = Path.Combine(_root, "profiles"); if (Directory.Exists(owned) && !IsLink(owned)) paths.AddRange(Directory.EnumerateDirectories(owned).Where(path => !IsLink(path)).Select(path => Path.Combine(path, "gamma")));
        var result = new List<GameProfile>();
        foreach (var path in paths.Distinct(StringComparer.OrdinalIgnoreCase)) { try { result.Add(Existing(gameDirectory, path)); } catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException) { } }
        return result.OrderBy(profile => profile.Nick, StringComparer.OrdinalIgnoreCase).ToArray();
    }
    public void Register(GameProfile profile)
    {
        EnsureOwned(Path.Combine(_root, "profiles.lock")); Directory.CreateDirectory(_root);
        using var gate = new FileStream(Path.Combine(_root, "profiles.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        RegisterCore(profile);
    }
    private void RegisterCore(GameProfile profile)
    {
        EnsureOwned(Path.Combine(_root, "profiles.json")); _ = Existing(profile.GameDir, profile.ProfileDirectory); var index = LoadIndex();
        var known = List(profile.GameDir);
        if (!known.Any(p => p.ProfileDirectory.Equals(profile.ProfileDirectory, StringComparison.OrdinalIgnoreCase)) && known.Count >= MaximumProfiles)
            throw new InvalidDataException("На цьому комп’ютері вже є 3 профілі Zone Coop. Оберіть наявний профіль.");
        if (!index.Directories.Contains(profile.ProfileDirectory, StringComparer.OrdinalIgnoreCase)) { index.Directories.Add(profile.ProfileDirectory); Json.Save(Path.Combine(_root, "profiles.json"), index); }
    }
    public GameProfile Create(string gameDirectory, string nickname, IEnumerable<string>? visualSettings = null)
    {
        var game = ValidateGame(gameDirectory); var nick = ValidateNick(nickname);
        EnsureOwned(Path.Combine(_root, "profiles.lock")); Directory.CreateDirectory(_root);
        using var gate = new FileStream(Path.Combine(_root, "profiles.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        try { RegisterCore(GameFiles.ReadProfile(game)); } catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException) { }
        var known = List(game);
        if (known.Any(profile => profile.Nick.Equals(nick, StringComparison.OrdinalIgnoreCase))) throw new InvalidDataException("Профіль із цим ніком уже є. Оберіть його у списку.");
        if (known.Count >= MaximumProfiles) throw new InvalidDataException("На цьому комп’ютері вже є 3 профілі Zone Coop. Оберіть наявний профіль.");
        var profiles = Path.Combine(_root, "profiles"); var directory = Path.Combine(profiles, nick, "gamma");
        EnsureOwned(directory); if (Directory.Exists(Path.GetDirectoryName(directory))) throw new InvalidDataException("Папка профілю вже існує. Її файли залишено.");
        Directory.CreateDirectory(directory);
        using (var key = new FileStream(Path.Combine(directory, "coop_player.key"), FileMode.CreateNew, FileAccess.Write, FileShare.None)) key.Write(RandomNumberGenerator.GetBytes(16));
        foreach (var child in new[] { "logs", "screenshots", "savedgames", "shaders_cache" }) Directory.CreateDirectory(Path.Combine(directory, child));
        var settings = (visualSettings ?? []).Where(line => Regex.IsMatch(line, "\\A(renderer renderer_r4|rs_screenmode (borderless|windowed|fullscreen)|vid_mode [0-9]{3,5}x[0-9]{3,5}|rs_v_sync (on|off))\\z")).ToArray();
        if (settings.Length == 0) settings = ["renderer renderer_r4", "rs_screenmode borderless", "vid_mode 1280x720", "rs_v_sync off"];
        File.WriteAllLines(Path.Combine(directory, "user.ltx"), settings, new UTF8Encoding(false));
        var profile = Existing(game, directory); RegisterCore(profile); return profile;
    }
    public GameProfile PrepareLaunch(GameProfile profile)
    {
        profile = Existing(profile.GameDir, profile.ProfileDirectory);
        var id = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(profile.GameDir.ToLowerInvariant() + "|" + profile.ProfileDirectory.ToLowerInvariant()))).ToLowerInvariant();
        // b73's -fsltx parser does not understand quoted paths. Keep this
        // unique config beside the game and pass a space-free relative name.
        // Never edit the shared fsgame_a.ltx or any existing player key.
        var name = "fsgame_zc_" + id[..24] + ".ltx"; var file = Path.Combine(profile.GameDir, name);
        var template = File.ReadAllLines(Path.Combine(profile.GameDir, "fsgame_a.ltx"));
        var lines = new List<string> { "$fs_root$ = false|false|" + profile.GameDir + "\\", "$app_data_root$ = true|false|" + profile.ProfileDirectory + "\\" };
        lines.AddRange(template.Where(line => !Regex.IsMatch(line, "\\A\\s*\\$(fs_root|app_data_root)\\$\\s*=")));
        var temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try { File.WriteAllLines(temp, lines, NativeFileSystemEncoding()); File.Move(temp, file, true); } finally { if (File.Exists(temp)) File.Delete(temp); }
        return profile with { FileSystemConfig = name };
    }
    private ProfileIndex LoadIndex() { var file = Path.Combine(_root, "profiles.json"); return File.Exists(file) ? Json.Read<ProfileIndex>(File.ReadAllText(file)) : new(); }
    private void EnsureOwned(string path)
    {
        var full = Path.GetFullPath(path); if (!full.StartsWith(Path.TrimEndingDirectorySeparator(_root) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Папка профілю поза сховищем Zone Coop.");
        for (var current = full; current is not null && current.Length >= _root.Length; current = Path.GetDirectoryName(current)) if (Directory.Exists(current) && IsLink(current)) throw new InvalidDataException("Сховище профілів містить папку-посилання. Запис відхилено.");
    }
    private static bool IsLink(string path) => (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
    private static Encoding NativeFileSystemEncoding()
    {
        // The engine uses the Windows ANSI filesystem APIs, not UTF-16. Use
        // the same code page for paths; a UTF-8 BOM would break its first alias.
        uint page = OperatingSystem.IsWindows() ? GetACP() : 65001;
        if (page == 65001) return new UTF8Encoding(false, true);
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        return Encoding.GetEncoding((int)page, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
    }
    [DllImport("kernel32.dll")] private static extern uint GetACP();
}
