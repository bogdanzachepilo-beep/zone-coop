using ZoneCoop;
internal static class ProfileTests
{
    private static void Assert(bool value) { if (!value) throw new Exception("Profile identity or launch isolation failed"); }
    private static string Put(string file, string content) { Directory.CreateDirectory(Path.GetDirectoryName(file)!); File.WriteAllText(file, content); return file; }
    private static void Reject(Action action) { try { action(); } catch (InvalidDataException) { return; } throw new Exception("Invalid profile accepted"); }
    private static string Game(string root)
    {
        var game = Path.Combine(root, "game with spaces"); Put(Path.Combine(game, "bin/AnomalyCoopDX11AVX.exe"), "synthetic executable, never launched"); Put(Path.Combine(game, "fsgame_a.ltx"), "$app_data_root$ = true|false|" + Path.Combine(root, "missing/gamma") + "\\\n$game_data$ = true|true|$fs_root$|gamedata\\\n$logs$ = true|false|$app_data_root$|logs\\\n"); return game;
    }
    public static void Run(Action<string, Action> test, Func<string, string> folder)
    {
        test("fourth profile is refused without creating or changing player keys", () =>
        {
            var root = folder("profile-limit"); var game = Game(root); var store = new PlayerProfiles(Path.Combine(root, "zone"));
            var profiles = new[] { store.Create(game, "First"), store.Create(game, "Second"), store.Create(game, "Third") };
            var hashes = profiles.Select(p => TrustedUpdates.Hash(Path.Combine(p.ProfileDirectory, "coop_player.key"))).ToArray();
            Reject(() => store.Create(game, "Fourth"));
            Assert(store.List(game).Count == 3 && !Directory.Exists(Path.Combine(root, "zone/profiles/Fourth")));
            for (int i = 0; i < profiles.Length; i++) Assert(TrustedUpdates.Hash(Path.Combine(profiles[i].ProfileDirectory, "coop_player.key")) == hashes[i]);
        });
        test("create independent profiles without RayLink or shared config changes", () =>
        {
            var root = folder("profiles-new"); var game = Game(root); var original = TrustedUpdates.Hash(Path.Combine(game, "fsgame_a.ltx")); var store = new PlayerProfiles(Path.Combine(root, "zone"));
            var first = store.Create(game, "First"); var second = store.Create(game, "Second");
            var key1 = Path.Combine(first.ProfileDirectory, "coop_player.key"); var key2 = Path.Combine(second.ProfileDirectory, "coop_player.key"); Assert(new FileInfo(key1).Length == 16 && new FileInfo(key2).Length == 16 && TrustedUpdates.Hash(key1) != TrustedUpdates.Hash(key2));
            var remembered = new PlayerProfiles(Path.Combine(root, "zone")).List(game); Assert(remembered.Count == 2 && remembered.Any(p => p.ProfileDirectory == first.ProfileDirectory));
            Assert(TrustedUpdates.Hash(Path.Combine(game, "fsgame_a.ltx")) == original);
            var before = TrustedUpdates.Hash(key1); Reject(() => store.Create(game, "first")); Assert(TrustedUpdates.Hash(key1) == before);
        });
        test("native profile launch works with spaces and explicit game fs-root", () =>
        {
            var root = folder("profile-launch"); var game = Game(root); var store = new PlayerProfiles(Path.Combine(root, "own profiles")); var profile = store.Create(game, "Explorer"); var key = TrustedUpdates.Hash(Path.Combine(profile.ProfileDirectory, "coop_player.key"));
            var launch = store.PrepareLaunch(profile); var file = Path.Combine(game, launch.FileSystemConfig!); var lines = File.ReadAllLines(file); var info = GameFiles.PlayInfo(launch, "127.0.0.1:27961");
            Assert(File.Exists(file) && !info.ArgumentList[1].Contains(' ') && !Path.IsPathFullyQualified(info.ArgumentList[1]));
            Assert(lines.Count(l => l.StartsWith("$fs_root$ =")) == 1 && lines[0].Contains(game) && lines[1].Contains(profile.ProfileDirectory));
            Assert(lines.Any(l => l == "$game_data$ = true|true|$fs_root$|gamedata\\") && TrustedUpdates.Hash(Path.Combine(profile.ProfileDirectory, "coop_player.key")) == key);
        });
        test("adopting existing profile never copies or changes its identity", () =>
        {
            var root = folder("profile-existing"); var game = Game(root); var directory = Path.Combine(root, "legacy/TeoDor/gamma"); Directory.CreateDirectory(directory); var keyFile = Path.Combine(directory, "coop_player.key"); File.WriteAllBytes(keyFile, new byte[16]);
            var settings = Put(Path.Combine(directory, "user.ltx"), "unchanged legacy settings"); var store = new PlayerProfiles(Path.Combine(root, "zone")); var key = TrustedUpdates.Hash(keyFile); var config = TrustedUpdates.Hash(Path.Combine(game, "fsgame_a.ltx"));
            var profile = store.Existing(game, directory); store.Register(profile); store.PrepareLaunch(profile);
            Assert(store.List(game).Single().ProfileDirectory == Path.GetFullPath(directory) && TrustedUpdates.Hash(keyFile) == key && File.ReadAllText(settings) == "unchanged legacy settings" && TrustedUpdates.Hash(Path.Combine(game, "fsgame_a.ltx")) == config);
            File.Delete(keyFile); Reject(() => store.Existing(game, directory)); Assert(!File.Exists(keyFile));
        });
        test("invalid nicknames cannot escape profile storage", () =>
        {
            foreach (var name in new[] { "..", "../other", "A/Other", "CON", "NUL.txt", "Name.", "-name", "a", new string('x', 25), "Name|bad" }) Reject(() => PlayerProfiles.ValidateNick(name));
            Assert(PlayerProfiles.ValidateNick("Auryvex_2") == "Auryvex_2");
        });
        test("legacy underscore nickname keeps its existing character key", () =>
        {
            var root = folder("profile-legacy-name"); var game = Game(root); var directory = Path.Combine(root, "_Veteran", "gamma"); Directory.CreateDirectory(directory); var key = Path.Combine(directory, "coop_player.key"); File.WriteAllBytes(key, new byte[16]); var before = TrustedUpdates.Hash(key);
            var store = new PlayerProfiles(Path.Combine(root, "zone")); var profile = store.Existing(game, directory); store.Register(profile); Assert(profile.Nick == "_Veteran" && store.List(game).Count == 1 && TrustedUpdates.Hash(key) == before);
        });
        test("new profiles cannot inherit operator or arbitrary console commands", () =>
        {
            var root = folder("profile-settings"); var game = Game(root); var store = new PlayerProfiles(Path.Combine(root, "zone")); var profile = store.Create(game, "Safe", ["renderer renderer_r4", "rs_screenmode borderless", "vid_mode 1920x1080", "coop_operator secret", "g_god 1", "vid_mode 1920x1080;g_god 1"]);
            var lines = File.ReadAllLines(Path.Combine(profile.ProfileDirectory, "user.ltx")); Assert(lines.Length == 3 && !lines.Any(line => line.Contains("secret") || line.Contains("g_god")));
            var cache = Put(Path.Combine(root, "zone/cache/downloads", new string('a', 64) + ".download"), "old download"); var key = Path.Combine(profile.ProfileDirectory, "coop_player.key"); var original = TrustedUpdates.Hash(key); UpdateCache.Clean(Path.Combine(root, "zone"), UpdateCache.Plan(Path.Combine(root, "zone"), null, [], null)); Assert(!File.Exists(cache) && TrustedUpdates.Hash(key) == original);
        });
    }
}
