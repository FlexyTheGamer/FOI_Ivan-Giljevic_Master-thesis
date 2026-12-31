using System.Net.WebSockets;
using System.Text;
using System.Threading.Channels;

namespace UtilityLab.Spike.Plugin;

/// <summary>
/// WebSocket client that keeps reconnecting. Runs outside the game thread, so callers never block a tick.
/// </summary>
internal sealed class HarnessLink(Uri address, Action<string> onMessage, Action onConnected) : IDisposable
{
    private readonly CancellationTokenSource _stop = new();
    private readonly Channel<string> _outgoing = Channel.CreateBounded<string>(
        new BoundedChannelOptions(1000) { FullMode = BoundedChannelFullMode.DropOldest });

    public void Start() => _ = Task.Run(RunAsync);

    public void Send(string message) => _outgoing.Writer.TryWrite(message);

    public void Dispose() => _stop.Cancel();

    private async Task RunAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            using var connection = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
            try
            {
                using var socket = new ClientWebSocket();
                await socket.ConnectAsync(address, connection.Token);
                onConnected();

                await Task.WhenAny(SendLoopAsync(socket, connection.Token), ReceiveLoopAsync(socket, connection.Token));
            }
            catch (Exception exception) when (exception is WebSocketException or OperationCanceledException or IOException)
            {
                // The harness is not running; try again below.
            }

            await connection.CancelAsync();
            try { await Task.Delay(1000, _stop.Token); } catch (OperationCanceledException) { }
        }
    }

    private async Task SendLoopAsync(ClientWebSocket socket, CancellationToken cancel)
    {
        await foreach (var message in _outgoing.Reader.ReadAllAsync(cancel))
            await socket.SendAsync(Encoding.UTF8.GetBytes(message), WebSocketMessageType.Text, true, cancel);
    }

    private async Task ReceiveLoopAsync(ClientWebSocket socket, CancellationToken cancel)
    {
        var buffer = new byte[16 * 1024];
        var text = new MemoryStream();
        while (socket.State == WebSocketState.Open)
        {
            var part = await socket.ReceiveAsync(buffer, cancel);
            if (part.MessageType == WebSocketMessageType.Close) return;

            text.Write(buffer, 0, part.Count);
            if (!part.EndOfMessage) continue;

            onMessage(Encoding.UTF8.GetString(text.ToArray()));
            text.SetLength(0);
        }
    }
}
