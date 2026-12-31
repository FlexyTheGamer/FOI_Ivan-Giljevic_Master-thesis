using System.Diagnostics;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using UtilityLab.Contracts;

namespace UtilityLab.Agent;

/// <summary>Owns the game server and the connection to its plugin, and reports what happens to them.</summary>
public sealed class PracticeAgent(AgentOptions options, ServerProcess server, ServerInstallation installation, ILogger<PracticeAgent> logger) : IAsyncDisposable
{
    private static readonly TimeSpan StartTimeout = TimeSpan.FromMinutes(2);

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Lock _statusLock = new();
    private CancellationTokenSource _starting = new();
    private TaskCompletionSource<PluginReady> _ready = new();
    private Process? _process;
    private WebSocket? _plugin;
    private string? _token;

    public ServerStatus Status { get; private set; } = new(ServerState.Stopped);

    public event Action<ServerStatus>? StatusChanged;
    public event Action<ThrowLanded>? ThrowLanded;

    public async Task StartServerAsync(string map)
    {
        await _gate.WaitAsync();
        try
        {
            if (Status.State == ServerState.Running && Status.Map == map) return;
            await StopProcessAsync();

            _starting = new CancellationTokenSource(StartTimeout);
            _ready = new TaskCompletionSource<PluginReady>(TaskCreationOptions.RunContinuationsAsynchronously);
            _token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            Change(_ => new ServerStatus(ServerState.Starting, map, GameVersion: GameVersion, Simulated: options.UseSimulator));

            try
            {
                var process = await Task.Run(() => server.Start(map, _token));
                _process = process;
                process.EnableRaisingEvents = true;
                process.Exited += (_, _) => OnExited(process);
                if (process.HasExited) OnExited(process);

                var ready = await _ready.Task.WaitAsync(_starting.Token);
                Change(status => status with
                {
                    State = ServerState.Running, Map = ready.Map, PluginVersion = ready.PluginVersion,
                    ConnectAddress = $"127.0.0.1:{options.GamePort}",
                });
                ServerProcess.SetTitle(process, $"UtilityLab server - RUNNING - {ready.Map} - CS2 {GameVersion} - plugin {ready.PluginVersion} - closing this window stops the server");
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "The server did not start.");
                await StopProcessAsync();
                var reason = exception is OperationCanceledException ? "The server did not answer in time." : exception.Message;
                Change(_ => new ServerStatus(ServerState.Failed, map, Message: reason));
            }
        }
        finally { _gate.Release(); }
    }

    public async Task StopServerAsync()
    {
        await _starting.CancelAsync(); // Lets a stop interrupt a start that is still running.
        await _gate.WaitAsync();
        try
        {
            await StopProcessAsync();
            Change(_ => new ServerStatus(ServerState.Stopped));
        }
        finally { _gate.Release(); }
    }

    public async Task SendToPluginAsync(PluginMessage message)
    {
        if (_plugin is not { State: WebSocketState.Open } plugin) return;
        Change(status => status with { Message = null }); // The previous refusal no longer matters.
        await _gate.WaitAsync();
        try { await WebSocketMessages.SendAsync(plugin, message, CancellationToken.None); }
        catch (WebSocketException exception) { logger.LogWarning(exception, "The plugin connection was lost."); }
        finally { _gate.Release(); }
    }

    public bool IsPluginToken(string? authorization) =>
        _token is { } token && authorization is not null
        && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes($"Bearer {token}"), Encoding.UTF8.GetBytes(authorization));

    public async Task ServePluginAsync(WebSocket socket, CancellationToken cancel)
    {
        _plugin = socket;
        try { await WebSocketMessages.ReceiveAsync(socket, OnPluginMessage, cancel); }
        catch (Exception exception) when (exception is WebSocketException or OperationCanceledException) { /* The server stopped. */ }
        finally { Interlocked.CompareExchange(ref _plugin, null, socket); }
    }

    public async ValueTask DisposeAsync()
    {
        await _starting.CancelAsync();
        await StopProcessAsync();
    }

    private string? GameVersion => options.UseSimulator ? "simulator" : installation.GameVersion;

    private void OnPluginMessage(PluginMessage message)
    {
        switch (message)
        {
            case PluginReady ready:
                _ready.TrySetResult(ready);
                break;
            case PlayersChanged players:
                Change(status => status with { Players = players.Count });
                break;
            case ThrowLanded thrown:
                ThrowLanded?.Invoke(thrown);
                break;
            case CommandFailed failed:
                logger.LogWarning("The plugin rejected a command: {Reason}", failed.Reason);
                Change(status => status with { Message = failed.Reason });
                break;
        }
    }

    private void OnExited(Process process)
    {
        if (_process != process) return; // Stopped by us.
        _process = null;
        if (!_ready.TrySetException(new InvalidOperationException("The server closed while starting.")))
            Change(_ => new ServerStatus(ServerState.Stopped, Message: "The server window was closed or the server crashed."));
    }

    private async Task StopProcessAsync()
    {
        var process = Interlocked.Exchange(ref _process, null);
        if (process is null) return;
        await ServerProcess.StopAsync(process);
        process.Dispose();
    }

    private void Change(Func<ServerStatus, ServerStatus> change)
    {
        ServerStatus status;
        lock (_statusLock)
        {
            status = change(Status);
            if (status == Status) return;
            Status = status;
        }
        StatusChanged?.Invoke(status);
    }
}
