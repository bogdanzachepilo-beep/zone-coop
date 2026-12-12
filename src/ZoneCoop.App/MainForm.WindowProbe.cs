namespace ZoneCoop;
internal sealed partial class MainForm
{
    public async Task VerifyWindowAsync(string output)
    {
        if (!_preview) throw new InvalidOperationException("Window probe must use preview mode");
        Directory.CreateDirectory(output); var original = ClientSize; int corners = 0;
        // Offline -> ready -> offline must only gate launching. Installing an
        // update and choosing a profile remain possible without the server.
        _game = new("preview", "Tester", "preview"); _gameFilesMatch = true;
        _channel = new(new Channel { Server = "127.0.0.1:27961" }, [], "", null, null); _serverEndpoint = _channel.Data.Server;
        _serverReady = false; RefreshServerActions(); if (_play.Enabled) throw new InvalidOperationException("Offline play was enabled");
        _serverReady = true; RefreshServerActions(); if (!_play.Enabled) throw new InvalidOperationException("Ready server did not enable play");
        _serverReady = false; RefreshServerActions(); if (_play.Enabled) throw new InvalidOperationException("Server stop did not disable play");
        _gameFilesMatch = false; RefreshServerActions(); if (!_play.Enabled) throw new InvalidOperationException("Offline server blocked installation");
        _gameFilesMatch = true; _serverReady = true; RefreshServerActions();
        void VerifyLayoutAndPaint()
        {
            PerformLayout(); Invalidate(true); Update(); _ = CheckPreviewLayout(false);
            if (_shell.Width < ClientSize.Width - Padding.Horizontal - 2 || _shell.Height < ClientSize.Height - Padding.Vertical - 44) throw new InvalidOperationException("Workspace did not fill the resized window");
            using var actual = new Bitmap(_play.Width, _play.Height); using var expected = new Bitmap(_play.Width, _play.Height); _play.DrawToBitmap(actual, new Rectangle(Point.Empty, actual.Size));
            using (var graphics = Graphics.FromImage(expected)) SurfacePainting.Paint(_play, graphics);
            foreach (var point in new[] { new Point(0, 0), new Point(_play.Width - 1, 0), new Point(0, _play.Height - 1), new Point(_play.Width - 1, _play.Height - 1) })
            {
                var a = actual.GetPixel(point.X, point.Y); var e = expected.GetPixel(point.X, point.Y);
                if (Math.Abs(a.R - e.R) + Math.Abs(a.G - e.G) + Math.Abs(a.B - e.B) > 3) { actual.Save(Path.Combine(output, "button-actual.png")); expected.Save(Path.Combine(output, "button-background.png")); throw new InvalidOperationException("Button corner contains a stale/incorrect background: " + point + " actual=" + a + " expected=" + e); } corners++;
            }
        }
        VerifyLayoutAndPaint();
        for (int cycle = 0; cycle < 3; cycle++)
        {
            ToggleMaximize(); await Task.Delay(100); VerifyLayoutAndPaint();
            if (cycle == 0) { using var image = new Bitmap(Width, Height); DrawToBitmap(image, new Rectangle(Point.Empty, Size)); image.Save(Path.Combine(output, "maximized.png")); }
            ToggleMaximize(); await Task.Delay(100); VerifyLayoutAndPaint();
            if (ClientSize != original) throw new InvalidOperationException("Window size changed unexpectedly after restore");
        }
        foreach (var (point, expected) in new[] { (new Point(2, 2), 13), (new Point(Width - 3, 2), 14), (new Point(2, Height - 3), 16), (new Point(Width - 3, Height - 3), 17), (new Point(2, Height / 2), 10), (new Point(Width - 3, Height / 2), 11), (new Point(Width / 2, 2), 12), (new Point(Width / 2, Height - 3), 15) })
        {
            if (GetChildAtPoint(point) is not null) throw new InvalidOperationException("A child control covers the native resize edge");
            var screen = PointToScreen(point); var packed = new IntPtr((long)(uint)(((ushort)screen.Y << 16) | (ushort)screen.X));
            if (SendMessage(Handle, 0x0084, IntPtr.Zero, packed).ToInt32() != expected) throw new InvalidOperationException("Native resize hit test failed");
        }
        using (var image = new Bitmap(Width, Height)) { DrawToBitmap(image, new Rectangle(Point.Empty, Size)); image.Save(Path.Combine(output, "restored.png")); }
        Json.Save(Path.Combine(output, "window-result.json"), new { version = Program.AppVersion, maximizeRestoreCycles = 3, correctButtonCorners = corners, nativeResizeEdges = 8, workspaceFillsWindow = true, originalSizeRestored = true, serverLaunchGating = true, offlineInstallAllowed = true, changedGameOrServer = false });
    }
}
