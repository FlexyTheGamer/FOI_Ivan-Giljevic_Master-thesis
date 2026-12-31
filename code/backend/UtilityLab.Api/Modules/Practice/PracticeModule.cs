using Microsoft.EntityFrameworkCore;
using UtilityLab.Api.Data;

namespace UtilityLab.Api.Modules.Practice;

public sealed record StartServerRequest(string MapId);

public static class PracticeModule
{
    public static void MapPractice(this IEndpointRouteBuilder api)
    {
        api.MapGet("/practice", (PracticeService practice) => practice.Status);

        api.MapPost("/practice/server/start", async (StartServerRequest request, PracticeService practice, CancellationToken cancel) =>
            ToResult(await practice.StartServerAsync(request.MapId, cancel)));

        api.MapPost("/practice/server/stop", async (PracticeService practice) => ToResult(await practice.StopServerAsync()));

        api.MapPost("/practice/lineups/{id:guid}", async (Guid id, PracticeService practice, CancellationToken cancel) =>
            ToResult(await practice.LoadLineupAsync(id, cancel)));

        api.MapPost("/practice/clear", async (PracticeService practice) => ToResult(await practice.ClearUtilityAsync()));

        api.MapGet("/lineups/{id:guid}/attempts", RecentAttemptsAsync);
    }

    private static async Task<IResult> RecentAttemptsAsync(Guid id, UtilityLabDb db, CancellationToken cancel)
    {
        var version = await db.Lineups.Where(l => l.Id == id)
            .Join(db.MapVersions, l => l.Target!.MapVersionId, v => v.Id, (_, v) => v)
            .AsNoTracking().FirstOrDefaultAsync(cancel);
        if (version is null) return Results.NotFound();

        var attempts = await db.Attempts.AsNoTracking().Where(a => a.LineupId == id)
            .OrderByDescending(a => a.ThrownAt).Take(10).ToListAsync(cancel);
        return Results.Ok(attempts.Select(a => PracticeService.ToDto(a, version)));
    }

    private static IResult ToResult(PracticeResult result) => result switch
    {
        PracticeResult.Ok => Results.Accepted(),
        PracticeResult.NotFound => Results.Problem("Not found.", statusCode: StatusCodes.Status404NotFound),
        PracticeResult.AgentOffline => Results.Problem("The UtilityLab agent is not running on your computer.", statusCode: StatusCodes.Status409Conflict),
        _ => Results.Problem("The practice server is not running on this map.", statusCode: StatusCodes.Status409Conflict),
    };
}
