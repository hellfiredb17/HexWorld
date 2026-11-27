namespace HawkNet.CoreUx.Client.World;

public enum WorldMovementPathScope
{
    LocalPlayer,
    AllMovingEntities
}

/// <summary>Describes the points, current target, and destination to draw for one entity.</summary>
public sealed record WorldMovementPathOverlay(
    WorldEntityViewModel Entity,
    IReadOnlyList<WorldPoint> Points,
    WorldPoint CurrentTarget,
    WorldPoint Destination);
