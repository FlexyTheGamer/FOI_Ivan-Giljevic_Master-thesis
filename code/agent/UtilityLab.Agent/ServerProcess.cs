using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using UtilityLab.Contracts;

namespace UtilityLab.Agent;

/// <summary>Starts and stops the game server, or the simulator in its place.</summary>
public sealed partial class ServerProcess(AgentOptions options, ServerInstallation installation, string contentRoot)
{
    public Process Start(string map, string token)
    {
        // The map name ends up on a command line.
        if (!MapName().IsMatch(map)) throw new ArgumentException("Invalid map name.", nameof(map));

        ProcessStartInfo start;
        if (options.UseSimulator)
        {
            start = new ProcessStartInfo(Path.GetFullPath(options.SimulatorPath, contentRoot));
        }
        else
        {
            StopLeftovers();
            installation.Prepare();

            // RCON stays off because neither -usercon nor rcon_password is set.
            start = new ProcessStartInfo(installation.Executable) { WorkingDirectory = Path.GetDirectoryName(installation.Executable)! };
            foreach (var argument in (string[])[
                "-dedicated", "-console", "-ip", "127.0.0.1", "-port", options.GamePort.ToString(CultureInfo.InvariantCulture), "-maxplayers", "10",
                "+sv_lan", "1", "+game_type", "0", "+game_mode", "1", "+map", map])
                start.ArgumentList.Add(argument);
        }

        start.UseShellExecute = false;
        start.Environment[PluginEnvironment.Address] = $"ws://127.0.0.1:{options.PluginPort}/plugin";
        start.Environment[PluginEnvironment.Token] = token;
        start.Environment[PluginEnvironment.Map] = map;

        try { return Process.Start(start) ?? throw new InvalidOperationException("The server did not start."); }
        catch (Win32Exception exception) { throw new InvalidOperationException($"Cannot start {start.FileName}: {exception.Message}"); }
    }

    public static async Task StopAsync(Process process)
    {
        if (process.HasExited) return;
        process.Kill(entireProcessTree: true);
        await process.WaitForExitAsync();
    }

    /// <summary>Tells the player what the otherwise empty server window is.</summary>
    public static void SetTitle(Process process, string title)
    {
        process.Refresh();
        if (OperatingSystem.IsWindows() && !process.HasExited && process.MainWindowHandle != 0) SetWindowText(process.MainWindowHandle, title);
    }

    /// <summary>Stops a server left behind by an agent that crashed. The player's own game has another path.</summary>
    private void StopLeftovers()
    {
        foreach (var process in Process.GetProcessesByName("cs2"))
        {
            using (process)
            {
                try
                {
                    if (!string.Equals(process.MainModule?.FileName, installation.Executable, StringComparison.OrdinalIgnoreCase)) continue;
                    process.Kill();
                    process.WaitForExit(TimeSpan.FromSeconds(10));
                }
                catch (Exception exception) when (exception is Win32Exception or InvalidOperationException)
                {
                    // Not accessible or already gone.
                }
            }
        }
    }

    [GeneratedRegex("^[a-z0-9_]{1,64}$")]
    private static partial Regex MapName();

    [LibraryImport("user32.dll", EntryPoint = "SetWindowTextW", StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWindowText(nint window, string text);
}
