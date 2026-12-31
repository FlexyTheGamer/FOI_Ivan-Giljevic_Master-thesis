using Microsoft.EntityFrameworkCore;
using UtilityLab.Api.Data;
using UtilityLab.Api.Modules.Lineups;
using UtilityLab.Contracts;

namespace UtilityLab.Api.Modules.Maps;

public sealed record MapSummary(string Id, string Name, string RadarImage, int LineupCount);

public sealed record MapDetail(string Id, string Name, string Version, RadarInfo Radar, IReadOnlyList<TargetDto> Targets);

public sealed record RadarInfo(string Image, int Size, float OriginX, float OriginY, float Scale);

public sealed record TargetDto(Guid Id, string Name, GrenadeType Grenade, RadarPoint Radar, IReadOnlyList<LineupDto> Lineups);

public sealed record LineupDto(
    Guid Id, string Name, Side Side, ThrowTechnique Technique, float Tolerance, string Author, RadarPoint Radar, IReadOnlyList<StepDto> Steps);

public sealed record StepDto(LineupStepKind Kind, string Text, string? ImageUrl);

public static class MapsModule
{
    public static void MapMaps(this IEndpointRouteBuilder api)
    {
        api.MapGet("/maps", ListAsync);
        api.MapGet("/maps/{id}", GetAsync);
    }

    private static async Task<List<MapSummary>> ListAsync(UtilityLabDb db, CancellationToken cancel) =>
        await db.Maps
            .OrderBy(m => m.Name)
            .SelectMany(m => m.Versions.Where(v => v.IsCurrent), (m, v) => new MapSummary(
                m.Id, m.Name, v.RadarImage,
                db.Lineups.Count(l => l.Target!.MapVersionId == v.Id && l.Status == LineupStatus.Visible)))
            .ToListAsync(cancel);

    private static async Task<IResult> GetAsync(string id, UtilityLabDb db, CancellationToken cancel)
    {
        var map = await db.Maps.AsNoTracking().Include(m => m.Versions.Where(v => v.IsCurrent)).FirstOrDefaultAsync(m => m.Id == id, cancel);
        if (map?.Versions.SingleOrDefault() is not { } version) return Results.NotFound();

        var targets = await db.Targets.AsNoTracking()
            .Where(t => t.MapVersionId == version.Id && t.Lineups.Any(l => l.Status == LineupStatus.Visible))
            .Include(t => t.Lineups.Where(l => l.Status == LineupStatus.Visible)).ThenInclude(l => l.Steps)
            .OrderBy(t => t.Name)
            .AsSplitQuery()
            .ToListAsync(cancel);

        return Results.Ok(new MapDetail(
            map.Id, map.Name, version.Label,
            new RadarInfo(version.RadarImage, version.RadarSize, version.OriginX, version.OriginY, version.Scale),
            targets.Select(t => new TargetDto(
                t.Id, t.Name, t.Grenade, version.ToRadar(t.Position),
                t.Lineups.OrderBy(l => l.Name).Select(l => new LineupDto(
                    l.Id, l.Name, l.Side, l.Technique, l.Tolerance, l.Author, version.ToRadar(l.Position),
                    l.Steps.OrderBy(s => s.Order).Select(s => new StepDto(s.Kind, s.Text, s.ImageUrl)).ToList())).ToList())).ToList()));
    }
}
