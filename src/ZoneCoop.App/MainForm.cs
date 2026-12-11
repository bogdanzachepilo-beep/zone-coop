using System.Diagnostics;
using System.Net.Http.Headers;
using System.Text.Json;

namespace ZoneCoop;

internal sealed class MainForm : Form
{
    private static readonly Color Background = Color.FromArgb(19, 23, 22), Surface = Color.FromArgb(28, 34, 31), Muted = Color.FromArgb(158, 169, 156), Accent = Color.FromArgb(221, 181, 103), Ink = Color.FromArgb(235, 237, 225);
    private readonly Label _status = TextLabel("Готуємо Zone Coop…", 11, Muted), _version = TextLabel("Пакет —", 25, Ink), _profile = TextLabel("Оберіть папку готової GAMMA", 11, Ink), _location = TextLabel("", 9, Muted), _server = TextLabel("159.224.186.228:27961", 13, Ink);
    private readonly Label _notes = TextLabel("", 11, Muted);
    private readonly Button _play = Button("Обрати папку гри", true), _check = Button("Перевірити оновлення"), _repair = Button("Відновити файли"), _appUpdate = Button("Оновити лаунчер"), _operator = Button("Адмінський запуск"), _cancel = Button("Скасувати");
    private readonly ProgressBar _progress = new() { Dock = DockStyle.Fill, Height = 8, Style = ProgressBarStyle.Continuous };
    private readonly HttpClient _http;
    private readonly TrustedUpdates _updates;
    private readonly LauncherConfig _config;
    private Preferences _preferences;
    private readonly bool _preview;
    private readonly string _preferencesPath = Path.Combine(Program.DataRoot, "settings.json");
    private VerifiedChannel? _channel;
    private PackManifest? _manifest;
    private string? _packageFolder;
    private GameProfile? _game;
    private CancellationTokenSource? _cancellation;
    private bool _busy, _applying;

    public MainForm(bool preview)
    {
        _preview = preview;
        _http = new HttpClient { Timeout = TimeSpan.FromMinutes(12) }; _http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("ZoneCoop", Program.AppVersion));
        _updates = new TrustedUpdates(Program.PublicKey(), _http);
        var config = Path.Combine(AppContext.BaseDirectory, "launcher-config.json");
        _config = File.Exists(config) ? Json.Read<LauncherConfig>(File.ReadAllText(config)) : new LauncherConfig();
        try { _preferences = !preview && File.Exists(_preferencesPath) ? Json.Read<Preferences>(File.ReadAllText(_preferencesPath)) : new Preferences(); }
        catch (Exception error) when (error is IOException or JsonException) { _preferences = new Preferences(); }
        Text = "Zone Coop"; BackColor = Background; ForeColor = Ink; Font = new Font("Segoe UI", 10); ClientSize = new Size(1030, 650); MinimumSize = new Size(920, 660); StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.Dpi;
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 }; layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 202)); layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); Controls.Add(layout);
        var rail = new Panel { Dock = DockStyle.Fill, BackColor = Surface, Padding = new Padding(24, 33, 22, 20) }; layout.Controls.Add(rail, 0, 0);
        var railFlow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false }; rail.Controls.Add(railFlow);
        var logo = TextLabel("ZONE\nCOOP", 27, Accent); logo.AutoSize = false; logo.Size = new Size(156, 112); logo.Font = new Font("Segoe UI", 27, FontStyle.Bold); railFlow.Controls.Add(logo);
        var railTag = TextLabel("СВІЙ СЕРВЕР.\nСПІЛЬНА ЗОНА.", 8, Muted); railTag.Size = new Size(150, 70); railFlow.Controls.Add(railTag);
        var nav = Button("Грати"); nav.Width = 154; nav.BackColor = Color.FromArgb(53, 62, 49); railFlow.Controls.Add(nav);
        var settings = Button("Налаштування"); settings.Width = 154; railFlow.Controls.Add(settings);
        var logs = Button("Відкрити журнал"); logs.Width = 154; railFlow.Controls.Add(logs);
        var help = Button("Як оновлювати"); help.Width = 154; railFlow.Controls.Add(help);
        var credit = TextLabel("ZONE COOP\nЛаунчер " + Program.AppVersion + "\nGAMMA / RayLink Engine", 8, Muted); credit.Size = new Size(155, 90); credit.Margin = new Padding(0, 38, 0, 0); railFlow.Controls.Add(credit);
        var body = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(34, 26, 34, 22), ColumnCount = 1, RowCount = 6 };
        foreach (var row in new[] { 74, 90, 90, 0, 42, 120 }) body.RowStyles.Add(row == 0 ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.Absolute, row)); layout.Controls.Add(body, 1, 0);
        var header = new Panel { Dock = DockStyle.Fill }; header.Controls.Add(TextLabel("Зона чекає.", 26, Ink)); var subtitle = TextLabel("G.A.M.M.A.  /  КООПЕРАТИВ", 9, Accent); subtitle.Location = new Point(1, 48); header.Controls.Add(subtitle); body.Controls.Add(header, 0, 0);
        var release = Card("ПОТОЧНИЙ ПАКЕТ", _version); body.Controls.Add(release, 0, 1);
        var identity = Card("ВАШ ПРОФІЛЬ", _profile); _profile.Font = new Font("Segoe UI", 13, FontStyle.Bold); _profile.Location = new Point(18, 26); _location.Location = new Point(18, 55); _location.MaximumSize = new Size(660, 25); _location.AutoEllipsis = true; identity.Controls.Add(_location); body.Controls.Add(identity, 0, 2);
        var information = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(0, 16, 0, 0) }; information.RowStyles.Add(new RowStyle(SizeType.Absolute, 23)); information.RowStyles.Add(new RowStyle(SizeType.Absolute, 30)); information.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        information.Controls.Add(TextLabel("СЕРВЕР", 8, Accent)); information.Controls.Add(_server); _notes.Dock = DockStyle.Fill; _notes.MaximumSize = new Size(690, 0); information.Controls.Add(_notes); body.Controls.Add(information, 0, 3);
        var statusPanel = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2, ColumnCount = 1 }; statusPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); statusPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 6)); _status.Dock = DockStyle.Fill; _status.AutoEllipsis = true; statusPanel.Controls.Add(_status); statusPanel.Controls.Add(_progress); body.Controls.Add(statusPanel, 0, 4);
        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = true, AutoScroll = true, Padding = new Padding(0, 10, 0, 0) }; _play.Width = 205; _play.Height = 48; _check.Width = 205; _repair.Width = 173; foreach (var button in new[] { _play, _check, _repair, _appUpdate, _operator, _cancel }) actions.Controls.Add(button); body.Controls.Add(actions, 0, 5);
        _appUpdate.Visible = false; _operator.Visible = false; _cancel.Visible = false;
        _play.Click += async (_, _) => await Work(PlayOrInstallAsync); nav.Click += (_, _) => _play.Focus();
        _check.Click += async (_, _) => await Work(CheckOnlineAsync);
        _repair.Click += async (_, _) => await Work(RepairAsync);
        _appUpdate.Click += async (_, _) => await Work(UpdateLauncherAsync);
        _operator.Click += async (_, _) => await Work(PlayOperatorAsync);
        _cancel.Click += (_, _) => _cancellation?.Cancel();
        settings.Click += (_, _) => Settings();
        logs.Click += (_, _) => { Directory.CreateDirectory(Program.DataRoot); Process.Start(new ProcessStartInfo("explorer.exe", Program.DataRoot) { UseShellExecute = true })?.Dispose(); };
        help.Click += (_, _) => MessageBox.Show("Гравцю: один раз оберіть підготовлену папку GAMMA. Далі натискайте «Грати». Оновлення модів і рушія лаунчер запропонує разом.\n\nНові випуски завантажуються з GitHub Releases. Якщо інтернет недоступний, можна користуватися останнім перевіреним пакетом.\n\nКлюч персонажа, гроші й серверний прогрес лаунчер не змінює. Для адміністратора можна обрати власний локальний admin-game.ps1 у налаштуваннях.", "Zone Coop", MessageBoxButtons.OK, MessageBoxIcon.Information);
        Shown += async (_, _) => { if (!_preview) await Work(InitializeAsync); };
        FormClosing += (_, e) => { if (_applying) { e.Cancel = true; _status.Text = "Дочекайтеся завершення встановлення."; } else _cancellation?.Cancel(); };
    }
    private static Label TextLabel(string text, float size, Color color) => new() { Text = text, AutoSize = true, Font = new Font("Segoe UI", size), ForeColor = color, BackColor = Color.Transparent, Margin = new Padding(0) };
    private static Button Button(string text, bool primary = false) => new() { Text = text, Width = 170, Height = 36, FlatStyle = FlatStyle.Flat, BackColor = primary ? Accent : Color.FromArgb(41, 48, 42), ForeColor = primary ? Background : Ink, Font = new Font("Segoe UI", 10, primary ? FontStyle.Bold : FontStyle.Regular), Cursor = Cursors.Hand, Margin = new Padding(0, 0, 10, 8), UseVisualStyleBackColor = false };
    private static Panel Card(string caption, Label content)
    {
        var card = new Panel { Dock = DockStyle.Fill, BackColor = Surface, Margin = new Padding(0, 0, 0, 8) };
        var title = TextLabel(caption, 8, Muted); title.Location = new Point(18, 11); content.Location = new Point(16, 29); card.Controls.Add(title); card.Controls.Add(content); return card;
    }
    private async Task Work(Func<Task> action)
    {
        if (_busy) return; _busy = true; _cancellation = new CancellationTokenSource();
        try { RefreshActions(); await action(); }
        catch (OperationCanceledException) { _status.Text = "Завантаження скасовано. Файли гри збережені."; }
        catch (Exception error) { Program.Log(error.ToString()); _status.Text = error.Message.Split('\n')[0]; MessageBox.Show(error.Message, "Zone Coop", MessageBoxButtons.OK, MessageBoxIcon.Information); }
        finally { _busy = false; _applying = false; _cancel.Visible = false; _cancellation.Dispose(); _cancellation = null; RefreshActions(); }
    }
    private string Cache => Path.Combine(Program.DataRoot, "cache");
    private CancellationToken Token => _cancellation?.Token ?? CancellationToken.None;
    private async Task InitializeAsync()
    {
        if (string.IsNullOrWhiteSpace(_preferences.GameDir)) _preferences.GameDir = GameFiles.FindRememberedGame();
        if (!string.IsNullOrWhiteSpace(_preferences.GameDir)) { try { _game = GameFiles.ReadProfile(_preferences.GameDir); } catch (Exception error) { Program.Log(error.Message); } }
        var bundle = Path.Combine(AppContext.BaseDirectory, "bundled");
        if (Directory.Exists(bundle)) _channel = _updates.LoadLocal(bundle);
        if (_preferences.CachedChannelFolder is string cached && Directory.Exists(cached))
        {
            try
            {
                var saved = LoadSaved(cached);
                if (_channel is null || TrustedUpdates.VersionOf(saved.Data.GameVersion) >= TrustedUpdates.VersionOf(_channel.Data.GameVersion)) _channel = saved;
            }
            catch (Exception error) { Program.Log(error.Message); }
        }
        if (_channel is not null) await PreparePackageAsync();
        RefreshDetails(); _status.Text = _game is null ? "Оберіть папку готової гри в налаштуваннях." : "Готово. Перевірте оновлення або натисніть «Грати».";
        if (!string.IsNullOrWhiteSpace(_config.FeedUrl))
        {
            try { await CheckOnlineAsync(); }
            catch (Exception error) when (error is HttpRequestException or OperationCanceledException or IOException or System.Security.Cryptography.CryptographicException)
            {
                Program.Log("Automatic update check: " + error.Message);
                if (_channel is null) throw;
                _status.Text = "Онлайн-канал недоступний. Збережений перевірений пакет готовий до гри.";
            }
        }
    }
    private async Task CheckOnlineAsync()
    {
        if (string.IsNullOrWhiteSpace(_config.FeedUrl)) throw new InvalidOperationException("Онлайн-канал ще не налаштований. Вбудований пакет доступний для гри.");
        _status.Text = "Перевіряємо новий випуск Zone Coop…";
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Token); timeout.CancelAfter(TimeSpan.FromSeconds(8));
        var channel = await _updates.LoadOnlineAsync(_config.FeedUrl, timeout.Token);
        if (_channel is not null && TrustedUpdates.VersionOf(channel.Data.GameVersion) < TrustedUpdates.VersionOf(_channel.Data.GameVersion)) throw new InvalidDataException("Канал пропонує старішу версію. Наявний пакет збережений.");
        await PreparePackageAsync(channel); SaveChannel(channel); RefreshDetails(); _status.Text = "Перевірено. Доступний пакет " + channel.Data.GameVersion;
    }
    private void SaveChannel(VerifiedChannel channel)
    {
        var folder = Path.Combine(Cache, "channels", channel.Data.Package.Sha256.ToLowerInvariant()); Directory.CreateDirectory(folder);
        File.WriteAllBytes(Path.Combine(folder, "channel.json"), channel.Payload); File.WriteAllText(Path.Combine(folder, "channel.sig"), channel.Signature);
        Json.Save(Path.Combine(folder, "origin.json"), new Dictionary<string, string?> { ["url"] = channel.Origin?.ToString() });
        _preferences.CachedChannelFolder = folder; SavePreferences();
    }
    private VerifiedChannel LoadSaved(string folder)
    {
        var origin = Json.Read<Dictionary<string, string?>>(File.ReadAllText(Path.Combine(folder, "origin.json")));
        return _updates.Verify(File.ReadAllBytes(Path.Combine(folder, "channel.json")), File.ReadAllText(Path.Combine(folder, "channel.sig")), origin.TryGetValue("url", out var url) && url is not null ? TrustedUpdates.Https(url) : null);
    }
    private async Task PreparePackageAsync(VerifiedChannel? candidate = null)
    {
        candidate ??= _channel;
        if (candidate is null) throw new InvalidOperationException("Немає опису пакета. Перевірте оновлення.");
        _status.Text = "Перевіряємо пакет " + candidate.Data.GameVersion + "…"; _cancel.Visible = true;
        var path = await _updates.FetchAsync(candidate, candidate.Data.Package, Path.Combine(Cache, "downloads"), new Progress<int>(value => _progress.Value = value), Token);
        var folder = await Task.Run(() => TrustedUpdates.Extract(path, Path.Combine(Cache, "packages")), Token);
        var manifest = await Task.Run(() => TrustedUpdates.InspectPackage(folder, candidate.Data.GameVersion), Token);
        // Commit the selected release only after every download/file check. A
        // failed update must never pair a new server/version with an old exe.
        _channel = candidate; _packageFolder = folder; _manifest = manifest; _cancel.Visible = false;
    }
    private void RefreshDetails()
    {
        _version.Text = _channel is null ? "Пакет не вибрано" : _channel.Data.GameVersion;
        _profile.Text = _game?.Nick ?? "Профіль ще не вибрано"; _location.Text = _game?.GameDir ?? "Налаштування → Папка гри";
        _server.Text = _channel?.Data.Server ?? "159.224.186.228:27961";
        _notes.Text = _channel is null ? "Підключіть канал оновлень або використайте повний стартовий ZIP Zone Coop." : string.Join(Environment.NewLine + Environment.NewLine, _channel.Data.Notes.Take(4));
        RefreshActions();
    }
    private void RefreshActions()
    {
        bool matches = false;
        try { matches = _game is not null && _manifest is not null && GameFiles.Inspect(_game.GameDir, _manifest).Matches; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { _status.Text = "Не вдалося прочитати файли гри. Перевірте вибрану папку."; }
        _play.Text = _game is null ? "Обрати папку гри" : matches ? "Грати  →" : "Встановити / оновити";
        foreach (var button in new[] { _play, _check, _repair, _appUpdate, _operator }) button.Enabled = !_busy;
        _repair.Enabled = !_busy && _game is not null && _manifest is not null;
        _operator.Visible = !string.IsNullOrWhiteSpace(_preferences.OperatorScript);
        _appUpdate.Visible = _channel?.Data.Launcher?.Version is string version && TrustedUpdates.VersionOf(version) > TrustedUpdates.VersionOf(Program.AppVersion);
    }
    private async Task PlayOrInstallAsync()
    {
        if (_game is null) { Settings(); return; }
        if (_channel is null || _manifest is null || _packageFolder is null) throw new InvalidOperationException("Спочатку перевірте оновлення.");
        if (TrustedUpdates.VersionOf(_channel.Data.MinimumLauncherVersion) > TrustedUpdates.VersionOf(Program.AppVersion)) throw new InvalidOperationException("Для цього пакета спочатку оновіть сам лаунчер.");
        if (!GameFiles.Inspect(_game.GameDir, _manifest).Matches)
        {
            _applying = true; _status.Text = "Зберігаємо попередні файли та встановлюємо пакет…";
            var message = await PackageInstall.InstallAsync(_packageFolder, _game, _manifest); Program.Log(message); _applying = false; _status.Text = "Пакет встановлено. Можна натиснути «Грати»."; return;
        }
        if (Process.GetProcessesByName("AnomalyCoopDX11AVX").Length > 0) throw new InvalidOperationException("GAMMA вже запущена.");
        // Read the profile again: never launch a different character using a
        // nickname cached before another launcher rebuilt fsgame_a.ltx.
        _game = GameFiles.ReadProfile(_game.GameDir);
        using var gameProcess = Process.Start(GameFiles.PlayInfo(_game, _channel.Data.Server)) ?? throw new IOException("Не вдалося запустити GAMMA.");
        SavePreferences(); _status.Text = "GAMMA запущена. Гарної гри!";
    }
    private async Task RepairAsync()
    {
        if (_game is null || _channel is null) throw new InvalidOperationException("Спочатку оберіть готову гру.");
        await PreparePackageAsync();
        if (GameFiles.Inspect(_game.GameDir, _manifest!).Matches) { _status.Text = "Перевірено: усі файли справні."; return; }
        if (MessageBox.Show("Відновити лише файли пакета Zone Coop? Поточні змінені файли будуть збережені у резервній копії.", "Відновлення файлів", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        _applying = true; _status.Text = "Відновлюємо файли…";
        _status.Text = await Task.Run(() => PackageInstall.Repair(_packageFolder!, _game, _manifest!, Path.Combine(Program.DataRoot, "backups"))); _applying = false;
    }
    private async Task UpdateLauncherAsync()
    {
        var artifact = _channel?.Data.Launcher ?? throw new InvalidOperationException("Нової версії лаунчера немає.");
        _cancel.Visible = true; _status.Text = "Завантажуємо оновлення лаунчера…";
        var source = await _updates.FetchAsync(_channel!, artifact, Path.Combine(Cache, "downloads"), new Progress<int>(value => _progress.Value = value), Token);
        _cancel.Visible = false; _applying = true; await SelfUpdate.StartAsync(_channel!, source); _applying = false; Close();
    }
    private async Task PlayOperatorAsync()
    {
        if (_game is null || _manifest is null || !GameFiles.Inspect(_game.GameDir, _manifest).Matches) throw new InvalidOperationException("Спочатку встановіть поточний пакет і оберіть свою гру.");
        var script = _preferences.OperatorScript;
        if (script is null || !File.Exists(script) || !script.EndsWith(".ps1", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Оберіть свій локальний admin-game.ps1 у налаштуваннях.");
        var info = new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "System32", "WindowsPowerShell", "v1.0", "powershell.exe")) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetDirectoryName(script)! };
        foreach (var arg in new[] { "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", script }) info.ArgumentList.Add(arg);
        Process.Start(info)?.Dispose(); _status.Text = "Запущено ваш локальний операторський ярлик."; await Task.CompletedTask;
    }
    private void Settings()
    {
        if (_busy && _game is not null) return;
        using var dialog = new Form { Text = "Налаштування Zone Coop", StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(670, 290), BackColor = Background, ForeColor = Ink, Font = Font, FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false };
        var gameLabel = TextLabel("Папка підготовленої GAMMA / RayLink", 11, Ink); gameLabel.Location = new Point(20, 20); dialog.Controls.Add(gameLabel);
        var game = new TextBox { Text = _preferences.GameDir ?? "", Location = new Point(20, 52), Width = 510 }; dialog.Controls.Add(game);
        var browse = Button("Обрати…"); browse.SetBounds(545, 50, 105, 30); dialog.Controls.Add(browse);
        var operatorLabel = TextLabel("Локальний admin-game.ps1 — необов'язково, лише для власника", 10, Muted); operatorLabel.Location = new Point(20, 112); dialog.Controls.Add(operatorLabel);
        var op = new TextBox { Text = _preferences.OperatorScript ?? "", Location = new Point(20, 144), Width = 510 }; dialog.Controls.Add(op);
        var pickOp = Button("Обрати…"); pickOp.SetBounds(545, 142, 105, 30); dialog.Controls.Add(pickOp);
        var save = Button("Зберегти", true); save.SetBounds(450, 226, 200, 38); dialog.Controls.Add(save);
        browse.Click += (_, _) => { using var picker = new FolderBrowserDialog { Description = "Оберіть готову папку гри з bin, gamedata, fsgame_a.ltx", UseDescriptionForTitle = true }; if (picker.ShowDialog(dialog) == DialogResult.OK) game.Text = picker.SelectedPath; };
        pickOp.Click += (_, _) => { using var picker = new OpenFileDialog { Filter = "Локальний сценарій PowerShell|*.ps1", Title = "Оберіть ваш admin-game.ps1" }; if (picker.ShowDialog(dialog) == DialogResult.OK) op.Text = picker.FileName; };
        save.Click += (_, _) =>
        {
            try
            {
                var found = GameFiles.ReadProfile(game.Text.Trim());
                if (!string.IsNullOrWhiteSpace(op.Text) && (!File.Exists(op.Text) || !op.Text.EndsWith(".ps1", StringComparison.OrdinalIgnoreCase))) throw new IOException("Операторський сценарій не знайдено.");
                _game = found; _preferences.GameDir = found.GameDir; _preferences.OperatorScript = string.IsNullOrWhiteSpace(op.Text) ? null : Path.GetFullPath(op.Text); SavePreferences(); dialog.DialogResult = DialogResult.OK;
            }
            catch (Exception error) { MessageBox.Show(error.Message, "Zone Coop"); }
        };
        dialog.ShowDialog(this); RefreshDetails();
    }
    private void SavePreferences() { if (!_preview) Json.Save(_preferencesPath, _preferences); }
    public void PreparePreview()
    {
        _version.Text = "0.5.10"; _profile.Text = "Ваш наявний персонаж"; _location.Text = @"D:\Games\GAMMA\game";
        _notes.Text = "Окремий прогрес і камери для кожної фракції.\n\nКарти аномалій, завдання укриття та оновлений рушій.\n\nОновлення перевіряються перед встановленням.";
        _status.Text = "Усі файли перевірено. Можна грати."; _play.Text = "Грати  →"; _progress.Value = 100; _operator.Visible = false;
    }
    protected override void Dispose(bool disposing) { if (disposing) { _http.Dispose(); _cancellation?.Dispose(); } base.Dispose(disposing); }
}
