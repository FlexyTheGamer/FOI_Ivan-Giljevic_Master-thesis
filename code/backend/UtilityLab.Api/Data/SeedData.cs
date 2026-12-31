using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using UtilityLab.Api.Modules.Lineups;
using UtilityLab.Api.Modules.Maps;
using UtilityLab.Contracts;

namespace UtilityLab.Api.Data;

/// <summary>Adds the maps from the Seed folder that are not in the database yet. Existing maps are left alone.</summary>
public static class SeedData
{
    private sealed record SeedStep(LineupStepKind Kind, string Text);

    private sealed record SeedLineup(
        Guid Id, string Name, Side Side, WorldPoint Position, ViewAngle Angles, ThrowTechnique Technique, float Tolerance, string Author, SeedStep[] Steps);

    private sealed record SeedTarget(Guid Id, string Name, GrenadeType Grenade, WorldPoint Position, SeedLineup[] Lineups);

    private sealed record SeedMap(
        string Id, string Name, Guid VersionId, string VersionLabel, string RadarImage, int RadarSize, float OriginX, float OriginY, float Scale, SeedTarget[] Targets);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    public static async Task ApplyAsync(UtilityLabDb db, CancellationToken cancel = default)
    {
        var assembly = typeof(SeedData).Assembly;
        foreach (var name in assembly.GetManifestResourceNames().Where(n => n.EndsWith(".json", StringComparison.Ordinal)))
        {
            await using var stream = assembly.GetManifestResourceStream(name)!;
            var map = await JsonSerializer.DeserializeAsync<SeedMap>(stream, Json, cancel) ?? throw new InvalidOperationException($"{name} is empty.");
            if (await db.Maps.AnyAsync(m => m.Id == map.Id, cancel)) continue;

            Add(db, map);
        }
        await db.SaveChangesAsync(cancel);
    }

    private static void Add(UtilityLabDb db, SeedMap seed)
    {
        var map = new Map { Id = seed.Id, Name = seed.Name };
        map.Versions.Add(new MapVersion
        {
            Id = seed.VersionId, MapId = seed.Id, Label = seed.VersionLabel, IsCurrent = true,
            RadarImage = seed.RadarImage, RadarSize = seed.RadarSize, OriginX = seed.OriginX, OriginY = seed.OriginY, Scale = seed.Scale,
        });
        db.Add(map);

        foreach (var t in seed.Targets)
        {
            var target = new Target { Id = t.Id, MapVersionId = seed.VersionId, Name = t.Name, Grenade = t.Grenade, Position = t.Position };
            foreach (var l in t.Lineups)
            {
                var lineup = new Lineup
                {
                    Id = l.Id, TargetId = t.Id, Name = l.Name, Side = l.Side, Position = l.Position, Angles = l.Angles,
                    Technique = l.Technique, Tolerance = l.Tolerance, Author = l.Author,
                };
                lineup.Steps.AddRange(l.Steps.Select((s, i) => new LineupStep
                {
                    Id = Guid.CreateVersion7(), LineupId = l.Id, Order = i + 1, Kind = s.Kind, Text = s.Text,
                }));
                target.Lineups.Add(lineup);
            }
            db.Add(target);
        }
    }
}
