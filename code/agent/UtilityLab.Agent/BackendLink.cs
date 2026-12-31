using System.Text.Json.Serialization;
using Microsoft.AspNetCore.SignalR.Client;
using UtilityLab.Contracts;

namespace UtilityLab.Agent;

/// <summary>Keeps the connection to the backend open and passes messages both ways.</summary>
public sealed class BackendLink : BackgroundService
{
    private sealed class RetryForever : IRetryPolicy
    {
        public TimeSpan? NextRetryDelay(RetryContext context) => TimeSpan.FromSeconds(Math.Min(10, 1 + context.PreviousRetryCount));
    }

    private readonly PracticeAgent _agent;
    private readonly AgentConsole _console;
    private readonly ILogger<BackendLink> _logger;
    private readonly HubConnection _hub;
    private readonly SemaphoreSlim _sending = new(1, 1);

    public BackendLink(AgentOptions options, PracticeAgent agent, AgentConsole console, ILogger<BackendLink> logger)
    {
        (_agent, _console, _logger) = (agent, console, logger);

        _hub = new HubConnectionBuilder()
            .WithUrl(options.BackendUrl.TrimEnd('/') + AgentHubRoute.Path, http => http.Headers[AgentHubRoute.KeyHeader] = options.Key)
            .AddJsonProtocol(json => json.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter()))
            .WithAutomaticReconnect(new RetryForever())
            .Build();

        // Starting takes long, so it must not hold up a stop that comes after it.
        _hub.On<string>(nameof(IAgentClient.StartServer), map => { _ = Task.Run(() => agent.StartServerAsync(map)); });
        _hub.On(nameof(IAgentClient.StopServer), () => { _ = Task.Run(agent.StopServerAsync); });
        _hub.On<LoadLineup>(nameof(IAgentClient.LoadLineup), agent.SendToPluginAsync);
        _hub.On(nameof(IAgentClient.ClearUtility), () => agent.SendToPluginAsync(new ClearUtility()));

        _hub.Reconnecting += _ => { console.Connected = false; return Task.CompletedTask; };
        _hub.Reconnected += _ => OnConnectedAsync();

        agent.StatusChanged += status => { console.Show(status); _ = ReportStatusAsync(); };
        agent.ThrowLanded += thrown => { console.Show(thrown); _ = SendAsync(AgentHubMethods.ReportThrow, () => thrown); };
    }

    protected override async Task ExecuteAsync(CancellationToken stopping)
    {
        _console.Show(_agent.Status);
        while (!stopping.IsCancellationRequested)
        {
            try
            {
                await _hub.StartAsync(stopping);
                await OnConnectedAsync();
                return; // From here on the connection repairs itself.
            }
            catch (Exception exception) when (exception is HttpRequestException or TimeoutException)
            {
                _logger.LogDebug(exception, "Backend not reachable.");
                await Task.Delay(TimeSpan.FromSeconds(2), stopping);
            }
        }
    }

    public override async Task StopAsync(CancellationToken cancel)
    {
        await _agent.StopServerAsync();
        await _hub.DisposeAsync();
        await base.StopAsync(cancel);
    }

    private Task OnConnectedAsync()
    {
        _console.Connected = true;
        return ReportStatusAsync();
    }

    // Reads the status when it is its turn, so a late report can never overwrite a newer one.
    private Task ReportStatusAsync() => SendAsync(AgentHubMethods.ReportStatus, () => _agent.Status);

    private async Task SendAsync<T>(string method, Func<T> argument)
    {
        await _sending.WaitAsync();
        try
        {
            if (_hub.State == HubConnectionState.Connected) await _hub.InvokeAsync(method, argument());
        }
        catch (Exception exception) { _logger.LogWarning(exception, "Could not report to the backend."); }
        finally { _sending.Release(); }
    }
}
