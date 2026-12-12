using System.Diagnostics;

namespace ZoneCoop;

internal sealed partial class MainForm
{
    public async Task VerifyOfflineStartupAsync(string output, OfflineProbeHttp network)
    {
        _cacheOverride = Path.Combine(output, "isolated-cache");
        var bundle = Path.Combine(AppContext.BaseDirectory, "bundled");
        var local = _updates.LoadLocal(bundle);
        // Reproduce the friend's cached-online-metadata + bundled-same-version
        // setup with an empty artifact cache and a server that never responds.
        var remote = _updates.Verify(local.Payload, local.Signature, new Uri("https://example.test/channel.json"));
        _preferences.CachedChannelFolder = LocalChannels.Save(remote, Path.Combine(Cache, "channels"));
        var watch = Stopwatch.StartNew(); await InitializeAsync();
        if (_channel?.LocalDirectory is null || _manifest?.Files.Count != 67 || network.Requests != 0) throw new InvalidOperationException("Startup did not select the verified offline bundle without HTTP.");
        await ShowWorkspaceAsync();
        if (!_shell.Visible || _startup.Visible) throw new InvalidOperationException("Workspace is still covered by the startup screen.");
        var openedMs = watch.ElapsedMilliseconds;
        using var deadline = new CancellationTokenSource(250);
        var pending = CheckChannelAsync(deadline.Token);
        await Task.Delay(50);
        if (! _shell.Visible || ! _check.Enabled || pending.IsCompleted || network.Requests == 0) throw new InvalidOperationException("The pending network request blocks the workspace.");
        try { await pending; throw new InvalidOperationException("Stalled network unexpectedly completed."); } catch (OperationCanceledException) when (deadline.IsCancellationRequested) { }
        if (_channel?.LocalDirectory is null || _manifest?.Files.Count != 67) throw new InvalidOperationException("Offline package changed after a failed check.");
        using var bitmap = new Bitmap(Width, Height); DrawToBitmap(bitmap, new Rectangle(Point.Empty, Size)); bitmap.Save(Path.Combine(output, "offline-workspace.png"));
        Json.Save(Path.Combine(output, "offline-result.json"), new { version = Program.AppVersion, package = _channel.Data.GameVersion, payloads = _manifest.Files.Count, startupHttpRequests = 0, openedMs, networkPendingWhileUsable = true, failedCheckRetainedPackage = true });
    }
}

internal sealed class OfflineProbeHttp : HttpMessageHandler
{
    public int Requests { get; private set; }
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        Requests++; await Task.Delay(Timeout.Infinite, token); throw new InvalidOperationException("Unreachable");
    }
}
