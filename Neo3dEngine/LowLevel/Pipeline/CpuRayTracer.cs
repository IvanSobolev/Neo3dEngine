using System.Runtime.InteropServices;

namespace Neo3dEngine.LowLevel;

/// <summary>
/// CPU implementation of the per-pixel pipeline, mirroring GPU ray tracing stages:
/// raygen (camera ray) → traversal (closest hit) → closest-hit (surface shader, then the
/// lighting shader once for ambient and once per light) → miss (black).
/// This is the only backend-specific part: all appearance math lives in shaders.
/// </summary>
internal sealed class CpuRayTracer(Scene scene)
{
    /// <summary>Offset of secondary/shadow ray origins from the surface, to avoid self-hits.</summary>
    internal const float SurfaceBias = 0.01f;

    /// <summary>Secondary rays (<see cref="SurfaceData.Trace"/>) deeper than this return black.</summary>
    public const int MaxBounces = 3;

    public ColorF RenderPixel(Vector2 uv)
    {
        Ray ray = scene.MainCamera.GetRayForUv(uv);
        return Shade(in ray, 0);
    }

    /// <summary>Full closest-hit pipeline for one ray. Re-entered by shaders through <see cref="SurfaceData.Trace"/>.</summary>
    internal ColorF Shade(in Ray ray, int depth)
    {
        if (depth > MaxBounces) return ColorF.Black;

        RayHit hit = RayHit.None();
        if (!TraceClosest(ray, ref hit)) return ColorF.Black;

        IDisplays target = hit.Object!;
        SurfaceInput input = target.GetSurface(in ray, in hit);

        var surface = new SurfaceData(in input, this, depth);
        target.Material.Evaluate(in input, ref surface);

        LightingModel lighting = scene.Lighting;
        ColorF color = lighting.Ambient(in surface);

        Vector3 shadowOrigin = input.Position + input.Normal * SurfaceBias;
        foreach (Light light in CollectionsMarshal.AsSpan(scene.LightList))
        {
            Vector3 toLight = light.Position - surface.Position;
            float distance = toLight.Length();
            if (distance <= 0f) continue;

            var sample = new LightSample(toLight / distance, distance, light.Color, light.Intensity,
                light.CastShadows ? this : null, shadowOrigin);
            color += lighting.Direct(in surface, in sample);
        }

        return color;
    }

    public bool TraceClosest(in Ray ray, ref RayHit hit)
    {
        bool found = false;
        foreach (IDisplays display in CollectionsMarshal.AsSpan(scene.DisplayList))
        {
            found |= display.Intersect(in ray, ref hit);
        }
        return found;
    }

    /// <summary>Any-hit query: stops at the first object closer than <paramref name="maxDistance"/>.</summary>
    public bool Occluded(in Ray ray, float maxDistance)
    {
        foreach (IDisplays display in CollectionsMarshal.AsSpan(scene.DisplayList))
        {
            RayHit hit = RayHit.None(maxDistance);
            if (display.Intersect(in ray, ref hit)) return true;
        }
        return false;
    }
}
