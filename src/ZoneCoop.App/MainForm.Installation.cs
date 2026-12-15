namespace ZoneCoop;
internal sealed partial class MainForm
{
    private readonly Button _installGamma = Button("Встановити GAMMA");
    private readonly Button _cleanGammaArchives = Button("Видалити архіви GAMMA");
    private bool _gammaRepairRequired;
    private string? ExistingGamma => _game?.GameDir ?? _preferences.GameDir;
    private bool GammaUpdateRequired => _gammaRepairRequired || AvailableChannel?.Data.GammaVersion is string target && ExistingGamma is string source && GammaInfo.ReadVersion(source) != target;
    private async Task InstallGammaAsync()
    {
        var channel = AvailableChannel;
        if (channel?.Data.Installation is not Artifact artifact) throw new InvalidOperationException("Для цього випуску ще немає повного інсталятора. Перевірте оновлення.");
        var baseGame = ExistingGamma;
        var selectedProfile = _game?.ProfileDirectory ?? _preferences.ProfileDirectory;
        using var picker = new FolderBrowserDialog { Description = baseGame is null ? "Оберіть порожню папку для Anomaly, GAMMA з усіма потрібними модами та онлайн-пакета Zone Coop. Потрібно щонайменше 180 ГБ вільного місця." : "Оберіть окрему порожню папку для GAMMA " + channel.Data.GammaVersion + ". Наявні моди використовуються повторно, зміни завантажуються з першоджерел. Ваш профіль збережеться.", UseDescriptionForTitle = true, ShowNewFolderButton = true };
        if (picker.ShowDialog(this) != DialogResult.OK) return;
        var root = FirstInstallation.ValidateRoot(picker.SelectedPath);
        _status.Text = "Завантажуємо інсталятор GAMMA…";
        var file = await _updates.FetchAsync(channel, artifact, Path.Combine(Cache, "downloads"), new Progress<int>(p => _progress.Value = p), Token);
        var runtime = await Task.Run(() => FirstInstallation.ExtractRuntime(file, Path.Combine(Cache, "installation")), Token);
        var game = await FirstInstallation.RunAsync(runtime, root, new Progress<string>(text => { _status.Text = text; Program.Log(text); }), Token, baseGame);
        if (channel.Data.GammaVersion is string expectedGamma && GammaInfo.ReadVersion(game) != expectedGamma) throw new InvalidDataException("Встановлена GAMMA не відповідає версії сервера. Поточний профіль збережений.");
        _preferences.GameDir = game; _preferences.ProfileDirectory = selectedProfile; _game = null;
        _gammaRepairRequired = false;
        if (selectedProfile is not null) _game = ResolveProfile(game);
        SavePreferences(); RefreshDetails(); if (_game is null) Profiles();
        _status.Text = "GAMMA " + (GammaInfo.ReadVersion(game) ?? "") + " встановлена з модами. Архіви можна прибрати кнопкою «Видалити архіви GAMMA».";
    }
    private async Task CleanGammaArchivesAsync()
    {
        _status.Text = "Прибираємо завантажені архіви GAMMA…";
        var result = await Task.Run(() => FirstInstallation.CleanArchives(_preferences.GameDir), Token);
        _status.Text = "Звільнено " + Bytes(result.Bytes) + ". Видалено архівів і квитанцій: " + result.Removed + (result.Skipped > 0 ? ". Зайняті файли залишено." : ". Гра та профілі збережені.");
    }
}
