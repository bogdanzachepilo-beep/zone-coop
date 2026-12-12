namespace ZoneCoop;
internal sealed partial class MainForm
{
    private readonly Button _installGamma = Button("Встановити GAMMA");
    private async Task InstallGammaAsync()
    {
        var channel = AvailableChannel;
        if (channel?.Data.Installation is not Artifact artifact) throw new InvalidOperationException("Для цього випуску ще немає повного інсталятора. Перевірте оновлення.");
        using var picker = new FolderBrowserDialog { Description = "Оберіть порожню папку для Anomaly, GAMMA 920 та онлайн-пакета Zone Coop. Потрібно щонайменше 180 ГБ вільного місця.", UseDescriptionForTitle = true, ShowNewFolderButton = true };
        if (picker.ShowDialog(this) != DialogResult.OK) return;
        var root = FirstInstallation.ValidateRoot(picker.SelectedPath);
        _status.Text = "Завантажуємо інсталятор GAMMA…";
        var file = await _updates.FetchAsync(channel, artifact, Path.Combine(Cache, "downloads"), new Progress<int>(p => _progress.Value = p), Token);
        var runtime = await Task.Run(() => FirstInstallation.ExtractRuntime(file, Path.Combine(Cache, "installation")), Token);
        var game = await FirstInstallation.RunAsync(runtime, root, new Progress<string>(text => { _status.Text = text; Program.Log(text); }), Token);
        _preferences.GameDir = game; _preferences.ProfileDirectory = null; _game = null; SavePreferences(); RefreshDetails(); Profiles();
    }
}
