using System.Diagnostics;
using System.Net.Http.Headers;
using System.Text.Json;

namespace ZoneCoop;

internal sealed partial class MainForm : Form
{
    private static readonly Color Background = Color.FromArgb(15, 20, 19), Surface = Color.FromArgb(22, 29, 26), Muted = Color.FromArgb(157, 173, 164), Accent = Color.FromArgb(220, 185, 116), Ink = Color.FromArgb(239, 242, 231);
    private readonly Label _status = TextLabel("Готуємо Zone Coop…", 11, Muted), _version = TextLabel("Пакет —", 25, Ink), _profile = TextLabel("Оберіть папку готової GAMMA", 11, Ink), _location = TextLabel("", 9, Muted), _server = TextLabel("159.224.186.228:27961", 13, Ink);
    private readonly Label _notes = TextLabel("", 11, Muted);
    private readonly Button _play = Button("Обрати папку гри", true), _check = Button("Перевірити оновлення"), _repair = Button("Відновити файли"), _appUpdate = Button("Оновити лаунчер"), _operator = Button("Адмінський запуск"), _cancel = Button("Скасувати");
    private readonly LauncherProgress _progress = new() { Dock = DockStyle.Fill, Margin = Padding.Empty };
    private readonly HttpClient _http;
    private readonly TrustedUpdates _updates;
    private readonly LauncherConfig _config;
    private Preferences _preferences;
    private readonly bool _preview;
    private readonly string _preferencesPath = Path.Combine(Program.DataRoot, "settings.json");
    private VerifiedChannel? _channel;
    private VerifiedChannel? _availableChannel;
    private VerifiedChannel? AvailableChannel => _availableChannel ?? _channel;
    private bool PackageUpdateAvailable => _availableChannel is not null && (_channel is null || !_availableChannel.Data.Package.Sha256.Equals(_channel.Data.Package.Sha256, StringComparison.OrdinalIgnoreCase));
    private readonly CancellationTokenSource _lifetime = new();
    private int _channelRevision;
    private PackManifest? _manifest;
    private string? _packageFolder;
    private GameProfile? _game;
    private CancellationTokenSource? _cancellation;
    private bool _busy, _applying, _checkedOnline, _restarting, _onlineFailed, _gameFilesMatch;

    public MainForm(bool preview, HttpClient? http = null)
    {
        _preview = preview;
        _http = http ?? new HttpClient { Timeout = Timeout.InfiniteTimeSpan }; _http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("ZoneCoop", Program.AppVersion));
        _updates = new TrustedUpdates(Program.PublicKey(), _http);
        var config = Path.Combine(AppContext.BaseDirectory, "launcher-config.json");
        _config = File.Exists(config) ? Json.Read<LauncherConfig>(File.ReadAllText(config)) : new LauncherConfig();
        try { _preferences = !preview && File.Exists(_preferencesPath) ? Json.Read<Preferences>(File.ReadAllText(_preferencesPath)) : new Preferences(); }
        catch (Exception error) when (error is IOException or JsonException) { _preferences = new Preferences(); }
        BuildLayout();
    }
    private async Task Work(Func<Task> action)
    {
        if (_busy) return; _busy = true; _cancellation = new CancellationTokenSource();
        try { RefreshActions(); await action(); }
        catch (OperationCanceledException) { _status.Text = "Завантаження скасовано. Файли гри збережені."; }
        catch (Exception error) { Program.Log(error.ToString()); _status.Text = error.Message.Split('\n')[0]; MessageBox.Show(error.Message, "Zone Coop", MessageBoxButtons.OK, MessageBoxIcon.Information); }
        finally { _busy = false; _applying = false; _cancellation.Dispose(); _cancellation = null; if (!IsDisposed) { _cancel.Visible = false; RefreshActions(); } }
    }
    private string? _cacheOverride;
    private string Cache => _cacheOverride ?? Path.Combine(Program.DataRoot, "cache");
    private CancellationToken Token => _cancellation?.Token ?? CancellationToken.None;
    private async Task InitializeAsync(string? bundleOverride = null)
    {
        if (!_preview && string.IsNullOrWhiteSpace(_preferences.GameDir)) _preferences.GameDir = GameFiles.FindRememberedGame();
        if (!string.IsNullOrWhiteSpace(_preferences.GameDir)) { try { _game = ResolveProfile(_preferences.GameDir); } catch (Exception error) { Program.Log(error.Message); } }
        var candidates = new List<VerifiedChannel>();
        var bundle = bundleOverride ?? Path.Combine(AppContext.BaseDirectory, "bundled");
        if (Directory.Exists(bundle)) { try { candidates.Add(_updates.LoadLocal(bundle)); } catch (Exception error) { Program.Log("Bundled channel: " + error.Message); } }
        if (_preferences.CachedChannelFolder is string cached && Directory.Exists(cached))
        {
            try { candidates.Add(LocalChannels.Load(_updates, cached)); }
            catch (Exception error) { Program.Log(error.Message); }
        }
        _availableChannel = LocalChannels.PreferredMetadata(candidates);
        // Startup must never depend on GitHub. Metadata without a downloaded
        // archive cannot displace a usable bundled release, including a tie.
        foreach (var candidate in LocalChannels.StartupOrder(candidates))
        {
            try { await PreparePackageAsync(candidate, localOnly: true); break; }
            catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException) { Program.Log("Local package: " + error.Message); }
        }
        RefreshDetails(); _status.Text = _game is null ? _preferences.GameDir is null ? "Оберіть папку готової гри в налаштуваннях." : "Створіть або оберіть профіль у вкладці «Профілі»." : "Готово. Перевірте оновлення або натисніть «Грати».";
        if (_channel is null) _status.Text = "Немає завантаженого пакета. Відкрийте стартовий ZIP з диска у вкладці «Завантаження».";
        else if (HasServerContent && _game is not null) _status.Text = "Натисніть «Підготувати онлайн-гру», щоб перевірити весь набір серверних модів.";
    }
    private async Task CheckOnlineAsync()
    {
        if (string.IsNullOrWhiteSpace(_config.FeedUrl)) throw new InvalidOperationException("Онлайн-канал ще не налаштований. Вбудований пакет доступний для гри.");
        _status.Text = "Перевіряємо новий випуск Zone Coop…";
        await CheckChannelAsync(Token);
        _status.Text = PackageUpdateAvailable ? "Доступний пакет " + AvailableChannel!.Data.GameVersion + ". Завантажте його у вкладці «Завантаження»." : HasServerContent && !ManagedReady ? "Версія патча актуальна. Натисніть «Підготувати онлайн-гру» для перевірки всіх модів." : "Опис оновлень перевірено.";
    }
    private async Task CheckChannelAsync(CancellationToken token)
    {
        var revision = _channelRevision;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token); timeout.CancelAfter(TimeSpan.FromSeconds(8));
        var channel = await _updates.LoadOnlineAsync(_config.FeedUrl ?? throw new InvalidOperationException("Канал оновлень не налаштований."), timeout.Token);
        if (IsDisposed || _lifetime.IsCancellationRequested || revision != _channelRevision) return;
        if (_channel is not null && TrustedUpdates.VersionOf(channel.Data.GameVersion) < TrustedUpdates.VersionOf(_channel.Data.GameVersion)) throw new InvalidDataException("Канал пропонує старішу версію. Наявний пакет збережений.");
        _availableChannel = channel; SaveChannel(channel); _checkedOnline = true; _onlineFailed = false; RefreshDetails();
    }
    private void SaveChannel(VerifiedChannel channel)
    {
        _preferences.CachedChannelFolder = LocalChannels.Save(channel, Path.Combine(Cache, "channels")); SavePreferences();
    }
    private async Task PreparePackageAsync(VerifiedChannel? candidate = null, bool localOnly = false)
    {
        candidate ??= _channel;
        if (candidate is null) throw new InvalidOperationException("Немає опису пакета. Перевірте оновлення.");
        _status.Text = "Перевіряємо пакет " + candidate.Data.GameVersion + "…"; _cancel.Visible = true;
        var progress = new Progress<int>(value => { if (!IsDisposed) _progress.Value = value; });
        var path = await Task.Run(() => _updates.FetchAsync(candidate, candidate.Data.Package, Path.Combine(Cache, "downloads"), progress, Token, localOnly), Token);
        var folder = await Task.Run(() => TrustedUpdates.Extract(path, Path.Combine(Cache, "packages")), Token);
        var manifest = await Task.Run(() => TrustedUpdates.InspectPackage(folder, candidate.Data.GameVersion), Token);
        // Commit the selected release only after every download/file check. A
        // failed update must never pair a new server/version with an old exe.
        _channel = candidate; _packageFolder = folder; _manifest = manifest; _cancel.Visible = false;
    }
    private void RefreshDetails()
    {
        _version.Text = _channel is null ? "Пакет не вибрано" : _channel.Data.GameVersion;
        _profile.Text = _game?.Nick ?? "Обрати профіль"; _location.Text = _game?.GameDir ?? _preferences.GameDir ?? "Налаштування → Папка гри";
        _server.Text = _channel?.Data.Server ?? "159.224.186.228:27961";
        _notes.Text = _channel is null ? "Підключіть канал оновлень або використайте повний стартовий ZIP Zone Coop." : string.Join(Environment.NewLine, _channel.Data.Notes.Take(3).Select(note => "• " + note));
        RefreshActions();
        if (!_preview) _ = RefreshServerAsync();
    }
    private void RefreshActions()
    {
        bool matches = false;
        try { matches = HasServerContent ? ManagedReady : _game is not null && _manifest is not null && GameFiles.Inspect(_game.GameDir, _manifest).Matches; }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException) { _status.Text = "Не вдалося прочитати файли гри. Перевірте вибрану папку."; }
        _gameFilesMatch = matches;
        _play.Text = _game is null ? _preferences.GameDir is null ? AvailableChannel?.Data.Installation is not null ? "Встановити GAMMA" : "Обрати папку гри" : "Обрати профіль" : PackageUpdateAvailable ? "Завантажити оновлення" : matches ? "Грати  →" : "Встановити / оновити";
        if (HasServerContent && _game is not null) { _gameFilesMatch = ManagedReady; _play.Text = PackageUpdateAvailable ? "Завантажити оновлення" : ManagedReady ? "Грати  →" : "Підготувати онлайн-гру"; }
        if (GammaUpdateRequired) { _play.Text = "Оновити GAMMA з модами"; _gameFilesMatch = false; }
        foreach (var button in new[] { _play, _check, _repair, _appUpdate, _operator }) button.Enabled = !_busy;
        _repair.Enabled = !_busy && _game is not null && _manifest is not null;
        _operator.Visible = !string.IsNullOrWhiteSpace(_preferences.OperatorScript);
        _appUpdate.Visible = LauncherUpdateAvailable;
        RefreshServerActions();
        RefreshVersionState();
    }
    private async Task PlayOrInstallAsync()
    {
        if (GammaUpdateRequired) { await InstallGammaAsync(); return; }
        if (_game is null) { if (_preferences.GameDir is null && AvailableChannel?.Data.Installation is not null) await InstallGammaAsync(); else Profiles(); return; }
        if (PackageUpdateAvailable) await PreparePackageAsync(AvailableChannel);
        if (_channel is null || _manifest is null || _packageFolder is null) throw new InvalidOperationException("Спочатку перевірте оновлення.");
        if (TrustedUpdates.VersionOf((AvailableChannel ?? _channel).Data.MinimumLauncherVersion) > TrustedUpdates.VersionOf(Program.AppVersion)) throw new InvalidOperationException("Для цього пакета спочатку оновіть сам лаунчер.");
        if (HasServerContent)
        {
            if (await PrepareOnlineGameAsync()) return;
        }
        else if (!GameFiles.Inspect(_game.GameDir, _manifest).Matches)
        {
            _applying = true; RefreshDownloads(); _status.Text = "Зберігаємо попередні файли та встановлюємо пакет…";
            var message = await PackageInstall.InstallAsync(_packageFolder, _game, _manifest); Program.Log(message); _applying = false; _status.Text = "Пакет встановлено. Можна натиснути «Грати»."; return;
        }
        if (!await RequireServerAsync()) return;
        if (Process.GetProcessesByName("AnomalyCoopDX11AVX").Length > 0) throw new InvalidOperationException("GAMMA вже запущена.");
        // Read the profile again: never launch a different character using a
        // nickname cached before another launcher rebuilt fsgame_a.ltx.
        _game = ResolveProfile(_game.GameDir);
        var launch = ProfilesStore.PrepareLaunch(OnlineProfile(_game));
        using var gameProcess = Process.Start(GameFiles.PlayInfo(launch, _channel.Data.Server)) ?? throw new IOException("Не вдалося запустити GAMMA.");
        SavePreferences(); _status.Text = "GAMMA запущена. Гарної гри!";
    }
    private async Task RepairAsync()
    {
        if (_game is null || _channel is null) throw new InvalidOperationException("Спочатку оберіть готову гру.");
        await PreparePackageAsync();
        if (HasServerContent) { await PrepareOnlineGameAsync(); return; }
        if (GameFiles.Inspect(_game.GameDir, _manifest!).Matches) { _status.Text = "Перевірено: усі файли справні."; return; }
        if (MessageBox.Show("Відновити лише файли пакета Zone Coop? Поточні змінені файли будуть збережені у резервній копії.", "Відновлення файлів", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        _applying = true; RefreshDownloads(); _status.Text = "Відновлюємо файли…";
        _status.Text = await Task.Run(() => PackageInstall.Repair(_packageFolder!, _game, _manifest!, Path.Combine(Program.DataRoot, "backups"))); _applying = false;
    }
    private async Task UpdateLauncherAsync()
    {
        var channel = AvailableChannel ?? throw new InvalidOperationException("Нової версії лаунчера немає.");
        var artifact = channel.Data.Launcher ?? throw new InvalidOperationException("Нової версії лаунчера немає.");
        _cancel.Visible = true; _status.Text = "Завантажуємо оновлення лаунчера…";
        var source = await _updates.FetchAsync(channel, artifact, Path.Combine(Cache, "downloads"), new Progress<int>(value => _progress.Value = value), Token);
        await ApplyLauncherAsync(channel, source);
    }
    private async Task ApplyLauncherAsync(VerifiedChannel channel, string source)
    {
        _cancel.Visible = false; _applying = true; RefreshDownloads(); await SelfUpdate.StartAsync(channel, source); _restarting = true; _applying = false; Close();
    }
    private async Task PlayOperatorAsync()
    {
        if (!await RequireServerAsync()) return;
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
        using var dialog = new Form { Text = "Налаштування Zone Coop", Icon = Icon, StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(700, 414), BackColor = Background, ForeColor = Ink, Font = Font, FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false };
        var gameLabel = TextLabel("Папка підготовленої GAMMA", 11, Ink); gameLabel.Location = new Point(20, 20); dialog.Controls.Add(gameLabel);
        var game = new TextBox { Text = _preferences.GameDir ?? "", Location = new Point(20, 52), Width = 510 }; dialog.Controls.Add(game);
        var browse = Button("Обрати…"); browse.SetBounds(545, 50, 105, 30); dialog.Controls.Add(browse);
        var operatorLabel = TextLabel("Локальний admin-game.ps1 — необов'язково, лише для власника", 10, Muted); operatorLabel.Location = new Point(20, 112); dialog.Controls.Add(operatorLabel);
        var op = new TextBox { Text = _preferences.OperatorScript ?? "", Location = new Point(20, 144), Width = 510 }; dialog.Controls.Add(op);
        var pickOp = Button("Обрати…"); pickOp.SetBounds(545, 142, 105, 30); dialog.Controls.Add(pickOp);
        var automatic = new CheckBox { Text = "Автоматично оновлювати лаунчер при запуску", Checked = _preferences.AutoUpdateLauncher, ForeColor = Ink, AutoSize = true, Location = new Point(20, 193) }; dialog.Controls.Add(automatic);
        var cleanup = Button("Очистити старі оновлення"); cleanup.SetBounds(20, 240, 260, 40); cleanup.Enabled = !_busy; dialog.Controls.Add(cleanup);
        var cleanupNote = TextLabel("Прибирає старі завантаження та розпаковані пакети.\nПоточний пакет і останній відкат лаунчера залишаються.", 9, Muted); cleanupNote.Location = new Point(20, 292); dialog.Controls.Add(cleanupNote);
        var save = Button("Зберегти", true); save.SetBounds(480, 356, 200, 38); dialog.Controls.Add(save);
        cleanup.Click += async (_, _) => { cleanup.Enabled = false; try { var result = await Task.Run(CleanCache); cleanupNote.Text = "Звільнено " + Bytes(result.Bytes) + ". Прибрано об'єктів: " + result.Removed + (result.Skipped > 0 ? ". Зайняті або невідомі файли залишено." : "."); } catch (Exception error) { cleanupNote.Text = error.Message; } finally { if (!cleanup.IsDisposed) cleanup.Enabled = true; } };
        browse.Click += (_, _) => { using var picker = new FolderBrowserDialog { Description = "Оберіть готову папку гри з bin, gamedata, fsgame_a.ltx", UseDescriptionForTitle = true }; if (picker.ShowDialog(dialog) == DialogResult.OK) game.Text = picker.SelectedPath; };
        pickOp.Click += (_, _) => { using var picker = new OpenFileDialog { Filter = "Локальний сценарій PowerShell|*.ps1", Title = "Оберіть ваш admin-game.ps1" }; if (picker.ShowDialog(dialog) == DialogResult.OK) op.Text = picker.FileName; };
        save.Click += (_, _) =>
        {
            try
            {
                var gameRoot = PlayerProfiles.ValidateGame(game.Text.Trim()); GameProfile? found = null;
                try { found = ResolveProfile(gameRoot); } catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException) { }
                if (!string.IsNullOrWhiteSpace(op.Text) && (!File.Exists(op.Text) || !op.Text.EndsWith(".ps1", StringComparison.OrdinalIgnoreCase))) throw new IOException("Операторський сценарій не знайдено.");
                _game = found; _preferences.GameDir = gameRoot; _preferences.AutoUpdateLauncher = automatic.Checked; _preferences.OperatorScript = string.IsNullOrWhiteSpace(op.Text) ? null : Path.GetFullPath(op.Text); SavePreferences(); dialog.DialogResult = DialogResult.OK;
            }
            catch (Exception error) { MessageBox.Show(error.Message, "Zone Coop"); }
        };
        dialog.ShowDialog(this); RefreshDetails();
    }
    private void SavePreferences() { if (!_preview) Json.Save(_preferencesPath, _preferences); }
    protected override void Dispose(bool disposing) { if (disposing) { _lifetime.Cancel(); _serverLifetime.Cancel(); _serverTimer.Dispose(); _http.Dispose(); _startup?.Dispose(); } base.Dispose(disposing); }
}
