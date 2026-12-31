using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using UtilityLab.Api.Data;
using UtilityLab.Api.Modules.Maps;
using UtilityLab.Api.Modules.Practice;
using UtilityLab.Contracts;

namespace UtilityLab.Tests;

/// <summary>Runs the real API on an empty database. Needs UTILITYLAB_TEST_DB, a connection string without a database name.</summary>
public sealed class ApiFixture : IAsyncLifetime
{
    public static readonly string? Server = Environment.GetEnvironmentVariable("UTILITYLAB_TEST_DB");
    public const string Key = "test-key";

    public WebApplicationFactory<UtilityLabDb> App { get; } = new WebApplicationFactory<UtilityLabDb>().WithWebHostBuilder(host =>
    {
        host.UseEnvironment("Testing");
        host.UseSetting("ConnectionStrings:UtilityLab", $"{Server};Database=utilitylab_test_{Guid.NewGuid():N}");
        host.UseSetting("Agent:Key", Key);
        host.UseSetting("AllowedOrigins:0", "http://localhost:5173");
    });

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public async ValueTask DisposeAsync()
    {
        if (Server is not null)
        {
            await using var scope = App.Services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<UtilityLabDb>().Database.EnsureDeletedAsync();
        }
        await App.DisposeAsync();
    }

    public HubConnection Connect(string path, string? key = null) => new HubConnectionBuilder()
        .WithUrl($"http://localhost{path}", options =>
        {
            options.HttpMessageHandlerFactory = _ => App.Server.CreateHandler();
            options.Transports = Microsoft.AspNetCore.Http.Connections.HttpTransportType.LongPolling;
            if (key is not null) options.Headers[AgentHubRoute.KeyHeader] = key;
        })
        .AddJsonProtocol(json => json.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter()))
        .Build();
}

public sealed class ApiTests(ApiFixture fixture) : IClassFixture<ApiFixture>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static void RequireDatabase() => Assert.SkipWhen(ApiFixture.Server is null, "UTILITYLAB_TEST_DB is not set.");

    [Fact]
    public async Task Mirage_is_seeded_with_lineups_inside_the_radar()
    {
        RequireDatabase();
        var map = await fixture.App.CreateClient().GetFromJsonAsync<MapDetail>("/api/maps/de_mirage", Json, Cancel);
        Assert.Equal(5, map!.Targets.Sum(t => t.Lineups.Count));
        Assert.All(map.Targets, t =>
        {
            Assert.InRange(t.Radar.X, 0, map.Radar.Size);
            Assert.InRange(t.Radar.Y, 0, map.Radar.Size);
            Assert.All(t.Lineups, l => Assert.Equal(3, l.Steps.Count));
        });
    }

    [Theory]
    [InlineData("https://evil.example", HttpStatusCode.Forbidden)]
    [InlineData("http://localhost:5173", HttpStatusCode.OK)]
    [InlineData(null, HttpStatusCode.OK)]
    public async Task Other_web_sites_are_rejected(string? origin, HttpStatusCode expected)
    {
        RequireDatabase();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/maps");
        if (origin is not null) request.Headers.Add("Origin", origin);
        Assert.Equal(expected, (await fixture.App.CreateClient().SendAsync(request, Cancel)).StatusCode);
    }

    [Fact]
    public async Task Agent_without_the_key_is_rejected()
    {
        RequireDatabase();
        await using var agent = fixture.Connect(AgentHubRoute.Path, "wrong");
        var error = await Assert.ThrowsAsync<HttpRequestException>(() => agent.StartAsync(Cancel));
        Assert.Equal(HttpStatusCode.Unauthorized, error.StatusCode);
    }

    [Fact]
    public async Task Throw_travels_from_the_agent_to_the_browser_and_the_database()
    {
        RequireDatabase();
        var http = fixture.App.CreateClient();
        var map = await http.GetFromJsonAsync<MapDetail>("/api/maps/de_mirage", Json, Cancel);
        var lineup = map!.Targets.Single(t => t.Name == "Cat").Lineups.Single();

        // Nothing works before an agent is there.
        Assert.Equal(HttpStatusCode.Conflict, (await http.PostAsJsonAsync("/api/practice/server/start", new { mapId = "de_mirage" }, Cancel)).StatusCode);

        await using var agent = fixture.Connect(AgentHubRoute.Path, ApiFixture.Key);
        var started = new TaskCompletionSource<string>();
        var loaded = new TaskCompletionSource<LoadLineup>();
        agent.On<string>("StartServer", started.SetResult);
        agent.On<LoadLineup>("LoadLineup", loaded.SetResult);
        await agent.StartAsync(Cancel);

        await using var browser = fixture.Connect("/hubs/practice");
        var recorded = new TaskCompletionSource<AttemptDto>();
        browser.On<AttemptDto>("AttemptRecorded", recorded.SetResult);
        await browser.StartAsync(Cancel);

        await agent.InvokeAsync(AgentHubMethods.ReportStatus, new ServerStatus(ServerState.Stopped), Cancel);
        Assert.Equal(HttpStatusCode.NotFound, (await http.PostAsJsonAsync("/api/practice/server/start", new { mapId = "de_nope" }, Cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, (await http.PostAsJsonAsync("/api/practice/server/start", new { mapId = "de_mirage" }, Cancel)).StatusCode);
        Assert.Equal("de_mirage", await started.Task.WaitAsync(TimeSpan.FromSeconds(5), Cancel));

        // The server is still starting.
        Assert.Equal(HttpStatusCode.Conflict, (await http.PostAsync($"/api/practice/lineups/{lineup.Id}", null, Cancel)).StatusCode);

        await agent.InvokeAsync(AgentHubMethods.ReportStatus, new ServerStatus(ServerState.Running, "de_mirage", 1), Cancel);
        Assert.Equal(HttpStatusCode.Accepted, (await http.PostAsync($"/api/practice/lineups/{lineup.Id}", null, Cancel)).StatusCode);
        var command = await loaded.Task.WaitAsync(TimeSpan.FromSeconds(5), Cancel);

        var landing = command.Target with { X = command.Target.X + 30 };
        await agent.InvokeAsync(AgentHubMethods.ReportThrow, new ThrowLanded(
            lineup.Id, GrenadeType.Flash, command.Position, command.Angles, command.Technique, landing, [landing]), Cancel);
        await agent.InvokeAsync(AgentHubMethods.ReportThrow, new ThrowLanded(
            lineup.Id, GrenadeType.Smoke, command.Position, command.Angles, command.Technique, landing, [command.Position, landing]), Cancel);

        var attempt = await recorded.Task.WaitAsync(TimeSpan.FromSeconds(5), Cancel);
        Assert.Equal(30, attempt.Distance, 0.01);
        Assert.True(attempt.WithinTolerance);

        // The flash did not count, and the flight path comes back from the database.
        var stored = Assert.Single((await http.GetFromJsonAsync<List<AttemptDto>>($"/api/lineups/{lineup.Id}/attempts", Json, Cancel))!);
        Assert.Equal(2, stored.Path.Count);

        await agent.StopAsync(Cancel);
        await WaitForAsync(async () => (await http.GetFromJsonAsync<PracticeStatus>("/api/practice", Json, Cancel))!.Server.State == ServerState.AgentOffline);
    }

    private static async Task WaitForAsync(Func<Task<bool>> condition)
    {
        for (var i = 0; i < 50; i++)
        {
            if (await condition()) return;
            await Task.Delay(100, Cancel);
        }
        Assert.Fail("The condition was not met in time.");
    }
}
