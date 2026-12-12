using System.Security.Cryptography;

namespace ZoneCoop;

internal sealed partial class MainForm
{
    public async Task VerifyManagedUiAsync(string source, string output, OfflineProbeHttp network)
    {
        _cacheOverride = Path.Combine(output, "isolated-cache"); await InitializeAsync();
        var local = _channel ?? throw new InvalidDataException("Missing signed starter");
        if (local.Data.Content is null) throw new InvalidDataException("Starter lacks server content");
        // Simulate metadata cached before an update, with all internet requests
        // stalled. The bundled content must still prepare the real game.
        _availableChannel = _updates.Verify(local.Payload, local.Signature, new Uri("https://example.test/channel.json"));
        var directory = Path.Combine(output, "profiles", "Probe", "gamma"); Directory.CreateDirectory(directory);
        var key = Path.Combine(directory, "coop_player.key"); File.WriteAllBytes(key, RandomNumberGenerator.GetBytes(16)); var before = TrustedUpdates.Hash(key);
        _game = new GameProfile(Path.GetFullPath(source), "Probe", directory);
        await PrepareOnlineGameAsync();
        if (!ManagedReady || network.Requests != 0 || _contentSnapshot?.Files.Count != 23095) throw new InvalidOperationException("The full offline preparation is not ready.");
        var launch = ProfilesStore.PrepareLaunch(OnlineProfile(_game));
        if (launch.GameDir == _game.GameDir || launch.ProfileDirectory != directory || TrustedUpdates.Hash(key) != before) throw new InvalidOperationException("Online preparation changed the character identity.");
        var fs = Path.Combine(launch.GameDir, launch.FileSystemConfig!);
        try
        {
            var lines = File.ReadAllLines(fs); if (!lines.Any(line => line.StartsWith("$fs_root$ = false|false|" + launch.GameDir)) || !lines.Any(line => line.StartsWith("$app_data_root$ = true|false|" + directory))) throw new InvalidOperationException("The online launch does not use isolated game data and the selected profile.");
            RefreshDetails(); _shell.Visible = true; _startup.Visible = false; ShowDownloads(true); PerformLayout();
            using var bitmap = new Bitmap(Width, Height); DrawToBitmap(bitmap, new Rectangle(Point.Empty, Size)); bitmap.Save(Path.Combine(output, "managed-downloads.png"));
            Json.Save(Path.Combine(output, "managed-ui-result.json"), new { version = Program.AppVersion, approvedFiles = _contentSnapshot.Files.Count, offlineHttpRequests = network.Requests, isolatedLaunch = true, identityRetained = true, launchedGame = false });
        }
        finally { if (Path.GetDirectoryName(Path.GetFullPath(fs)) == launch.GameDir) File.Delete(fs); }
    }
}
