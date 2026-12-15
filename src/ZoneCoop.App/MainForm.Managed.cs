namespace ZoneCoop;

internal sealed partial class MainForm
{
    private string? _contentFolder, _contentHash, _managedSource, _managedHash;
    private ContentSnapshot? _contentSnapshot;
    private bool _managedReady;
    private VerifiedChannel? ContentChannel => LocalChannels.ContentSource(_channel, AvailableChannel);
    private bool HasServerContent => ContentChannel?.Data.Content is not null;
    private bool ManagedReady => _managedReady && _managedSource == _game?.GameDir && _managedHash == ContentChannel?.Data.Content?.Sha256;

    private async Task<bool> PrepareOnlineGameAsync()
    {
        var source = _game ?? throw new InvalidOperationException("Спочатку оберіть готову GAMMA та профіль.");
        var channel = ContentChannel ?? throw new InvalidOperationException("Немає опису серверного набору модів.");
        var artifact = channel.Data.Content ?? throw new InvalidOperationException("Цей випуск не містить списку серверних модів.");
        _status.Text = "Перевіряємо повний набір модів для сервера…";
        if (_contentHash != artifact.Sha256 || _contentSnapshot is null || _contentFolder is null || !File.Exists(Path.Combine(_contentFolder, "content.json")))
        {
            var progress = new Progress<int>(value => { if (!IsDisposed) _progress.Value = value; });
            var archive = await Task.Run(() => _updates.FetchAsync(channel, artifact, Path.Combine(Cache, "downloads"), progress, Token), Token);
            var folder = await Task.Run(() => TrustedUpdates.Extract(archive, Path.Combine(Cache, "packages")), Token);
            var snapshot = await Task.Run(() => ManagedGame.Load(folder, channel.Data.GameVersion, channel.Data.Server), Token);
            _contentFolder = folder; _contentSnapshot = snapshot; _contentHash = artifact.Sha256;
        }
        var plan = await Task.Run(() => ManagedGame.Plan(source.GameDir, _contentSnapshot, _packageFolder!, _contentFolder!), Token);
        Program.Log("Server mod check: extra=" + plan.Extra.Count + ", unavailable=" + plan.Missing.Count);
        foreach (var path in plan.Extra) Program.Log("Excluded from online game: " + path);
        foreach (var path in plan.Missing) Program.Log("Required base file unavailable: " + path);
        Token.ThrowIfCancellationRequested();
        if (plan.Missing.Count != 0) {
            _managedReady = false; _gammaRepairRequired = true; RefreshDownloads();
            throw new InvalidDataException("У вибраній папці GAMMA бракує потрібних файлів або вони іншої версії. Перевірте папку гри в налаштуваннях.\n\nДля відновлення відкрийте «Завантаження» → «Оновити / відновити GAMMA». Оберіть окрему порожню папку; наявні моди використовуються повторно, профіль зберігається.\n\n" + string.Join("\n", plan.Missing.Take(10)) + "\nПовний список є у журналі лаунчера.");
        }
        if (await Task.Run(() => ManagedGame.Ready(plan, artifact.Sha256), Token))
        {
            _managedReady = true; _managedSource = source.GameDir; _managedHash = artifact.Sha256;
            _status.Text = "Повний набір модів перевірено. Онлайн-гра відповідає серверу."; return false;
        }
        _applying = true; RefreshDownloads();
        try
        {
            var progress = new Progress<string>(message => { if (!IsDisposed) _status.Text = message; });
            await Task.Run(() => ManagedGame.Build(plan, _contentFolder!, artifact.Sha256, progress));
            _managedReady = true; _managedSource = source.GameDir; _managedHash = artifact.Sha256;
            _status.Text = "Онлайн-гра підготовлена. Зайвих файлів виключено: " + plan.Extra.Count + ". Натисніть «Грати»."; return true;
        }
        finally { _applying = false; }
    }
    private GameProfile OnlineProfile(GameProfile profile) => HasServerContent ? profile with { GameDir = ManagedGame.Destination(profile.GameDir) } : profile;
}
