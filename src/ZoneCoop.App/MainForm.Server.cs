namespace ZoneCoop;

internal sealed partial class MainForm
{
    private readonly Label _serverCaption = TextLabel("НАШ КООП-СЕРВЕР · ПЕРЕВІРЯЄМО…", 7.5f, Muted);
    private readonly System.Windows.Forms.Timer _serverTimer = new() { Interval = 15000 };
    private readonly CancellationTokenSource _serverLifetime = new();
    private Task? _serverProbe;
    private string? _serverEndpoint;
    private bool _serverReady;

    private void StartServerMonitor()
    {
        _serverTimer.Tick += async (_, _) => await RefreshServerAsync();
        _serverTimer.Start();
    }
    private Task RefreshServerAsync()
    {
        if (_preview || IsDisposed || _serverLifetime.IsCancellationRequested) return Task.CompletedTask;
        if (_serverProbe is { IsCompleted: false }) return _serverProbe;
        var endpoint = _channel?.Data.Server;
        if (endpoint is null) return Task.CompletedTask;
        if (_serverEndpoint != endpoint) { _serverReady = false; _serverEndpoint = endpoint; RefreshServerActions(); }
        return _serverProbe = CheckServerAsync(endpoint);
    }
    private async Task CheckServerAsync(string endpoint)
    {
        try
        {
            var result = await ServerAvailability.ProbeAsync(endpoint, _serverLifetime.Token);
            if (IsDisposed || _serverLifetime.IsCancellationRequested || _channel?.Data.Server != endpoint) return;
            _serverReady = result.Ready;
            _serverCaption.Text = result.Ready ? "СЕРВЕР ГОТОВИЙ · " + result.RoundTripMs + " МС" : "СЕРВЕР НЕДОСТУПНИЙ · ОЧІКУЄМО";
            _serverCaption.ForeColor = result.Ready ? Color.FromArgb(154, 191, 142) : Accent;
            RefreshServerActions();
        }
        catch (OperationCanceledException) when (_serverLifetime.IsCancellationRequested) { }
    }
    private void RefreshServerActions()
    {
        bool ready = _serverReady && _serverEndpoint == _channel?.Data.Server;
        bool launch = _game is not null && _gameFilesMatch && !PackageUpdateAvailable;
        _play.Enabled = !_busy && (!launch || ready);
        if (launch) _play.Text = ready ? "Грати  →" : "Очікуємо сервер";
        _operator.Enabled = !_busy && ready;
    }
    private async Task<bool> RequireServerAsync()
    {
        await RefreshServerAsync();
        if (!_serverReady || _serverEndpoint != _channel?.Data.Server)
        {
            _status.Text = "Сервер не відповідає або ще запускається. Повторюємо перевірку кожні 15 секунд.";
            return false;
        }
        return true;
    }
}
