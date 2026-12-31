using UtilityLab.Contracts;

namespace UtilityLab.Agent;

/// <summary>Shows the player in plain words what is running.</summary>
public sealed class AgentConsole(AgentOptions options)
{
    private readonly Lock _lock = new();
    private ServerStatus _status = new(ServerState.Stopped);

    public bool Connected
    {
        get;
        set { field = value; Print(); }
    }

    public void Show(ServerStatus status)
    {
        _status = status;
        Print();
    }

    public void Show(ThrowLanded thrown)
    {
        lock (_lock) Console.WriteLine($"  {DateTime.Now:HH:mm:ss}  {thrown.Grenade} landed, {thrown.Technique}");
    }

    private void Print()
    {
        lock (_lock)
        {
            Console.WriteLine();
            Console.WriteLine($"  UtilityLab agent   {DateTime.Now:HH:mm:ss}");
            Line("Web app", Connected ? "connected" : $"connecting to {options.BackendUrl} ...", Connected ? ConsoleColor.Green : ConsoleColor.Yellow);
            Line("Server", _status.State.ToString().ToUpperInvariant(), _status.State switch
            {
                ServerState.Running => ConsoleColor.Green,
                ServerState.Failed => ConsoleColor.Red,
                ServerState.Starting => ConsoleColor.Yellow,
                _ => ConsoleColor.Gray,
            });
            if (_status.Map is { } map) Line("Map", map);
            if (_status.GameVersion is { } game) Line("CS2 version", game);
            if (_status.PluginVersion is { } plugin) Line("Plugin", plugin);
            if (_status.State == ServerState.Running) Line("Players", _status.Players.ToString());
            if (_status.ConnectAddress is { } address) Line("Join with", $"connect {address}");
            if (_status.Message is { } message) Line("Note", message, ConsoleColor.Yellow);
        }
    }

    private static void Line(string name, string value, ConsoleColor color = ConsoleColor.Gray)
    {
        Console.Write($"    {name,-12} ");
        Console.ForegroundColor = color;
        Console.WriteLine(value);
        Console.ResetColor();
    }
}
