namespace Neo3dEngine;

/// <summary>
/// Renderable geometry. Rendering is split like a GPU ray tracing pipeline:
/// <see cref="Intersect"/> runs for every candidate (camera and shadow rays) and must stay cheap;
/// <see cref="GetSurface"/> and the <see cref="Material"/> run once per pixel, for the closest hit.
/// All members are called concurrently from render threads.
/// </summary>
public interface IDisplays
{
    Material Material { get; }

    /// <summary>
    /// If the ray hits this object closer than <c>hit.Distance</c>, updates <paramref name="hit"/>
    /// (Distance, Object = this, Primitive, Barycentric) and returns true.
    /// </summary>
    bool Intersect(in Ray ray, ref RayHit hit);

    /// <summary>Computes surface attributes for a hit this object reported.</summary>
    SurfaceInput GetSurface(in Ray ray, in RayHit hit);
}
