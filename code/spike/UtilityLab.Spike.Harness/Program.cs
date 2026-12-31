using System.Net.WebSockets;
using System.Text;

// Stands in for the future agent: the plugin connects here, and commands are posted over HTTP.
//   POST /cmd             body is forwarded to the plugin
//   GET  /events?after=N  events received since line N
var builder = WebApplication.CreateBuilder(args);
builder.WebHost.UseUrls("http://127.0.0.1:27600");
builder.Logging.SetMinimumLevel(LogLevel.Warning);
var app = builder.Build();

var logPath = args.FirstOrDefault() ?? "events.jsonl";
var events = new List<string>();
WebSocket? plugin = null;

// A web page must not be able to drive the game through this port.
app.Use(async (context, next) =>
{
    if (context.Request.Headers.ContainsKey("Origin")) context.Response.StatusCode = StatusCodes.Status403Forbidden;
    else await next();
});
app.UseWebSockets();

app.Map("/plugin", async context =>
{
    if (!context.WebSockets.IsWebSocketRequest)
    {
        context.Response.StatusCode = StatusCodes.Status400BadRequest;
        return;
    }

    using var socket = await context.WebSockets.AcceptWebSocketAsync();
    plugin = socket;
    Console.WriteLine("plugin connected");

    var buffer = new byte[64 * 1024];
    var text = new MemoryStream();
    try
    {
        while (socket.State == WebSocketState.Open)
        {
            var part = await socket.ReceiveAsync(buffer, context.RequestAborted);
            if (part.MessageType == WebSocketMessageType.Close) break;

            text.Write(buffer, 0, part.Count);
            if (!part.EndOfMessage) continue;

            var line = Encoding.UTF8.GetString(text.ToArray());
            text.SetLength(0);
            lock (events)
            {
                events.Add(line);
                File.AppendAllText(logPath, line + Environment.NewLine);
            }
            Console.WriteLine(line.Length > 200 ? line[..200] + "..." : line);
        }
    }
    catch (Exception exception) when (exception is WebSocketException or OperationCanceledException)
    {
        // The game server closed or crashed.
    }

    if (ReferenceEquals(plugin, socket)) plugin = null;
    Console.WriteLine("plugin disconnected");
});

app.MapPost("/cmd", async (HttpRequest request) =>
{
    if (plugin is not { State: WebSocketState.Open } socket) return Results.Problem("Plugin is not connected.", statusCode: 503);

    using var reader = new StreamReader(request.Body);
    var body = await reader.ReadToEndAsync();
    await socket.SendAsync(Encoding.UTF8.GetBytes(body), WebSocketMessageType.Text, true, CancellationToken.None);
    lock (events) return Results.Text(events.Count.ToString());
});

app.MapGet("/events", (int after = 0) =>
{
    lock (events) return Results.Text(string.Join('\n', events.Skip(after)));
});

app.Run();
