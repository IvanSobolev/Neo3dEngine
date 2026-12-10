namespace Neo3dEngine;

/// <summary>
/// Renderable geometry. Rendering is split like a GPU ray tracing pipeline:
/// <see cref="Intersect"/> runs for every candidate (camera and shadow rays) and must stay cheap;
/// <see cref="GetSurface"/> and the <see cref="Material"/> run once per pixel, for the closest hit.
/// All members except <see cref="Bounds"/> are called concurrently from render threads.
/// </summary>
public interface IDisplays
{
    Material Material { get; }

    /// <summary>
    /// World-space box around the object, read on the game thread once per frame to build the scene BVH.
    /// Objects without finite bounds (the default) are tested against every ray.
    /// </summary>
    Aabb Bounds => Aabb.Infinite;

    /// <summary>
    /// If the ray hits this object closer than <c>hit.Distance</c>, updates <paramref name="hit"/>
    /// (Distance, Object = this, Primitive, Barycentric) and returns true.
    /// </summary>
    bool Intersect(in Ray ray, ref RayHit hit);

    /// <summary>Computes surface attributes for a hit this object reported.</summary>
    SurfaceInput GetSurface(in Ray ray, in RayHit hit);
}
