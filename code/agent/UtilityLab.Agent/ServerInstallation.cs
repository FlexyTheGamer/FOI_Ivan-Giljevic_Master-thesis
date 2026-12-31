using System.Text.RegularExpressions;

namespace UtilityLab.Agent;

/// <summary>Prepares the separate CS2 server copy: SwiftlyS2, the UtilityLab plugin and the practice settings.</summary>
public sealed partial class ServerInstallation(AgentOptions options, string contentRoot)
{
    private const string PluginName = "UtilityLab.Plugin";
    private const string SwiftlySearchPath = "csgo/addons/swiftlys2";

    private string Csgo => Path.Combine(options.ServerDirectory, "game", "csgo");

    public string Executable => Path.Combine(options.ServerDirectory, "game", "bin", "win64", "cs2.exe");

    public string? GameVersion
    {
        get
        {
            var file = Path.Combine(Csgo, "steam.inf");
            return File.Exists(file)
                ? File.ReadLines(file).FirstOrDefault(l => l.StartsWith("PatchVersion=", StringComparison.Ordinal))?["PatchVersion=".Length..].Trim()
                : null;
        }
    }

    public void Prepare()
    {
        // Modifying the installation used for playing could get the player banned.
        if (options.ServerDirectory.Replace('/', '\\').Contains(@"\steamapps\common\", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("ServerDirectory points to a Steam library. Use a separate server copy.");
        if (!File.Exists(Executable)) throw new InvalidOperationException($"No CS2 server found in {options.ServerDirectory}.");

        var pluginSource = Path.GetFullPath(options.PluginDirectory, contentRoot);
        if (!File.Exists(Path.Combine(pluginSource, PluginName + ".dll"))) throw new InvalidOperationException($"The plugin is not built: {pluginSource}.");

        var swiftly = Path.Combine(Csgo, "addons", "swiftlys2");
        if (!Directory.Exists(Path.Combine(swiftly, "bin")))
            CopyDirectory(Path.Combine(options.SwiftlyDirectory, "addons"), Path.Combine(Csgo, "addons"));

        // Only one UtilityLab plugin may run; the feasibility spike left another one behind.
        var plugins = Path.Combine(swiftly, "plugins");
        foreach (var old in Directory.GetDirectories(plugins, "UtilityLab.*")) Directory.Delete(old, recursive: true);
        CopyDirectory(pluginSource, Path.Combine(plugins, PluginName));

        EnableSwiftly(Path.Combine(Csgo, "gameinfo.gi"));

        File.Copy(Path.Combine(AppContext.BaseDirectory, "practice.cfg"), Path.Combine(Csgo, "cfg", "utilitylab.cfg"), overwrite: true);
        File.WriteAllText(Path.Combine(Csgo, "cfg", "gamemode_competitive_server.cfg"), "exec utilitylab.cfg\n");
    }

    /// <summary>A game update restores the original gameinfo.gi, so this runs before every start.</summary>
    private static void EnableSwiftly(string gameinfo)
    {
        var text = File.ReadAllText(gameinfo);
        var changed = AddSearchPath(text);
        if (changed != text) File.WriteAllText(gameinfo, changed);
    }

    public static string AddSearchPath(string gameinfo)
    {
        if (gameinfo.Contains(SwiftlySearchPath, StringComparison.Ordinal)) return gameinfo;

        var line = LowViolenceLine().Match(gameinfo);
        if (!line.Success) throw new InvalidOperationException("gameinfo.gi has an unexpected format.");
        return gameinfo.Insert(line.Index + line.Length, $"{line.Groups["indent"].Value}Game\t{SwiftlySearchPath}{line.Groups["eol"].Value}");
    }

    [GeneratedRegex(@"^(?<indent>[ \t]*)Game_LowViolence[ \t]+csgo_lv[^\r\n]*(?<eol>\r?\n)", RegexOptions.Multiline)]
    private static partial Regex LowViolenceLine();

    private static void CopyDirectory(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var directory in Directory.GetDirectories(from, "*", SearchOption.AllDirectories))
            Directory.CreateDirectory(Path.Combine(to, Path.GetRelativePath(from, directory)));
        foreach (var file in Directory.GetFiles(from, "*", SearchOption.AllDirectories))
            File.Copy(file, Path.Combine(to, Path.GetRelativePath(from, file)), overwrite: true);
    }
}
