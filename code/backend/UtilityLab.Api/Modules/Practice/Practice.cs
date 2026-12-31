using UtilityLab.Contracts;

namespace UtilityLab.Api.Modules.Practice;

/// <summary>One run of the practice server.</summary>
public sealed class PracticeSession
{
    public required Guid Id { get; init; }
    public required Guid MapVersionId { get; init; }
    public required DateTimeOffset StartedAt { get; init; }
    public DateTimeOffset? EndedAt { get; set; }
}

public sealed class Attempt
{
    public required Guid Id { get; init; }
    public required Guid SessionId { get; init; }
    public required Guid LineupId { get; init; }
    public required DateTimeOffset ThrownAt { get; init; }
    public required WorldPoint Position { get; init; }
    public required ViewAngle Angles { get; init; }
    public required ThrowTechnique Technique { get; init; }
    public required WorldPoint Landing { get; init; }
    public required float Distance { get; init; }
    public required bool WithinTolerance { get; init; }
    public required float AngleDifference { get; init; }
    public required float PositionDifference { get; init; }
    public required bool TechniqueMatches { get; init; }

    /// <summary>The flight of the grenade, sampled once per tick.</summary>
    public required IReadOnlyList<WorldPoint> Path { get; init; }
}
