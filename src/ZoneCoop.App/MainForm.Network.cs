namespace ZoneCoop;

internal sealed partial class MainForm
{
    private async Task CheckInBackgroundAsync()
    {
        if (string.IsNullOrWhiteSpace(_config.FeedUrl)) return;
        try
        {
            await CheckChannelAsync(_lifetime.Token);
            if (IsDisposed || _lifetime.IsCancellationRequested) return;
            if (PackageUpdateAvailable && !_busy) _status.Text = "Доступний пакет " + AvailableChannel!.Data.GameVersion + ". Відкрийте «Завантаження».";
            if (!LauncherUpdateAvailable || !_preferences.AutoUpdateLauncher) return;
            var candidate = AvailableChannel!;
            // Network preparation does not lock Play or keep the splash open.
            // A slow connection may finish later via the Downloads button.
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token); deadline.CancelAfter(TimeSpan.FromSeconds(45));
            var file = await Task.Run(() => _updates.FetchAsync(candidate, candidate.Data.Launcher!, Path.Combine(Cache, "downloads"), null, deadline.Token), deadline.Token);
            if (IsDisposed || _lifetime.IsCancellationRequested || _busy || OwnedForms.Length != 0 || ProcessRunning() || AvailableChannel != candidate) return;
            await Work(() => ApplyLauncherAsync(candidate, file));
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException or IOException or TimeoutException or System.Security.Cryptography.CryptographicException)
        {
            Program.Log("Background update: " + error.Message);
            if (IsDisposed || _lifetime.IsCancellationRequested) return;
            _onlineFailed = true; RefreshVersionState();
            if (!_busy) _status.Text = _channel is not null ? "Оновлення недоступні. Збережений перевірений пакет готовий до гри." : "Оновлення недоступні. Відкрийте стартовий ZIP з диска у вкладці «Завантаження».";
        }
    }
    private static bool ProcessRunning()
    {
        var processes = System.Diagnostics.Process.GetProcessesByName("AnomalyCoopDX11AVX");
        try { return processes.Length != 0; } finally { foreach (var process in processes) process.Dispose(); }
    }
    private async Task ImportPackageAsync()
    {
        using var picker = new OpenFileDialog { Filter = "Стартовий пакет Zone Coop|*.zip;channel.json", Title = "Оберіть підписаний стартовий ZIP або bundled/channel.json" };
        if (picker.ShowDialog(this) != DialogResult.OK) return;
        _channelRevision++;
        _status.Text = "Перевіряємо пакет з диска…";
        var source = picker.FileName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)
            ? await Task.Run(() => TrustedUpdates.Extract(picker.FileName, Path.Combine(Cache, "packages")), Token)
            : Path.GetDirectoryName(picker.FileName)!;
        var bundle = new[] { Path.Combine(source, "Zone-Coop", "bundled"), Path.Combine(source, "bundled"), source }.FirstOrDefault(folder => File.Exists(Path.Combine(folder, "channel.json")) && File.Exists(Path.Combine(folder, "channel.sig"))) ?? throw new InvalidDataException("У ZIP немає підписаного опису Zone Coop.");
        var candidate = _updates.LoadLocal(bundle);
        if (_channel is not null && TrustedUpdates.VersionOf(candidate.Data.GameVersion) < TrustedUpdates.VersionOf(_channel.Data.GameVersion)) throw new InvalidDataException("Цей пакет старіший за збережений. Поточні файли залишено.");
        await PreparePackageAsync(candidate, localOnly: true);
        await Task.Run(() => SaveChannel(candidate), Token);
        _availableChannel = candidate; _onlineFailed = false; _checkedOnline = false;
        RefreshDetails(); _status.Text = "Пакет " + candidate.Data.GameVersion + " відкрито з диска. GitHub для встановлення не потрібен.";
    }
}
