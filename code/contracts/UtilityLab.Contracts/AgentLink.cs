using System.Net.WebSockets;
using System.Text;
using System.Threading.Channels;

namespace UtilityLab.Contracts;

/// <summary>
/// The plugin's side of the connection to the agent. Reconnects by itself and never blocks the caller,
/// because the caller is the game thread.
/// </summary>
public sealed class AgentLink(Uri address, string token, Action<PluginMessage> onMessage, Action onConnected) : IDisposable
{
    private readonly CancellationTokenSource _stop = new();
    private readonly Channel<PluginMessage> _outgoing = Channel.CreateBounded<PluginMessage>(
        new BoundedChannelOptions(100) { FullMode = BoundedChannelFullMode.DropOldest });

    /// <summary>Creates the link from the environment variables the agent sets, or null when started without an agent.</summary>
    public static AgentLink? FromEnvironment(Action<PluginMessage> onMessage, Action onConnected) =>
        Uri.TryCreate(Environment.GetEnvironmentVariable(PluginEnvironment.Address), UriKind.Absolute, out var address)
        && Environment.GetEnvironmentVariable(PluginEnvironment.Token) is { Length: > 0 } token
            ? new AgentLink(address, token, onMessage, onConnected)
            : null;

    public void Start() => _ = Task.Run(RunAsync);

    public void Send(PluginMessage message) => _outgoing.Writer.TryWrite(message);

    public void Dispose() => _stop.Cancel();

    private async Task RunAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            using var connection = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
            try
            {
                using var socket = new ClientWebSocket();
                socket.Options.SetRequestHeader("Authorization", $"Bearer {token}");
                await socket.ConnectAsync(address, connection.Token);
                onConnected();

                var receiving = WebSocketMessages.ReceiveAsync(socket, onMessage, connection.Token);
                var sending = SendLoopAsync(socket, connection.Token);
                await await Task.WhenAny(receiving, sending);
            }
            catch (Exception exception) when (exception is WebSocketException or OperationCanceledException or IOException)
            {
                // The agent is gone; keep trying, it may come back.
            }

            await connection.CancelAsync();
            try { await Task.Delay(TimeSpan.FromSeconds(1), _stop.Token); }
            catch (OperationCanceledException) { return; }
        }
    }

    private async Task SendLoopAsync(WebSocket socket, CancellationToken cancel)
    {
        await foreach (var message in _outgoing.Reader.ReadAllAsync(cancel))
            await WebSocketMessages.SendAsync(socket, message, cancel);
    }
}

public static class WebSocketMessages
{
    private const int MaxMessageBytes = 1024 * 1024;

    public static Task SendAsync(WebSocket socket, PluginMessage message, CancellationToken cancel) =>
        socket.SendAsync(Encoding.UTF8.GetBytes(message.ToJson()), WebSocketMessageType.Text, true, cancel);

    /// <summary>Reads messages until the other side closes. Unknown messages are skipped.</summary>
    public static async Task ReceiveAsync(WebSocket socket, Action<PluginMessage> onMessage, CancellationToken cancel)
    {
        var buffer = new byte[16 * 1024];
        using var text = new MemoryStream();
        while (socket.State == WebSocketState.Open)
        {
            var part = await socket.ReceiveAsync(buffer, cancel);
            if (part.MessageType == WebSocketMessageType.Close) return;

            text.Write(buffer, 0, part.Count);
            if (text.Length > MaxMessageBytes) throw new WebSocketException("Message too large.");
            if (!part.EndOfMessage) continue;

            if (PluginMessage.FromJson(Encoding.UTF8.GetString(text.GetBuffer(), 0, (int)text.Length)) is { } message) onMessage(message);
            text.SetLength(0);
        }
    }
}
