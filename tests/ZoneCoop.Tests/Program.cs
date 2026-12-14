using System.IO.Compression;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using ZoneCoop;

static class Program
{
    private static int _pass, _fail;
    private static readonly string Scratch = Path.Combine(Environment.CurrentDirectory, "tests", "scratch", Guid.NewGuid().ToString("N"));
    private static void Assert(bool condition, string message = "Assertion failed") { if (!condition) throw new Exception(message); }
    private static void Test(string name, Action test) { try { test(); _pass++; Console.WriteLine("PASS " + name); } catch (Exception error) { _fail++; Console.WriteLine("FAIL " + name + ": " + error); } }
    private static async Task TestAsync(string name, Func<Task> test) { try { await test(); _pass++; Console.WriteLine("PASS " + name); } catch (Exception error) { _fail++; Console.WriteLine("FAIL " + name + ": " + error); } }
    private static void Reject(Action action) { try { action(); } catch (InvalidDataException) { return; } throw new Exception("Invalid data was accepted"); }
    private static string Folder(string name) { var path = Path.Combine(Scratch, name); Directory.CreateDirectory(path); return path; }
    private static string Put(string path, string text) { Directory.CreateDirectory(Path.GetDirectoryName(path)!); File.WriteAllText(path, text); return path; }
    private static string Sign(RSA rsa, byte[] payload) => Convert.ToBase64String(rsa.SignData(payload, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
    private static Channel Channel(byte[] bytes) => new() { Schema = 1, Product = "zone-coop", GameVersion = "0.5.10", MinimumLauncherVersion = "0.1.0", Server = "159.224.186.228:27961", Package = new() { Url = "https://example.test/package.zip", Sha256 = Convert.ToHexString(SHA256.HashData(bytes)), Bytes = bytes.Length } };
    private static byte[] Payload(Channel channel) => Encoding.UTF8.GetBytes(System.Text.Json.JsonSerializer.Serialize(channel, Json.Options));
    private static string Zip(string name, params (string Name, string Content, int Attributes)[] entries)
    {
        var path = Path.Combine(Folder("zips"), name);
        using var archive = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var item in entries) { var entry = archive.CreateEntry(item.Name); entry.ExternalAttributes = item.Attributes; using var writer = new StreamWriter(entry.Open()); writer.Write(item.Content); }
        return path;
    }
    private static (GameProfile Profile, PackManifest Manifest, string Package) Fixture(string name)
    {
        var root = Folder(name); var game = Folder(name + "/game"); var profile = Folder(name + "/profiles/Tester/gamma");
        File.WriteAllBytes(Path.Combine(profile, "coop_player.key"), Enumerable.Range(0, 16).Select(value => (byte)value).ToArray());
        Put(Path.Combine(game, "fsgame_a.ltx"), "$app_data_root$ = true|false|" + profile + "\\\n");
        Put(Path.Combine(game, "bin/AnomalyCoopDX11AVX.exe"), "old executable"); Put(Path.Combine(game, "gamedata/scripts/rl_test.script"), "old script");
        Put(Path.Combine(profile, "user.ltx"), "user settings"); Put(Path.Combine(game, "unrelated.txt"), "keep me");
        var package = Folder(name + "/package"); Put(Path.Combine(package, "bin/AnomalyCoopDX11AVX.exe"), "new executable"); Put(Path.Combine(package, "gamedata/scripts/rl_test.script"), "new script");
        var manifest = new PackManifest { Base = "b73", Version = "0.5.10", Files = [new() { File = "bin/AnomalyCoopDX11AVX.exe", Sha256 = TrustedUpdates.Hash(Path.Combine(package, "bin/AnomalyCoopDX11AVX.exe")) }, new() { File = "gamedata/scripts/rl_test.script", Sha256 = TrustedUpdates.Hash(Path.Combine(package, "gamedata/scripts/rl_test.script")) }] };
        Json.Save(Path.Combine(package, "manifest.json"), manifest); Put(Path.Combine(package, "install.ps1"), "# not run by these tests");
        return (GameFiles.ReadProfile(game), manifest, package);
    }
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)] private static extern bool CreateHardLink(string name, string target, IntPtr attributes);
    private static async Task<int> Main(string[] args)
    {
        Directory.CreateDirectory(Scratch);
        if (args.Length == 3 && args[0] == "--inspect-package")
        {
            var folder = TrustedUpdates.Extract(args[1], Folder("actual-package"));
            var actual = TrustedUpdates.InspectPackage(folder, args[2]);
            var strings = actual.Files.Where(file => file.File.EndsWith(".xml", StringComparison.Ordinal)).ToArray();
            Assert(strings.Length == 2, "Expected both real localization files");
            Console.WriteLine($"PASS actual release archive: {actual.Files.Count} SHA-256 payloads including {strings.Length} XML string tables");
            return 0;
        }
        using var rsa = RSA.Create(2048); using var http = new HttpClient(new FakeHttp((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound))));
        var trust = new TrustedUpdates(rsa.ExportSubjectPublicKeyInfoPem(), http); var content = Encoding.UTF8.GetBytes("verified bytes"); var channel = Channel(content); var payload = Payload(channel); var signature = Sign(rsa, payload);
        Test("authentic channel", () => Assert(trust.Verify(payload, signature).Data.GameVersion == "0.5.10"));
        Test("tampered channel", () => Reject(() => trust.Verify(Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(payload).Replace("0.5.10", "0.5.11")), signature)));
        Test("wrong signing key", () => { using var other = RSA.Create(2048); Reject(() => trust.Verify(payload, Sign(other, payload))); });
        Test("invalid signature encoding", () => Reject(() => trust.Verify(payload, "bad signature!")));
        Test("unknown product refused", () => { var bad = Channel(content); bad.Product = "elsewhere"; var bytes = Payload(bad); Reject(() => trust.Verify(bytes, Sign(rsa, bytes))); });
        Test("bad schema refused", () => { var bad = Channel(content); bad.Schema = 2; var bytes = Payload(bad); Reject(() => trust.Verify(bytes, Sign(rsa, bytes))); });
        Test("semantic versions", () => { Assert(TrustedUpdates.VersionOf("0.5.10") > TrustedUpdates.VersionOf("0.5.9")); Reject(() => TrustedUpdates.VersionOf("0.5.10/../../")); Reject(() => TrustedUpdates.VersionOf("0.5")); });
        Test("artifact size limits", () => { var bad = Channel(content); bad.Package.Bytes = TrustedUpdates.MaxArtifactBytes + 1; var bytes = Payload(bad); Reject(() => trust.Verify(bytes, Sign(rsa, bytes))); });
        Test("HTTPS and credentials", () => { Reject(() => TrustedUpdates.Https("http://example.test")); Reject(() => TrustedUpdates.Https("https://user:pass@example.test/")); Assert(TrustedUpdates.Https("https://github.com/a/b").Scheme == "https"); });
        Test("invalid server refused", () => { Reject(() => GameFiles.ValidateServer("159.1.2.3:70000")); Reject(() => GameFiles.ValidateServer("x;echo:12")); Reject(() => GameFiles.ValidateServer("999.1.2.3:27961")); });
        Test("profile retains native16-byte identity", () => { var f = Fixture("profile"); Assert(f.Profile.Nick == "Tester"); Assert(new FileInfo(Path.Combine(f.Profile.ProfileDirectory, "coop_player.key")).Length == 16); });
        Test("missing profile key never regenerated", () => { var f = Fixture("missing-key"); var key = Path.Combine(f.Profile.ProfileDirectory, "coop_player.key"); File.Delete(key); Reject(() => GameFiles.ReadProfile(f.Profile.GameDir)); Assert(!File.Exists(key)); });
        Test("wrong32-byte key rejected", () => { var f = Fixture("wrong-key"); File.WriteAllBytes(Path.Combine(f.Profile.ProfileDirectory, "coop_player.key"), new byte[32]); Reject(() => GameFiles.ReadProfile(f.Profile.GameDir)); });
        Test("game arguments and no operator token", () => { var f = Fixture("arguments"); var info = GameFiles.PlayInfo(f.Profile, channel.Server); Assert(!info.UseShellExecute && info.ArgumentList.Contains("Tester") && !info.ArgumentList.Contains("-coop_operator")); Assert(info.ArgumentList[1] == "fsgame_a.ltx"); });
        foreach (var value in new[] { "../escape.script", "gamedata/scripts/../file.script", "appdata/coop_player.key", "gamedata/scripts\\evil.script", "C:/evil.script", "bin/other.exe" })
            Test("payload scope " + value, () => Reject(() => TrustedUpdates.ValidatePayloadPath(value)));
        Test("allowed payload paths", () => { TrustedUpdates.ValidatePayloadPath("gamedata/scripts/rl_factions.script"); TrustedUpdates.ValidatePayloadPath("gamedata/configs/misc/task/tm_zone.ltx"); });
        Test("localization XML stays within string tables", () =>
        {
            foreach (var lang in new[] { "eng", "rus" }) TrustedUpdates.ValidatePayloadPath($"gamedata/configs/text/{lang}/st_zone_code_lock.xml");
            foreach (var path in new[] { "gamedata/configs/ui/evil.xml", "gamedata/scripts/evil.xml", "gamedata/configs/text/eng/nested/file.xml", "gamedata/configs/text/rus/../evil.xml", "gamedata/configs/text/rus/file.xml.exe", "gamedata/configs/text/rus/key.key", "gamedata/configs/text/rus/../coop_player.key", "gamedata/configs/text/eng/file.xml:stream", "appdata/strings.xml" })
                Reject(() => TrustedUpdates.ValidatePayloadPath(path));
        });
        Test("XML localization repair preserves player identity", () =>
        {
            var fixture = Fixture("xml-repair");
            foreach (var lang in new[] { "eng", "rus" })
            {
                var path = $"gamedata/configs/text/{lang}/st_zone_code_lock.xml";
                Put(Path.Combine(fixture.Package, path), "<string_table><string id=\"lock\"><text>PIN</text></string></string_table>");
                fixture.Manifest.Files.Add(new() { File = path, Sha256 = TrustedUpdates.Hash(Path.Combine(fixture.Package, path)) });
            }
            Json.Save(Path.Combine(fixture.Package, "manifest.json"), fixture.Manifest);
            var manifest = TrustedUpdates.InspectPackage(fixture.Package, fixture.Manifest.Version);
            var key = Path.Combine(fixture.Profile.ProfileDirectory, "coop_player.key"); var before = TrustedUpdates.Hash(key);
            PackageInstall.Repair(fixture.Package, fixture.Profile, manifest, Folder("xml-backups"), () => { });
            Assert(GameFiles.Inspect(fixture.Profile.GameDir, manifest).Matches && TrustedUpdates.Hash(key) == before);
        });
        Test("ZIP traversal", () => Reject(() => TrustedUpdates.Extract(Zip("traversal.zip", ("../escape.txt", "bad", 0)), Folder("extract"))));
        Test("ZIP backslash alias", () => Reject(() => TrustedUpdates.Extract(Zip("backslash.zip", ("a\\..\\b.txt", "bad", 0)), Folder("extract"))));
        Test("ZIP case collision", () => Reject(() => TrustedUpdates.Extract(Zip("duplicate.zip", ("File.txt", "a", 0), ("file.txt", "b", 0)), Folder("extract"))));
        Test("ZIP symbolic link", () => Reject(() => TrustedUpdates.Extract(Zip("link.zip", ("link", "outside", unchecked((int)0xA1FF0000))), Folder("extract"))));
        Test("manifest hashes", () => { var f = Fixture("manifest"); Assert(TrustedUpdates.InspectPackage(f.Package, "0.5.10").Files.Count == 2); Put(Path.Combine(f.Package, "gamedata/scripts/rl_test.script"), "tampered"); Reject(() => TrustedUpdates.InspectPackage(f.Package, "0.5.10")); });
        Test("manifest does not allow duplicate destinations", () => { var f = Fixture("collision"); f.Manifest.Files.Add(f.Manifest.Files[0]); Json.Save(Path.Combine(f.Package, "manifest.json"), f.Manifest); Reject(() => TrustedUpdates.InspectPackage(f.Package, "0.5.10")); });
        Test("repair preserves profile and unrelated files", () => { var f = Fixture("repair"); var key = TrustedUpdates.Hash(Path.Combine(f.Profile.ProfileDirectory, "coop_player.key")); PackageInstall.Repair(f.Package, f.Profile, f.Manifest, Folder("backups"), () => { }); Assert(GameFiles.Inspect(f.Profile.GameDir, f.Manifest).Matches); Assert(TrustedUpdates.Hash(Path.Combine(f.Profile.ProfileDirectory, "coop_player.key")) == key); Assert(File.ReadAllText(Path.Combine(f.Profile.GameDir, "unrelated.txt")) == "keep me"); });
        Test("repair rollback on commit failure", () => { var f = Fixture("rollback"); try { PackageInstall.Repair(f.Package, f.Profile, f.Manifest, Folder("backups"), () => { }, _ => throw new IOException("injected")); throw new Exception("Failure not injected"); } catch (IOException) { } Assert(File.ReadAllText(Path.Combine(f.Profile.GameDir, "bin/AnomalyCoopDX11AVX.exe")) == "old executable"); Assert(File.ReadAllText(Path.Combine(f.Profile.GameDir, "gamedata/scripts/rl_test.script")) == "old script"); });
        Test("repair unlinks hardlinks rather than damaging base", () => { var f = Fixture("hardlink"); var target = Path.Combine(f.Profile.GameDir, "bin/AnomalyCoopDX11AVX.exe"); var original = Put(Path.Combine(Folder("hardlink/base"), "original.exe"), "shared original"); File.Delete(target); Assert(CreateHardLink(target, original, IntPtr.Zero), "CreateHardLink error " + Marshal.GetLastWin32Error()); PackageInstall.Repair(f.Package, f.Profile, f.Manifest, Folder("backups"), () => { }); Assert(File.ReadAllText(original) == "shared original"); Assert(GameFiles.Inspect(f.Profile.GameDir, f.Manifest).Matches); });
        Test("busy repair writes nothing", () => { var f = Fixture("busy"); try { PackageInstall.Repair(f.Package, f.Profile, f.Manifest, Folder("backups"), () => throw new IOException("busy")); throw new Exception("Busy guard ignored"); } catch (IOException) { } Assert(File.ReadAllText(Path.Combine(f.Profile.GameDir, "bin/AnomalyCoopDX11AVX.exe")) == "old executable"); });
        Test("corrupt repair source rolls back preceding file", () => { var f = Fixture("corrupt-source"); Put(Path.Combine(f.Package, "gamedata/scripts/rl_test.script"), "bad source"); try { PackageInstall.Repair(f.Package, f.Profile, f.Manifest, Folder("backups"), () => { }); throw new Exception("Bad source accepted"); } catch (IOException) { } Assert(File.ReadAllText(Path.Combine(f.Profile.GameDir, "bin/AnomalyCoopDX11AVX.exe")) == "old executable"); });
        await TestAsync("verified HTTPS download", async () => { using var client = new HttpClient(new FakeHttp((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(content) }))); var updates = new TrustedUpdates(rsa.ExportSubjectPublicKeyInfoPem(), client); var feed = updates.Verify(payload, signature, new Uri("https://example.test/channel.json")); var result = await updates.FetchAsync(feed, feed.Data.Package, Folder("download-ok"), null, default); Assert(File.ReadAllBytes(result).SequenceEqual(content)); });
        await TestAsync("wrong hash never reaches game folder", async () => { var cache = Folder("download-bad"); using var client = new HttpClient(new FakeHttp((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Encoding.UTF8.GetBytes("modified bytes")) }))); var updates = new TrustedUpdates(rsa.ExportSubjectPublicKeyInfoPem(), client); try { await updates.FetchAsync(updates.Verify(payload, signature), channel.Package, cache, null, default); throw new Exception("Wrong hash accepted"); } catch (InvalidDataException) { } Assert(!Directory.EnumerateFiles(cache).Any()); });
        await TestAsync("cancelled download is not installed", async () => { using var cancel = new CancellationTokenSource(); cancel.Cancel(); using var client = new HttpClient(new FakeHttp((_, token) => { token.ThrowIfCancellationRequested(); return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)); })); var updates = new TrustedUpdates(rsa.ExportSubjectPublicKeyInfoPem(), client); try { await updates.FetchAsync(updates.Verify(payload, signature), channel.Package, Folder("download-cancel"), null, cancel.Token); throw new Exception("Cancellation ignored"); } catch (OperationCanceledException) { } });
        Test("current signed release and 67 payloads", () => { var publicKey = File.ReadAllText("channel-public.pem"); using var client = new HttpClient(); var updates = new TrustedUpdates(publicKey, client); var release = Path.GetFullPath("../../outputs/Zone-Coop-Release/coop-0.5.11-launcher-0.2.2"); var online = updates.Verify(File.ReadAllBytes(Path.Combine(release, "channel.json")), File.ReadAllText(Path.Combine(release, "channel.sig"))); var archive = Path.Combine(release, "zone-coop-pack.zip"); Assert(TrustedUpdates.Matches(archive, online.Data.Package)); var extracted = TrustedUpdates.Extract(archive, Folder("real-pack")); Assert(TrustedUpdates.InspectPackage(extracted, online.Data.GameVersion).Files.Count == 67); Assert(online.Data.Launcher?.Version == "0.2.2" && online.Data.Content is not null && online.Data.Package.Url.StartsWith("https://github.com/bogdanzachepilo-beep/zone-coop/releases/download/")); });
        InstallationTests.Run(Test, Folder);
        CacheTests.Run(Test, Folder);
        ProfileTests.Run(Test, Folder);
        await ServerTests.Run(TestAsync);
        await NetworkTests.Run(Test, TestAsync, Folder);
        ManagedTests.Run(Test, Folder);
        Console.WriteLine($"ZONE COOP TESTS: {_pass} passed, {_fail} failed. Scratch: {Scratch}");
        return _fail == 0 ? 0 : 1;
    }
}

sealed class FakeHttp(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> run) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => run(request, cancellationToken);
}
