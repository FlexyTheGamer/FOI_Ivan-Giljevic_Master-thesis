namespace UtilityLab.Agent;

public sealed class AgentOptions
{
    public required string BackendUrl { get; init; }
    public required string Key { get; init; }

    /// <summary>Starts the simulator instead of the game, to work without CS2.</summary>
    public bool UseSimulator { get; init; }
    public int PluginPort { get; init; } = 27600;
    public int GamePort { get; init; } = 27015;

    /// <summary>A separate copy of the CS2 server. Never the installation used for playing.</summary>
    public required string ServerDirectory { get; init; }
    public required string SwiftlyDirectory { get; init; }
    public required string PluginDirectory { get; init; }
    public required string SimulatorPath { get; init; }
}
