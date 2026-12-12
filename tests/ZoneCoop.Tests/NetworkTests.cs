using System.Net;
using System.Security.Cryptography;
using System.Text;
using ZoneCoop;

static class NetworkTests
{
    private static void Assert(bool value) { if (!value) throw new Exception("Network regression assertion failed"); }
    public static async Task Run(Action<string, Action> test, Func<string, Func<Task>, Task> testAsync, Func<string, string> folder)
    {
        using var rsa = RSA.Create(2048); var key = rsa.ExportSubjectPublicKeyInfoPem(); var content = Encoding.UTF8.GetBytes("offline verified archive");
        var channel = new Channel { Schema = 1, Product = "zone-coop", GameVersion = "0.5.11", MinimumLauncherVersion = "0.2.0", Server = "159.224.186.228:27961", Package = new() { Url = "package.zip", Bytes = content.Length, Sha256 = Convert.ToHexString(SHA256.HashData(content)) } };
        var payload = Encoding.UTF8.GetBytes(System.Text.Json.JsonSerializer.Serialize(channel, Json.Options));
        var signature = Convert.ToBase64String(rsa.SignData(payload, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
        var requests = 0;
        using var unavailable = new HttpClient(new FakeHttp((_, _) => { requests++; throw new HttpRequestException("offline"); }));
        var trust = new TrustedUpdates(key, unavailable); var remote = trust.Verify(payload, signature, new Uri("https://example.test/channel.json"));
        var bundle = folder("network/bundle"); File.WriteAllBytes(Path.Combine(bundle, "package.zip"), content); File.WriteAllBytes(Path.Combine(bundle, "channel.json"), payload); File.WriteAllText(Path.Combine(bundle, "channel.sig"), signature);
        var local = trust.LoadLocal(bundle);
        test("same-version local bundle precedes cached remote metadata", () => Assert(LocalChannels.StartupOrder([remote, local]).First() == local));
        test("new same-game metadata keeps full-mod validation after an EXE-only update", () => { var newer = Json.Read<Channel>(Encoding.UTF8.GetString(payload)); newer.MinimumLauncherVersion = "0.2.2"; newer.Content = new() { Url = "content.zip", Sha256 = channel.Package.Sha256, Bytes = 1 }; var available = new VerifiedChannel(newer, [], "", new Uri("https://example.test/channel.json"), null); Assert(LocalChannels.PreferredMetadata([local, available]) == available && LocalChannels.ContentSource(local, available) == available); });
        test("bundled content remains available without HTTP despite cached online metadata", () => { var offline = Json.Read<Channel>(Encoding.UTF8.GetString(payload)); offline.Content = new() { Url = "content.zip", Sha256 = channel.Package.Sha256, Bytes = 1 }; var prepared = new VerifiedChannel(offline, [], "", null, bundle); var online = new VerifiedChannel(offline, [], "", new Uri("https://example.test/channel.json"), null); Assert(LocalChannels.ContentSource(prepared, online) == prepared); });
        await testAsync("startup refuses missing remote archive without making any HTTP request", async () =>
        {
            try { await trust.FetchAsync(remote, channel.Package, folder("network/missing"), null, default, localOnly: true); throw new Exception("Missing archive accepted"); } catch (FileNotFoundException) { }
            Assert(requests == 0);
        });
        await testAsync("offline fallback uses bundled archive and cache without HTTP", async () =>
        {
            var cache = folder("network/available"); var path = await trust.FetchAsync(local, channel.Package, cache, null, default, localOnly: true);
            Assert(File.ReadAllBytes(path).SequenceEqual(content));
            Assert(await trust.FetchAsync(remote, channel.Package, cache, null, default, localOnly: true) == path && requests == 0);
        });
        await testAsync("corrupt cached archive is refused offline", async () =>
        {
            var cache = folder("network/corrupt"); File.WriteAllText(Path.Combine(cache, channel.Package.Sha256.ToLowerInvariant() + ".download"), "corrupt");
            try { await trust.FetchAsync(remote, channel.Package, cache, null, default, localOnly: true); throw new Exception("Corrupt archive accepted"); } catch (FileNotFoundException) { }
            Assert(requests == 0);
        });
        test("import persists signed local artifacts independently of source ZIP", () =>
        {
            var saved = LocalChannels.Save(local, folder("network/channels")); File.Delete(Path.Combine(bundle, "package.zip"));
            var loaded = LocalChannels.Load(trust, saved); Assert(loaded.LocalDirectory == Path.GetFullPath(saved) && loaded.Origin is null && TrustedUpdates.Matches(Path.Combine(saved, "package.zip"), channel.Package));
        });
        test("saved remote metadata retains origin and is never mistaken for an offline bundle", () =>
        {
            var saved = LocalChannels.Save(remote, folder("network/remote-channels")); var loaded = LocalChannels.Load(trust, saved);
            Assert(loaded.Origin == remote.Origin && loaded.LocalDirectory is null);
        });
        test("tampered imported channel fails signature before use", () =>
        {
            File.WriteAllText(Path.Combine(bundle, "channel.json"), Encoding.UTF8.GetString(payload).Replace("0.5.11", "0.5.12"));
            try { trust.LoadLocal(bundle); throw new Exception("Tampered channel accepted"); } catch (InvalidDataException) { }
        });
        await testAsync("stalled response headers have a deadline", async () =>
        {
            using var client = new HttpClient(new FakeHttp(async (_, token) => { await Task.Delay(Timeout.Infinite, token); return new HttpResponseMessage(HttpStatusCode.OK); }));
            var updates = new TrustedUpdates(key, client, TimeSpan.FromMilliseconds(100));
            try { await updates.FetchAsync(remote, channel.Package, folder("network/header-timeout"), null, default); throw new Exception("Headers did not time out"); } catch (TimeoutException) { }
        });
        await testAsync("stalled download body times out and removes partial file", async () =>
        {
            var cache = folder("network/body-timeout"); using var client = new HttpClient(new FakeHttp((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new WaitingStream()) })));
            var updates = new TrustedUpdates(key, client, TimeSpan.FromMilliseconds(100));
            try { await updates.FetchAsync(remote, channel.Package, cache, null, default); throw new Exception("Body did not time out"); } catch (TimeoutException) { }
            Assert(!Directory.EnumerateFiles(cache).Any());
        });
        await testAsync("caller cancellation remains cancellation rather than a network error", async () =>
        {
            using var cancel = new CancellationTokenSource(50); using var client = new HttpClient(new FakeHttp((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new WaitingStream()) })));
            var updates = new TrustedUpdates(key, client, TimeSpan.FromSeconds(3));
            try { await updates.FetchAsync(remote, channel.Package, folder("network/body-cancel"), null, cancel.Token); throw new Exception("Cancellation ignored"); } catch (OperationCanceledException) when (cancel.IsCancellationRequested) { }
        });
        await testAsync("metadata response body is also bounded", async () =>
        {
            using var client = new HttpClient(new FakeHttp((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new WaitingStream()) })));
            var updates = new TrustedUpdates(key, client, TimeSpan.FromMilliseconds(100));
            try { await updates.LoadOnlineAsync("https://example.test/channel.json", default); throw new Exception("Metadata did not time out"); } catch (TimeoutException) { }
        });
    }
}

sealed class WaitingStream : Stream
{
    public override bool CanRead => true; public override bool CanSeek => false; public override bool CanWrite => false;
    public override long Length => throw new NotSupportedException(); public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken token = default) { await Task.Delay(Timeout.Infinite, token); return 0; }
    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    public override void Flush() => throw new NotSupportedException(); public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException(); public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}
