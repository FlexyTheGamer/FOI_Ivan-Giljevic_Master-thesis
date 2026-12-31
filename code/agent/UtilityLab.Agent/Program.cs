using UtilityLab.Agent;

var builder = WebApplication.CreateBuilder(args);
var options = builder.Configuration.GetRequiredSection("Agent").Get<AgentOptions>()!;
var root = builder.Environment.ContentRootPath;

// Only programs on this computer can reach the agent.
builder.WebHost.UseUrls($"http://127.0.0.1:{options.PluginPort}");
builder.Services.AddSingleton(options);
builder.Services.AddSingleton(new ServerInstallation(options, root));
builder.Services.AddSingleton(services => new ServerProcess(options, services.GetRequiredService<ServerInstallation>(), root));
builder.Services.AddSingleton<PracticeAgent>();
builder.Services.AddSingleton<AgentConsole>();
builder.Services.AddHostedService<BackendLink>();

var app = builder.Build();
app.UseWebSockets();

app.Map("/plugin", async (HttpContext context, PracticeAgent agent) =>
{
    if (!context.WebSockets.IsWebSocketRequest) return Results.BadRequest();
    if (!agent.IsPluginToken(context.Request.Headers.Authorization)) return Results.Unauthorized();

    using var socket = await context.WebSockets.AcceptWebSocketAsync();
    await agent.ServePluginAsync(socket, context.RequestAborted);
    return Results.Empty;
});

app.Run();
