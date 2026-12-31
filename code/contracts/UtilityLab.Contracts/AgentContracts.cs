namespace UtilityLab.Contracts;

public enum ServerState
{
    /// <summary>No agent is connected to the backend.</summary>
    AgentOffline,
    Stopped,
    Starting,
    Running,
    Failed,
}

/// <param name="ConnectAddress">host:port for the game client, set while the server runs.</param>
/// <param name="Simulated">True when the simulator stands in for the game.</param>
public sealed record ServerStatus(
    ServerState State,
    string? Map = null,
    int Players = 0,
    string? ConnectAddress = null,
    string? GameVersion = null,
    string? PluginVersion = null,
    bool Simulated = false,
    string? Message = null);

/// <summary>Methods the backend calls on the agent.</summary>
public interface IAgentClient
{
    Task StartServer(string map);
    Task StopServer();
    Task LoadLineup(LoadLineup lineup);
    Task ClearUtility();
}

/// <summary>Methods the agent calls on the backend.</summary>
public static class AgentHubMethods
{
    public const string ReportStatus = nameof(ReportStatus);
    public const string ReportThrow = nameof(ReportThrow);
}

public static class AgentHubRoute
{
    public const string Path = "/hubs/agent";
    public const string KeyHeader = "X-Agent-Key";
}

/// <summary>Environment variables through which the agent tells the plugin where to connect.</summary>
public static class PluginEnvironment
{
    public const string Address = "UTILITYLAB_AGENT_ADDRESS";
    public const string Token = "UTILITYLAB_AGENT_TOKEN";
    public const string Map = "UTILITYLAB_MAP";
}
