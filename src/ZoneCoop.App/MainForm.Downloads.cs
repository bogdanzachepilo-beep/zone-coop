namespace ZoneCoop;
internal sealed partial class MainForm
{
    private void BuildDownloads(Panel scene)
    {
        _downloads = ClearPanel(); _downloads.Visible = false; scene.Controls.Add(_downloads);
        var content = Grid(); content.BackColor = Color.Transparent; content.Padding = new Padding(34, 28, 34, 24); content.RowCount = 7;
        foreach (var height in new[] { 90, 125, 125, 58, 48, 48, 0 }) content.RowStyles.Add(height == 0 ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.Absolute, height)); _downloads.Controls.Add(content);
        var header = ClearPanel(); var caption = TextLabel("ЦЕНТР ОНОВЛЕНЬ", 8, Accent); caption.Location = Point.Empty; header.Controls.Add(caption); var title = TextLabel("Завантаження", 28, Ink); title.Font = new Font("Segoe UI", 28, FontStyle.Bold); title.Location = new Point(-3, 25); header.Controls.Add(title); content.Controls.Add(header, 0, 0);
        content.Controls.Add(DownloadCard("Моди та рушій", "Один сумісний пакет для нашого сервера", _gameDownloadState, _downloadGame), 0, 1);
        content.Controls.Add(DownloadCard("Лаунчер Zone Coop", "Автоматична перевірка та оновлення при запуску", _appDownloadState, _downloadApp), 0, 2);
        var status = ClearPanel(); _downloadStatus.AutoSize = false; _downloadStatus.Dock = DockStyle.Fill; status.Controls.Add(_downloadStatus); _downloadProgress.Dock = DockStyle.Bottom; _downloadProgress.Height = 4; status.Controls.Add(_downloadProgress); status.Padding = new Padding(0, 18, 0, 8); content.Controls.Add(status, 0, 3);
        var commands = new SurfaceFlow { Dock = DockStyle.Fill, BackColor = Color.Transparent, WrapContents = false, Margin = Padding.Empty, Padding = new Padding(0, 10, 0, 0) }; _downloadCheck.Width = 205; _downloadCancel.Width = 105; var import = Button("Відкрити пакет з диска"); import.Width = 210; commands.Controls.Add(_downloadCheck); commands.Controls.Add(import); commands.Controls.Add(_downloadCancel); content.Controls.Add(commands, 0, 4); import.Click += async (_, _) => await Work(ImportPackageAsync);
        var hint = TextLabel("Повне встановлення завантажує GAMMA та всі потрібні моди з першоджерел.\nПісля встановлення можна видалити завантажені архіви; гра й профілі залишаться.", 9, Muted); hint.Dock = DockStyle.Fill; hint.Margin = new Padding(0, 14, 0, 0); content.Controls.Add(hint, 0, 6);
        var installation = Grid(2); installation.BackColor = Color.Transparent; installation.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 60)); installation.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40));
        _installGamma.Dock = DockStyle.Fill; _installGamma.Text = "Встановити GAMMA з модами"; installation.Controls.Add(_installGamma, 0, 0);
        _cleanGammaArchives.Dock = DockStyle.Fill; _cleanGammaArchives.Margin = new Padding(8, 0, 0, 0); installation.Controls.Add(_cleanGammaArchives, 1, 0); content.Controls.Add(installation, 0, 5);
        _installGamma.Click += async (_, _) => await Work(InstallGammaAsync); _cleanGammaArchives.Click += async (_, _) => await Work(CleanGammaArchivesAsync);
        _downloadCheck.Click += async (_, _) => await Work(CheckOnlineAsync); _downloadApp.Click += async (_, _) => await Work(UpdateLauncherAsync); _downloadCancel.Click += (_, _) => _cancellation?.Cancel();
        _downloadGame.Click += async (_, _) => await Work(async () => { if (GammaUpdateRequired) { await InstallGammaAsync(); return; } if (_game is null) { Settings(); return; } if (PackageUpdateAvailable) await PreparePackageAsync(AvailableChannel); else if (_manifest is null || _packageFolder is null) { await CheckOnlineAsync(); await PreparePackageAsync(AvailableChannel); } if (HasServerContent) { await PrepareOnlineGameAsync(); return; } if (_manifest is not null && GameFiles.Inspect(_game.GameDir, _manifest).Matches) { _status.Text = "Перевірено файли патча Zone Coop. Повний набір модів ще не перевірено."; return; } await PlayOrInstallAsync(); });
    }
    private GlassPanel DownloadCard(string title, string detail, Label state, Button action)
    {
        var card = new GlassPanel { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 12), Padding = new Padding(20, 16, 20, 16) };
        var rows = Grid(2); rows.BackColor = Color.Transparent; rows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); rows.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 195)); rows.RowCount = 3; rows.RowStyles.Add(new RowStyle(SizeType.Absolute, 29)); rows.RowStyles.Add(new RowStyle(SizeType.Absolute, 23)); rows.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); card.Controls.Add(rows);
        var name = TextLabel(title, 14, Ink); name.Font = new Font("Segoe UI", 14, FontStyle.Bold); rows.Controls.Add(name, 0, 0); var description = TextLabel(detail, 8.5f, Muted); description.AutoSize = false; description.AutoEllipsis = true; description.Dock = DockStyle.Fill; rows.Controls.Add(description, 0, 1); state.AutoSize = false; state.Dock = DockStyle.Fill; state.AutoEllipsis = true; state.Font = new Font("Segoe UI", 9); rows.Controls.Add(state, 0, 2); action.Dock = DockStyle.Fill; action.Margin = new Padding(16, 4, 0, 4); rows.Controls.Add(action, 1, 0); rows.SetRowSpan(action, 2); return card;
    }
    private void RefreshDownloads()
    {
        if (_downloadGame is null) return;
        _gameDownloadState.Text = AvailableChannel is null ? "Відкрийте стартовий ZIP з диска або перевірте оновлення" : "Пакет " + AvailableChannel.Data.GameVersion + " · " + Bytes(AvailableChannel.Data.Package.Bytes) + "\n" + (PackageUpdateAvailable ? "Доступний для завантаження. Попередній пакет збережений." : _game is null ? "Оберіть свою підготовлену папку гри." : _gameFilesMatch ? "Встановлено. Файли відповідають версії сервера." : "Готовий до встановлення. Моди та рушій оновлюються разом.");
        _appDownloadState.Text = "Версія " + Program.AppVersion + (LauncherUpdateAvailable ? " → доступна " + AvailableChannel?.Data.Launcher?.Version : _checkedOnline ? " · актуальна" : " · локальна");
        _downloadGame.Text = _game is null ? "Обрати папку гри" : PackageUpdateAvailable ? "Завантажити пакет" : _gameFilesMatch ? "Перевірити файли" : "Оновити пакет"; _downloadGame.Enabled = !_busy; _installGamma.Enabled = !_busy && AvailableChannel?.Data.Installation is not null; _downloadCheck.Enabled = !_busy; _downloadApp.Enabled = !_busy && LauncherUpdateAvailable; _downloadApp.Text = LauncherUpdateAvailable ? "Оновити лаунчер" : "Перевірена локально"; _downloadCancel.Enabled = _busy && !_applying;
        if (HasServerContent && _game is not null) { _downloadGame.Text = "Перевірити моди"; _gameDownloadState.Text = "Патч " + AvailableChannel!.Data.GameVersion + " · повний список серверних модів\n" + (ManagedReady ? "Перевірено. Окрема онлайн-гра відповідає серверу." : "Підготуйте онлайн-гру. Перевірка патча не означає сумісність усіх модів."); }
        var gammaVersion = GammaInfo.ReadVersion(_game?.GameDir ?? _preferences.GameDir);
        if (gammaVersion is not null) _gameDownloadState.Text = "GAMMA " + gammaVersion + " · " + _gameDownloadState.Text;
        _cleanGammaArchives.Enabled = !_busy && FirstInstallation.CanCleanArchives(_preferences.GameDir);
        _installGamma.Text = ExistingGamma is null ? "Встановити GAMMA з модами" : "Оновити / відновити GAMMA";
        if (GammaUpdateRequired) { _downloadGame.Text = "Оновити GAMMA"; _installGamma.Text = "Оновити / відновити GAMMA"; _gameDownloadState.Text = "GAMMA " + (gammaVersion ?? "версію не визначено") + " → " + AvailableChannel!.Data.GammaVersion + "\nПотрібне оновлення бази та модів для цього сервера."; }
        if (_gammaRepairRequired) { _downloadGame.Text = "Відновити GAMMA"; _gameDownloadState.Text = "Вибрана GAMMA неповна або має інші файли.\nНатисніть «Оновити / відновити GAMMA» нижче."; }
    }
    private IReadOnlyList<CacheCandidate> CachePlan()
    {
        var hashes = new[] { _channel, AvailableChannel }.OfType<VerifiedChannel>().SelectMany(channel => new[] { channel.Data.Package.Sha256, channel.Data.Launcher?.Sha256, channel.Data.Installation?.Sha256, channel.Data.Content?.Sha256 }).OfType<string>();
        return UpdateCache.Plan(Program.DataRoot, _packageFolder, hashes, _preferences.CachedChannelFolder);
    }
    private CacheCleanupResult CleanCache()
    {
        var old=UpdateCache.Clean(Program.DataRoot,CachePlan());var archives=FirstInstallation.CleanArchives(_preferences.GameDir);
        return new(old.Bytes+archives.Bytes,old.Removed+archives.Removed,old.Skipped+archives.Skipped);
    }
    private static string Bytes(long bytes) => bytes >= 1024L * 1024 * 1024 ? (bytes / (1024d * 1024 * 1024)).ToString("0.0") + " ГБ" : (bytes / (1024d * 1024)).ToString("0.0") + " МБ";
}
