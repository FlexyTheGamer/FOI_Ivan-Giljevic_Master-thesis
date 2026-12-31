using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using UtilityLab.Api.Data;
using UtilityLab.Api.Modules.Maps;
using UtilityLab.Api.Modules.Practice;
using UtilityLab.Contracts;

var builder = WebApplication.CreateBuilder(args);

var connection = builder.Configuration.GetConnectionString("UtilityLab")
    ?? throw new InvalidOperationException("Connection string 'UtilityLab' is missing. See README.md for the setup.");
var agentKey = builder.Configuration["Agent:Key"] ?? "";
if (agentKey.Length == 0) throw new InvalidOperationException("Agent:Key is missing.");
var origins = builder.Configuration.GetSection("AllowedOrigins").Get<string[]>() ?? [];

builder.Services.AddDbContext<UtilityLabDb>(options => options.UseNpgsql(connection));
builder.Services.ConfigureHttpJsonOptions(options => options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddSignalR(options => options.MaximumReceiveMessageSize = 512 * 1024) // a flight path has hundreds of points
    .AddJsonProtocol(options => options.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddProblemDetails();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<PracticeService>();

var app = builder.Build();

app.UseExceptionHandler();

// Other web sites must not be able to start programs on the player's computer through this API.
app.Use(async (context, next) =>
{
    var origin = context.Request.Headers.Origin.ToString();
    var own = $"{context.Request.Scheme}://{context.Request.Host}";
    if (origin.Length > 0 && origin != own && !origins.Contains(origin))
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
    else if (context.Request.Path.StartsWithSegments(AgentHubRoute.Path)
             && !AgentKey.Matches(agentKey, context.Request.Headers[AgentHubRoute.KeyHeader]))
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
    else
        await next();
});

var api = app.MapGroup("/api");
api.MapMaps();
api.MapPractice();
app.MapHub<PracticeHub>("/hubs/practice");
app.MapHub<AgentHub>(AgentHubRoute.Path);

await using (var scope = app.Services.CreateAsyncScope())
{
    var db = scope.ServiceProvider.GetRequiredService<UtilityLabDb>();
    await db.Database.MigrateAsync();
    await SeedData.ApplyAsync(db);
    // Sessions left open by a backend that stopped; a server that still runs gets a new one when the agent reports.
    await db.Sessions.Where(s => s.EndedAt == null)
        .ExecuteUpdateAsync(s => s.SetProperty(x => x.EndedAt, DateTimeOffset.UtcNow));
}

app.Run();
