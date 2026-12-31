using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using UtilityLab.Api.Data;
using UtilityLab.Api.Modules.Lineups;
using UtilityLab.Api.Modules.Maps;
using UtilityLab.Contracts;

namespace UtilityLab.Api.Modules.Practice;

/// <param name="ActiveLineupId">The lineup the player was last placed on.</param>
public sealed record PracticeStatus(ServerStatus Server, Guid? ActiveLineupId);

public sealed record AttemptDto(
    Guid Id, Guid LineupId, DateTimeOffset ThrownAt, float Distance, bool WithinTolerance,
    float AngleDifference, float PositionDifference, ThrowTechnique Technique, bool TechniqueMatches,
    RadarPoint Landing, IReadOnlyList<RadarPoint> Path);

public enum PracticeResult { Ok, NotFound, AgentOffline, ServerNotRunning }

/// <summary>
/// Holds the live state of the practice server and connects browsers with the agent.
/// Phase 1 supports one agent; the newest connection wins.
/// </summary>
public sealed class PracticeService(
    IHubContext<AgentHub, IAgentClient> agents,
    IHubContext<PracticeHub, IPracticeClient> browsers,
    IServiceScopeFactory scopes,
    TimeProvider time,
    ILogger<PracticeService> logger)
{
    private static readonly ServerStatus Offline = new(ServerState.AgentOffline);

    private readonly SemaphoreSlim _gate = new(1, 1);
    private string? _agent;
    private Guid? _session;
    private volatile PracticeStatus _status = new(Offline, null);

    public PracticeStatus Status => _status;

    // ---- commands from the browser -------------------------------------------------------------

    public async Task<PracticeResult> StartServerAsync(string mapId, CancellationToken cancel)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<UtilityLabDb>();
        if (!await db.Maps.AnyAsync(m => m.Id == mapId, cancel)) return PracticeResult.NotFound;
        if (_agent is not { } agent) return PracticeResult.AgentOffline;

        await agents.Clients.Client(agent).StartServer(mapId);
        return PracticeResult.Ok;
    }

    public async Task<PracticeResult> StopServerAsync()
    {
        if (_agent is not { } agent) return PracticeResult.AgentOffline;
        await agents.Clients.Client(agent).StopServer();
        return PracticeResult.Ok;
    }

    public async Task<PracticeResult> LoadLineupAsync(Guid lineupId, CancellationToken cancel)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<UtilityLabDb>();
        var lineup = await db.Lineups.AsNoTracking().Include(l => l.Target)
            .FirstOrDefaultAsync(l => l.Id == lineupId && l.Status == LineupStatus.Visible, cancel);
        if (lineup?.Target is not { } target) return PracticeResult.NotFound;

        var mapId = await db.MapVersions.Where(v => v.Id == target.MapVersionId).Select(v => v.MapId).SingleAsync(cancel);
        if (_agent is not { } agent) return PracticeResult.AgentOffline;
        if (_status.Server.State != ServerState.Running || _status.Server.Map != mapId) return PracticeResult.ServerNotRunning;

        // Set first, because a refusal from the plugin may arrive before this method ends.
        await ChangeAsync(status => status with { ActiveLineupId = lineup.Id });
        await agents.Clients.Client(agent).LoadLineup(new LoadLineup(
            lineup.Id, lineup.Name, lineup.Position, lineup.Angles, target.Grenade, lineup.Technique, target.Position, lineup.Tolerance));
        return PracticeResult.Ok;
    }

    public async Task<PracticeResult> ClearUtilityAsync()
    {
        if (_agent is not { } agent) return PracticeResult.AgentOffline;
        if (_status.Server.State != ServerState.Running) return PracticeResult.ServerNotRunning;
        await agents.Clients.Client(agent).ClearUtility();
        return PracticeResult.Ok;
    }

    // ---- reports from the agent ----------------------------------------------------------------

    public Task AgentConnectedAsync(string connection)
    {
        logger.LogInformation("Agent connected.");
        _agent = connection;
        return Task.CompletedTask; // The agent reports its status right after connecting.
    }

    public async Task AgentDisconnectedAsync(string connection)
    {
        if (_agent != connection) return;
        logger.LogInformation("Agent disconnected.");
        _agent = null;
        // The session stays open: the game server keeps running and the agent reconnects by itself.
        await ChangeAsync(_ => new PracticeStatus(Offline, null));
    }

    public async Task StatusReportedAsync(string connection, ServerStatus server)
    {
        if (_agent != connection) return;
        await UpdateSessionAsync(server);
        // A message on a running server means that the last command was refused.
        var keepLineup = server is { State: ServerState.Running, Message: null };
        await ChangeAsync(status => new PracticeStatus(server, keepLineup ? status.ActiveLineupId : null));
    }

    public async Task ThrowReportedAsync(string connection, ThrowLanded thrown)
    {
        if (_agent != connection || thrown.LineupId is not { } lineupId || _session is not { } session) return;

        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<UtilityLabDb>();
        var lineup = await db.Lineups.AsNoTracking().Include(l => l.Target).FirstOrDefaultAsync(l => l.Id == lineupId);
        // Any other grenade thrown while a lineup is loaded says nothing about that lineup.
        if (lineup?.Target is not { } target || target.Grenade != thrown.Grenade) return;

        var evaluation = ThrowEvaluation.Of(thrown, lineup.Position, lineup.Angles, lineup.Technique, target.Position, lineup.Tolerance);
        var attempt = new Attempt
        {
            Id = Guid.CreateVersion7(), SessionId = session, LineupId = lineupId, ThrownAt = time.GetUtcNow(),
            Position = thrown.Position, Angles = thrown.Angles, Technique = thrown.Technique, Landing = thrown.Landing,
            Distance = evaluation.Distance, WithinTolerance = evaluation.WithinTolerance,
            AngleDifference = evaluation.AngleDifference, PositionDifference = evaluation.PositionDifference,
            TechniqueMatches = evaluation.TechniqueMatches, Path = thrown.Path,
        };
        db.Add(attempt);
        await db.SaveChangesAsync();

        var version = await db.MapVersions.AsNoTracking().SingleAsync(v => v.Id == target.MapVersionId);
        await browsers.Clients.All.AttemptRecorded(ToDto(attempt, version));
    }

    public static AttemptDto ToDto(Attempt attempt, MapVersion version) => new(
        attempt.Id, attempt.LineupId, attempt.ThrownAt, attempt.Distance, attempt.WithinTolerance,
        attempt.AngleDifference, attempt.PositionDifference, attempt.Technique, attempt.TechniqueMatches,
        version.ToRadar(attempt.Landing), attempt.Path.Select(version.ToRadar).ToList());

    private async Task UpdateSessionAsync(ServerStatus server)
    {
        await _gate.WaitAsync();
        try
        {
            if (server.State == ServerState.Running && _session is null && server.Map is { } mapId)
            {
                await using var scope = scopes.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<UtilityLabDb>();
                var version = await db.MapVersions.AsNoTracking().FirstOrDefaultAsync(v => v.MapId == mapId && v.IsCurrent);
                if (version is null) return;

                var session = new PracticeSession { Id = Guid.CreateVersion7(), MapVersionId = version.Id, StartedAt = time.GetUtcNow() };
                db.Add(session);
                await db.SaveChangesAsync();
                _session = session.Id;
            }
            else if (server.State is ServerState.Stopped or ServerState.Failed or ServerState.Starting && _session is { } ended)
            {
                await using var scope = scopes.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<UtilityLabDb>();
                await db.Sessions.Where(s => s.Id == ended).ExecuteUpdateAsync(s => s.SetProperty(x => x.EndedAt, time.GetUtcNow()));
                _session = null;
            }
        }
        finally { _gate.Release(); }
    }

    private async Task ChangeAsync(Func<PracticeStatus, PracticeStatus> change)
    {
        await _gate.WaitAsync();
        try
        {
            _status = change(_status);
            await browsers.Clients.All.StatusChanged(_status);
        }
        finally { _gate.Release(); }
    }
}
