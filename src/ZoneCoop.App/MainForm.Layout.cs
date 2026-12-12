using System.Diagnostics;
using System.Runtime.InteropServices;

namespace ZoneCoop;

internal sealed partial class MainForm
{
    private TableLayoutPanel _shell = null!;
    private Panel _home = null!, _downloads = null!;
    private StartupOverlay _startup = null!;
    private LauncherButton _homeNav = null!, _downloadsNav = null!;
    private readonly Label _launcherState = TextLabel("Перевіряємо версію…", 9, Muted), _downloadStatus = TextLabel("", 10, Muted), _gameDownloadState = TextLabel("", 10, Muted), _appDownloadState = TextLabel("", 10, Muted);
    private readonly LauncherProgress _downloadProgress = new() { Dock = DockStyle.Fill, Margin = Padding.Empty };
    private readonly Button _downloadGame = Button("Перевірити пакет"), _downloadApp = Button("Оновити лаунчер"), _downloadCheck = Button("Перевірити оновлення"), _downloadCancel = Button("Скасувати");

    private void BuildLayout()
    {
        Text = "Zone Coop"; Icon = Artwork.Icon(); BackColor = Background; ForeColor = Ink; Font = new Font("Segoe UI", 10); FormBorderStyle = FormBorderStyle.None; ClientSize = new Size(1152, 736); MinimumSize = new Size(1000, 675); StartPosition = FormStartPosition.CenterScreen; AutoScaleMode = AutoScaleMode.Dpi;
        DoubleBuffered = true; Padding = new Padding(7); var backdrop = new ScenePanel { Dock = DockStyle.Fill }; Controls.Add(backdrop);
        var frame = Grid(); frame.BackColor = Color.Transparent; frame.RowCount = 2; frame.RowStyles.Add(new RowStyle(SizeType.Absolute, 42)); frame.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); backdrop.Controls.Add(frame);
        frame.Controls.Add(BuildChrome(), 0, 0); var workspace = ClearPanel(); frame.Controls.Add(workspace, 0, 1);
        _shell = new SurfaceGrid { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty, Visible = _preview }; _shell.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        _shell.BackColor = Color.Transparent; _shell.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 216)); _shell.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); workspace.Controls.Add(_shell);
        var railSurface = new GlassPanel { Dock = DockStyle.Fill, Margin = new Padding(8, 0, 0, 10) }; _shell.Controls.Add(railSurface, 0, 0);
        var rail = Grid(); rail.BackColor = Color.Transparent; rail.Padding = new Padding(14, 20, 14, 14); rail.RowCount = 8;
        foreach (var height in new[] { 94, 68, 28, 252, 0, 44, 12, 38 }) rail.RowStyles.Add(height == 0 ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.Absolute, height)); railSurface.Controls.Add(rail);
        var brand = ClearPanel(); var mark = new BrandMark { Bounds = new Rectangle(4, 1, 58, 58) }; brand.Controls.Add(mark);
        var logo = TextLabel("ZONE\nCOOP", 17, Ink); logo.Font = new Font("Segoe UI", 17, FontStyle.Bold); logo.Location = new Point(75, 0); brand.Controls.Add(logo);
        var tag = TextLabel("СВІЙ СЕРВЕР. СПІЛЬНА ЗОНА.", 7.2f, Muted); tag.Location = new Point(5, 78); brand.Controls.Add(tag); rail.Controls.Add(brand, 0, 0);
        var identity = new GlassPanel { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 4) }; var profileCaption = TextLabel("ВАШ ПРОФІЛЬ", 7.5f, Muted); profileCaption.Location = new Point(14, 11); identity.Controls.Add(profileCaption);
        _profile.Font = new Font("Segoe UI", 12, FontStyle.Bold); _profile.AutoSize = false; _profile.AutoEllipsis = true; _profile.SetBounds(14, 30, 154, 28); identity.Controls.Add(_profile); rail.Controls.Add(identity, 0, 1);
        var menuCaption = TextLabel("МЕНЮ", 7.5f, Muted); menuCaption.Margin = new Padding(8, 16, 0, 0); rail.Controls.Add(menuCaption, 0, 2);
        var navs = Grid(); navs.RowCount = 6; for (int i = 0; i < 6; i++) navs.RowStyles.Add(new RowStyle(SizeType.Percent, 100f / 6));
        _homeNav = Nav("Грати", "play", true); _downloadsNav = Nav("Завантаження", "download"); var settings = Nav("Налаштування", "settings"); var logs = Nav("Журнал", "folder"); var help = Nav("Як оновлювати", "help");
        var profiles = Nav("Профілі", "profile"); profiles.Click += (_, _) => Profiles(); _profile.Click += (_, _) => Profiles(); _profile.Cursor = Cursors.Hand;
        foreach (var nav in new[] { _homeNav, _downloadsNav, profiles, settings, logs, help }) navs.Controls.Add(nav); rail.Controls.Add(navs, 0, 3);
        var shortcut = Nav("Створити ярлик", "desktop"); shortcut.AccessibleDescription = "Створити ярлик Zone Coop на робочому столі"; rail.Controls.Add(shortcut, 0, 5);
        var foot = TextLabel("Лаунчер " + Program.AppVersion + "\nG.A.M.M.A. · Zone Coop", 8, Muted); foot.Margin = new Padding(8, 0, 0, 0); rail.Controls.Add(foot, 0, 7);
        var scene = ClearPanel(); _shell.Controls.Add(scene, 1, 0);
        _home = ClearPanel(); scene.Controls.Add(_home);
        var content = Grid(); content.BackColor = Color.Transparent; content.Padding = new Padding(34, 28, 34, 24); content.RowCount = 3; content.RowStyles.Add(new RowStyle(SizeType.Absolute, 207)); content.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); content.RowStyles.Add(new RowStyle(SizeType.Absolute, 320)); _home.Controls.Add(content);
        var hero = ClearPanel(); content.Controls.Add(hero, 0, 0);
        var overline = TextLabel("G.A.M.M.A.  /  КООПЕРАТИВ", 8.3f, Accent); overline.Location = new Point(0, 1); hero.Controls.Add(overline);
        var heading = TextLabel("Зона ближче,\nколи ви разом.", 31, Ink); heading.Font = new Font("Segoe UI", 31, FontStyle.Bold); heading.Location = new Point(-3, 27); hero.Controls.Add(heading);
        var intro = TextLabel("Збирай команду. Залишай свій слід.\nОдна спільна Зона — окрема історія кожної фракції.", 10, Color.FromArgb(188, 202, 185)); intro.Location = new Point(0, 147); hero.Controls.Add(intro);
        var badge = new GlassPanel { Size = new Size(128, 76), Anchor = AnchorStyles.Top | AnchorStyles.Right };
        var versionCaption = TextLabel("ПАКЕТ ГРИ", 7.5f, Muted); versionCaption.Location = new Point(14, 12); badge.Controls.Add(versionCaption); _version.Font = new Font("Segoe UI", 19, FontStyle.Bold); _version.Location = new Point(11, 29); badge.Controls.Add(_version); hero.Controls.Add(badge); badge.Location = new Point(hero.ClientSize.Width - badge.Width, 1); hero.Resize += (_, _) => badge.Location = new Point(hero.ClientSize.Width - badge.Width, 1);
        var deck = new GlassPanel { Dock = DockStyle.Fill, Margin = Padding.Empty, Padding = new Padding(22, 18, 22, 14) }; content.Controls.Add(deck, 0, 2);
        var deckBody = Grid(); deckBody.BackColor = Color.Transparent; deckBody.RowCount = 8;
        foreach (var height in new[] { 51, 22, 56, 29, 4, 64, 36, 0 }) deckBody.RowStyles.Add(height == 0 ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.Absolute, height)); deck.Controls.Add(deckBody);
        var serverRow = ClearPanel(); _serverCaption.Location = Point.Empty; serverRow.Controls.Add(_serverCaption); _server.Location = new Point(-1, 17); _server.Font = new Font("Segoe UI", 13); serverRow.Controls.Add(_server);
        _location.AutoSize = false; _location.AutoEllipsis = true; _location.TextAlign = ContentAlignment.MiddleRight; _location.Anchor = AnchorStyles.Top | AnchorStyles.Right; serverRow.Controls.Add(_location); serverRow.Resize += (_, _) => _location.SetBounds(Math.Max(270, serverRow.Width - 300), 17, Math.Min(300, serverRow.Width - 270), 24); deckBody.Controls.Add(serverRow, 0, 0);
        deckBody.Controls.Add(TextLabel("У ЦЬОМУ ВИПУСКУ", 7.5f, Accent), 0, 1); _notes.AutoSize = false; _notes.AutoEllipsis = true; _notes.Font = new Font("Segoe UI", 9.5f); _notes.Dock = DockStyle.Fill; deckBody.Controls.Add(_notes, 0, 2);
        _status.AutoSize = false; _status.AutoEllipsis = true; _status.Font = new Font("Segoe UI", 9); _status.Dock = DockStyle.Fill; deckBody.Controls.Add(_status, 0, 3); deckBody.Controls.Add(_progress, 0, 4);
        var actions = Grid(3); actions.Padding = new Padding(0, 12, 0, 0); actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 37)); actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 34)); actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 29));
        _play.Font = new Font("Segoe UI", 11, FontStyle.Bold); foreach (var button in new[] { _play, _check, _repair }) { button.Dock = DockStyle.Fill; button.Margin = new Padding(0, 0, 8, 3); actions.Controls.Add(button); } _repair.Margin = new Padding(0, 0, 0, 3); deckBody.Controls.Add(actions, 0, 5);
        var optional = new SurfaceFlow { Dock = DockStyle.Fill, BackColor = Color.Transparent, WrapContents = false, Margin = Padding.Empty }; foreach (var button in new[] { _appUpdate, _operator, _cancel }) { button.Height = 32; button.Width = 163; button.Font = new Font("Segoe UI", 9); optional.Controls.Add(button); } deckBody.Controls.Add(optional, 0, 6);
        _launcherState.Dock = DockStyle.Fill; _launcherState.AutoSize = false; _launcherState.AutoEllipsis = true; deckBody.Controls.Add(_launcherState, 0, 7);
        BuildDownloads(scene); _appUpdate.Visible = _operator.Visible = _cancel.Visible = false;
        _play.Click += async (_, _) => await Work(PlayOrInstallAsync); _homeNav.Click += (_, _) => ShowDownloads(false); _downloadsNav.Click += (_, _) => ShowDownloads(true);
        _check.Click += async (_, _) => await Work(CheckOnlineAsync); _repair.Click += async (_, _) => await Work(RepairAsync); _appUpdate.Click += async (_, _) => await Work(UpdateLauncherAsync); _operator.Click += async (_, _) => await Work(PlayOperatorAsync); _cancel.Click += (_, _) => _cancellation?.Cancel();
        settings.Click += (_, _) => Settings(); logs.Click += (_, _) => { Directory.CreateDirectory(Program.DataRoot); Process.Start(new ProcessStartInfo("explorer.exe", Program.DataRoot) { UseShellExecute = true })?.Dispose(); };
        shortcut.Click += (_, _) => { try { var path = DesktopShortcut.Create(); _status.Text = "Ярлик Zone Coop створено на робочому столі."; } catch (Exception error) { MessageBox.Show(error.Message, "Zone Coop"); } };
        help.Click += (_, _) => MessageBox.Show("Один раз оберіть свою готову GAMMA у налаштуваннях.\n\n«Завантаження» показує стан модів і лаунчера. Оновлення лаунчера перевіряється при запуску й встановлюється автоматично. Моди та рушій встановлюються разом після натискання кнопки оновлення.\n\nСтарі завантаження можна видалити в налаштуваннях. Поточний пакет і резервна копія останнього оновлення залишаться.\n\nДля власника сервера є необов'язковий локальний admin-game.ps1 у налаштуваннях.", "Як оновлювати Zone Coop", MessageBoxButtons.OK, MessageBoxIcon.Information);
        _startup = new StartupOverlay { Visible = !_preview }; workspace.Controls.Add(_startup); _startup.BringToFront(); _status.TextChanged += (_, _) => { _startup.Message = _status.Text; _downloadStatus.Text = _status.Text; }; _progress.ValueChanged += (_, _) => _downloadProgress.Value = _progress.Value;
        Shown += async (_, _) => { if (_preview) return; StartServerMonitor(); await Work(async () => { try { await InitializeAsync(); if (LauncherUpdateAvailable && _preferences.AutoUpdateLauncher) await UpdateLauncherAsync(); } finally { if (!_restarting) await ShowWorkspaceAsync(); } }); };
        FormClosing += (_, e) => { if (_applying) { e.Cancel = true; _status.Text = "Дочекайтеся завершення встановлення."; } else _cancellation?.Cancel(); };
    }
    private static TableLayoutPanel Grid(int columns = 1) { var grid = new SurfaceGrid { Dock = DockStyle.Fill, ColumnCount = columns, Margin = Padding.Empty, Padding = Padding.Empty }; if (columns == 1) grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); return grid; }
    private static Panel ClearPanel() => new SurfacePanel { Dock = DockStyle.Fill, BackColor = Color.Transparent, Margin = Padding.Empty };
    private static Label TextLabel(string text, float size, Color color) => new SurfaceLabel { Text = text, AutoSize = true, Font = new Font("Segoe UI", size), ForeColor = color, BackColor = Color.Transparent, Margin = Padding.Empty };
    private static LauncherButton Button(string text, bool primary = false) => new() { Text = text, Primary = primary, Width = 170, Height = 38, Font = new Font("Segoe UI", 9.3f, primary ? FontStyle.Bold : FontStyle.Regular), Margin = new Padding(0, 0, 8, 5) };
    private static LauncherButton Nav(string text, string glyph, bool selected = false) => new() { Text = text, Navigation = true, Glyph = glyph, Selected = selected, Dock = DockStyle.Fill, Font = new Font("Segoe UI", 10), Margin = new Padding(0, 2, 0, 3) };
    private async Task ShowWorkspaceAsync()
    {
        _startup.Message = _launcherState.Text; _shell.Visible = true; _shell.PerformLayout(); await Task.Delay(480); if (IsDisposed) return;
        using var bitmap = new Bitmap(_shell.Width, _shell.Height); _shell.DrawToBitmap(bitmap, new Rectangle(Point.Empty, _shell.Size)); await _startup.RevealAsync(new Bitmap(bitmap));
    }
    private void RefreshVersionState()
    {
        if (_launcherState is null) return;
        _launcherState.Text = LauncherUpdateAvailable ? "Доступна нова версія лаунчера — " + _channel?.Data.Launcher?.Version : _checkedOnline ? "Ви використовуєте актуальну версію лаунчера " + Program.AppVersion : _onlineFailed ? "Перевірка недоступна · локальна версія " + Program.AppVersion : "Локальна версія лаунчера " + Program.AppVersion + " · очікуємо перевірку";
        RefreshDownloads();
    }
    private void ShowDownloads(bool show) { _home.Visible = !show; _downloads.Visible = show; if (show) _downloads.BringToFront(); _homeNav.Selected = !show; _downloadsNav.Selected = show; _homeNav.Invalidate(); _downloadsNav.Invalidate(); RefreshDownloads(); }
    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); if (OperatingSystem.IsWindowsVersionAtLeast(10)) { int dark = 1; _ = DwmSetWindowAttribute(Handle, 20, ref dark, sizeof(int)); } }
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
    private bool LauncherUpdateAvailable => _channel?.Data.Launcher?.Version is string version && TrustedUpdates.VersionOf(version) > TrustedUpdates.VersionOf(Program.AppVersion);
    public void PreparePreview(string mode = "home")
    {
        _shell.Visible = true; _version.Text = "0.5.10"; _profile.Text = "TeoDor"; _location.Text = @"D:\Stalkonlik\GAMMA\game"; _checkedOnline = true;
        _notes.Text = "• Окремий прогрес і камери фракцій.\n• Оновлення модів та рушія встановлюються разом.\n• Карти аномалій та завдання укриття.";
        _status.Text = "Усі файли перевірено. Можна грати."; _play.Text = "Грати  →"; _progress.Value = 100; _appUpdate.Visible = _operator.Visible = _cancel.Visible = false; RefreshVersionState();
        _startup.Visible = mode == "splash"; if (mode == "splash") { _shell.Visible = false; _startup.Message = "Перевіряємо актуальну версію лаунчера…"; _startup.BringToFront(); }
        if (mode == "compact") { ClientSize = new Size(1000, 675); _operator.Visible = true; _appUpdate.Visible = true; }
        if (mode == "downloads") { ShowDownloads(true); _gameDownloadState.Text = "Пакет 0.5.10 · встановлено\nМоди та рушій відповідають версії сервера."; _appDownloadState.Text = "Версія " + Program.AppVersion + " · актуальна\nАвтоматичне оновлення при запуску."; }
    }
    public object CheckPreviewLayout(bool splash)
    {
        if (splash) return new { mode = "splash", size = ClientSize.ToString(), version = Program.AppVersion };
        var buttons = new List<object>();
        void Inspect(Control parent)
        {
            foreach (Control child in parent.Controls)
            {
                if (!child.Visible) continue;
                if (child is Button) { if (child.Width < 70 || child.Height < 25 || child.Left < 0 || child.Top < 0 || child.Right > parent.ClientSize.Width + 1 || child.Bottom > parent.ClientSize.Height + 1) throw new InvalidOperationException("Кнопка за межами області: " + child.Text + " " + child.Bounds); buttons.Add(new { text = child.Text, bounds = child.Bounds.ToString() }); }
                Inspect(child);
            }
        }
        Inspect(_shell); return new { version = Program.AppVersion, size = ClientSize.ToString(), buttons };
    }
    public async Task VerifyStartupAsync(string output)
    {
        if (!_preview) throw new InvalidOperationException("UI probe must use preview mode");
        _channel = new VerifiedChannel(new Channel { Launcher = new Artifact { Version = "9.0.0" } }, [], "", null, null); RefreshActions();
        if (!LauncherUpdateAvailable || _appUpdate.Visible) throw new InvalidOperationException("Hidden startup must detect launcher update independently of control visibility");
        _channel = null; _checkedOnline = true; _appUpdate.Visible = false; RefreshVersionState();
        var watch = Stopwatch.StartNew(); await ShowWorkspaceAsync();
        if (_startup.Visible || !_shell.Visible || watch.ElapsedMilliseconds < 300) throw new InvalidOperationException("Startup transition did not complete");
        Json.Save(Path.Combine(output, "startup-result.json"), new { version = Program.AppVersion, animatedTransition = true, elapsedMilliseconds = watch.ElapsedMilliseconds, updateDetectedWhileWorkspaceHidden = true, workspaceShown = true, borderless = FormBorderStyle == FormBorderStyle.None, changedGameOrServer = false });
        using var bitmap = new Bitmap(Width, Height); DrawToBitmap(bitmap, new Rectangle(Point.Empty, Size)); bitmap.Save(Path.Combine(output, "after-transition.png"));
    }
}
