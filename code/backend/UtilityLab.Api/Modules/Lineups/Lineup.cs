using UtilityLab.Contracts;

namespace UtilityLab.Api.Modules.Lineups;

/// <summary>A place where a grenade should take effect.</summary>
public sealed class Target
{
    public required Guid Id { get; init; }
    public required Guid MapVersionId { get; init; }
    public required string Name { get; set; }
    public required GrenadeType Grenade { get; init; }
    public required WorldPoint Position { get; set; }
    public List<Lineup> Lineups { get; } = [];
}

public enum LineupStatus { Visible, Hidden }

public enum Side { Any, Terrorist, CounterTerrorist }

/// <summary>One way of throwing a grenade at a target.</summary>
public sealed class Lineup
{
    public required Guid Id { get; init; }
    public required Guid TargetId { get; init; }
    public Target? Target { get; init; }
    public required string Name { get; set; }
    public required Side Side { get; set; }
    public required WorldPoint Position { get; set; }
    public required ViewAngle Angles { get; set; }
    public required ThrowTechnique Technique { get; set; }

    /// <summary>The largest accepted distance between the landing and the target, in game units.</summary>
    public required float Tolerance { get; set; }
    public LineupStatus Status { get; set; } = LineupStatus.Visible;

    /// <summary>User accounts arrive in phase 2; until then this is a plain name.</summary>
    public required string Author { get; set; }
    public List<LineupStep> Steps { get; } = [];
}

public enum LineupStepKind { Position, Aim, Throw }

public sealed class LineupStep
{
    public required Guid Id { get; init; }
    public required Guid LineupId { get; init; }
    public required int Order { get; set; }
    public required LineupStepKind Kind { get; set; }
    public required string Text { get; set; }
    public string? ImageUrl { get; set; }
}
