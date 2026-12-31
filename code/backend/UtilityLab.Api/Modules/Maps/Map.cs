using UtilityLab.Contracts;

namespace UtilityLab.Api.Modules.Maps;

public sealed class Map
{
    /// <summary>The name the game uses, for example de_mirage.</summary>
    public required string Id { get; init; }
    public required string Name { get; set; }
    public List<MapVersion> Versions { get; } = [];
}

/// <summary>Maps get reworked, so lineups belong to a version of a map rather than to the map.</summary>
public sealed class MapVersion
{
    public required Guid Id { get; init; }
    public required string MapId { get; init; }
    public required string Label { get; set; }
    public bool IsCurrent { get; set; }
    public required string RadarImage { get; set; }
    public required int RadarSize { get; set; }

    /// <summary>World coordinates of the top left corner of the radar image.</summary>
    public required float OriginX { get; set; }
    public required float OriginY { get; set; }

    /// <summary>Game units per pixel.</summary>
    public required float Scale { get; set; }
}

public sealed record RadarPoint(float X, float Y);

public static class RadarProjection
{
    /// <summary>Converts a world position to a pixel on the radar image. The world Y axis points up, the image one down.</summary>
    public static RadarPoint ToRadar(this MapVersion version, WorldPoint point) =>
        new((point.X - version.OriginX) / version.Scale, (version.OriginY - point.Y) / version.Scale);
}
