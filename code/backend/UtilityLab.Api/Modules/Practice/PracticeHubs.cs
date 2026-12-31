using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.SignalR;
using UtilityLab.Contracts;

namespace UtilityLab.Api.Modules.Practice;

public interface IPracticeClient
{
    Task StatusChanged(PracticeStatus status);
    Task AttemptRecorded(AttemptDto attempt);
}

/// <summary>Pushes live updates to browsers. Browsers send their commands over REST.</summary>
public sealed class PracticeHub(PracticeService practice) : Hub<IPracticeClient>
{
    public override async Task OnConnectedAsync()
    {
        await base.OnConnectedAsync();
        await Clients.Caller.StatusChanged(practice.Status);
    }
}

/// <summary>The connection opened by the agent on the player's computer.</summary>
public sealed class AgentHub(PracticeService practice) : Hub<IAgentClient>
{
    public override async Task OnConnectedAsync()
    {
        await base.OnConnectedAsync();
        await practice.AgentConnectedAsync(Context.ConnectionId);
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        await practice.AgentDisconnectedAsync(Context.ConnectionId);
        await base.OnDisconnectedAsync(exception);
    }

    public Task ReportStatus(ServerStatus status) => practice.StatusReportedAsync(Context.ConnectionId, status);

    public Task ReportThrow(ThrowLanded thrown) => practice.ThrowReportedAsync(Context.ConnectionId, thrown);
}

public static class AgentKey
{
    public static bool Matches(string expected, string? actual) =>
        expected.Length > 0 && actual is not null
        && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(actual));
}
