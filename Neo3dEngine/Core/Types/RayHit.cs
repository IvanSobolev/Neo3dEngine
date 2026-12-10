namespace Neo3dEngine;

/// <summary>
/// Closest-hit record filled during traversal. <see cref="Distance"/> doubles as the
/// current maximum: an object only reports a hit closer than it.
/// Only cheap data lives here; full surface attributes are computed later by
/// <see cref="IDisplays.GetSurface"/> for the winning hit.
/// </summary>
public struct RayHit
{
    public float Distance;
    public IDisplays? Object;
    /// <summary>Object-specific primitive index (triangle index for meshes).</summary>
    public int Primitive;
    public Vector2 Barycentric;

    public readonly bool IsHit => Object is not null;

    public static RayHit None(float maxDistance = float.PositiveInfinity) => new() { Distance = maxDistance };
}
