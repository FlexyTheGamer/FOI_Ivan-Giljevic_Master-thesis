namespace UtilityLab.Contracts;

/// <summary>Compares a throw with its lineup. Shared, so the game chat and the web always agree.</summary>
public sealed record ThrowEvaluation(float Distance, bool WithinTolerance, float AngleDifference, float PositionDifference, bool TechniqueMatches)
{
    public static ThrowEvaluation Of(ThrowLanded thrown, WorldPoint position, ViewAngle angles, ThrowTechnique technique, WorldPoint target, float tolerance)
    {
        var distance = thrown.Landing.DistanceTo(target);
        return new ThrowEvaluation(
            distance,
            distance <= tolerance,
            thrown.Angles.DifferenceTo(angles),
            thrown.Position.DistanceTo(position),
            thrown.Technique == technique);
    }
}
