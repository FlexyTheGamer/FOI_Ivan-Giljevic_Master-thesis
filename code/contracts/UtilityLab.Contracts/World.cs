namespace UtilityLab.Contracts;

/// <summary>A point in game units.</summary>
public readonly record struct WorldPoint(float X, float Y, float Z)
{
    public float DistanceTo(WorldPoint other) =>
        MathF.Sqrt(MathF.Pow(X - other.X, 2) + MathF.Pow(Y - other.Y, 2) + MathF.Pow(Z - other.Z, 2));
}

/// <summary>Where a player looks, in degrees. A negative pitch looks up.</summary>
public readonly record struct ViewAngle(float Pitch, float Yaw)
{
    /// <summary>The larger of the pitch and yaw differences, taking the 180/-180 yaw seam into account.</summary>
    public float DifferenceTo(ViewAngle other)
    {
        var yaw = MathF.Abs(Yaw - other.Yaw) % 360;
        return MathF.Max(MathF.Abs(Pitch - other.Pitch), MathF.Min(yaw, 360 - yaw));
    }
}

public enum GrenadeType { Smoke, Flash, HighExplosive, Molotov }

public enum ThrowTechnique { Standing, JumpThrow, CrouchThrow, RunThrow }
