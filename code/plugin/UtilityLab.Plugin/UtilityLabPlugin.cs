using SwiftlyS2.Shared;
using SwiftlyS2.Shared.Plugins;
using UtilityLab.Contracts;

namespace UtilityLab.Plugin;

[PluginMetadata(Id = "utilitylab", Name = "UtilityLab", Version = Version, Author = "UtilityLab")]
public sealed class UtilityLabPlugin(ISwiftlyCore core) : BasePlugin(core)
{
    private const string Version = "0.1.0";

    private SwiftlyGame? _game;
    private AgentLink? _link;

    public override void Load(bool hotReload)
    {
        var game = _game = new SwiftlyGame(Core);
        PracticeController? controller = null;

        _link = AgentLink.FromEnvironment(
            message => game.Run(() => controller?.Handle(message)),
            onConnected: () => game.Run(() =>
            {
                _link?.Send(new PluginReady(Environment.GetEnvironmentVariable(PluginEnvironment.Map) ?? "", Version));
                _link?.Send(new PlayersChanged(game.PlayerCount));
            }));
        if (_link is not { } link)
        {
            Console.WriteLine("[UtilityLab] Started without the agent, so the web app cannot reach this server.");
            return;
        }

        controller = new PracticeController(game, link.Send);
        link.Start();
        Console.WriteLine($"[UtilityLab] Plugin {Version} loaded. The server is up, keep this window open.");
    }

    public override void Unload()
    {
        _link?.Dispose();
        _game?.Dispose();
    }
}
