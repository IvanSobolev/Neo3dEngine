using System.Runtime.CompilerServices;

namespace Neo3dEngine;

/// <summary>
/// Output of a surface shader and input of the lighting shader. The engine pre-fills it with defaults
/// (white albedo, geometric normal, nothing else), so a surface shader only writes what it changes.
/// The material hints (Reflectivity, Roughness, Transmission, Ior, Metallic, Occlusion) mean nothing to the engine:
/// the lighting shader decides how to use them.
/// It also carries the ray-tracing intrinsics (<see cref="TraceRay"/>, <see cref="Occluded"/>).
/// </summary>
public struct SurfaceData
{
    public Vector3 Position;
    /// <summary>Shading normal (unit length). Shaders may perturb it.</summary>
    public Vector3 Normal;
    public Vector3 RayDirection;
    public Vector2 UV;

    /// <summary>Base color reflected by the surface.</summary>
    public ColorF Albedo;
    /// <summary>Light emitted by the surface itself, independent of scene lights.</summary>
    public ColorF Emission;
    /// <summary>How mirror-like the surface is, 0..1.</summary>
    public float Reflectivity;
    /// <summary>Surface roughness 0 (polished) .. 1 (rough): blurs reflections in lighting shaders that support it.</summary>
    public float Roughness;
    /// <summary>How much light passes through (glass), 0..1.</summary>
    public float Transmission;
    /// <summary>Index of refraction for transmissive surfaces (glass ≈ 1.5, water ≈ 1.33).</summary>
    public float Ior;
    /// <summary>0 = dielectric (plastic, stone), 1 = metal: no diffuse light, reflections tinted by <see cref="Albedo"/>.</summary>
    public float Metallic;
    /// <summary>Ambient occlusion baked into the material, 0 (fully occluded) .. 1 (open). Scales ambient light.</summary>
    public float Occlusion;

    /// <summary>Scene time in seconds.</summary>
    public readonly float Time;
    /// <summary>Random seed for this hit (per pixel, frame and bounce).</summary>
    public readonly uint Seed;
    /// <summary>Bounce depth: 0 for camera rays, +1 for every <see cref="TraceRay"/>. Use it to cut work on deep bounces.</summary>
    public readonly int Depth;

    private readonly LowLevel.CpuRayTracer? _tracer;
    internal readonly Vector3 _geometricNormal; // internal: the GPU runtime (GpuShaderRuntime) offsets rays with it

    internal SurfaceData(in SurfaceInput input, LowLevel.CpuRayTracer? tracer, int depth)
    {
        Position = input.Position;
        Normal = input.Normal;
        RayDirection = input.RayDirection;
        UV = input.UV;
        Albedo = ColorF.White;
        Emission = ColorF.Black;
        Reflectivity = 0f;
        Roughness = 0f;
        Transmission = 0f;
        Ior = 1.5f;
        Metallic = 0f;
        Occlusion = 1f;
        Time = input.Time;
        Seed = input.Seed;
        Depth = depth;
        _tracer = tracer;
        _geometricNormal = input.GeometricNormal;
    }

    /// <summary>
    /// Intrinsic (GLSL: <c>traceRayEXT</c> with a radiance payload): traces a secondary ray from this
    /// surface point. On a hit the result carries the fully shaded color (surface + lighting shaders run
    /// again) and the distance; on a miss, the background color. Past <see cref="Scene.MaxBounces"/>: black miss.
    /// Expensive: one more shaded pixel per call.
    /// </summary>
    public readonly TraceResult TraceRay(Vector3 direction, float maxDistance = float.PositiveInfinity)
    {
        if (_tracer is null) return new TraceResult(false, float.PositiveInfinity, ColorF.Black);
        Ray ray = OffsetRay(direction);
        return _tracer.TraceRadiance(in ray, maxDistance, Depth + 1, ChildSeed(direction));
    }

    /// <summary>Shortcut for <c>TraceRay(direction).Color</c>.</summary>
    public readonly ColorF Trace(Vector3 direction) => TraceRay(direction).Color;

    /// <summary>
    /// Intrinsic (GLSL: <c>traceRayEXT</c> with terminate-on-first-hit): true if any geometry lies along
    /// <paramref name="direction"/> closer than <paramref name="maxDistance"/>. No shaders run, so it is
    /// much cheaper than <see cref="TraceRay"/>. Use for soft shadows and ambient occlusion.
    /// </summary>
    public readonly bool Occluded(Vector3 direction, float maxDistance)
    {
        if (_tracer is null) return false;
        Ray ray = OffsetRay(direction);
        return _tracer.Occluded(in ray, maxDistance);
    }

    /// <summary>Random number in [0, 1) for sample <paramref name="index"/> of this hit.</summary>
    public readonly float Random(int index) => ShaderMath.Random01(Seed, index);

    /// <summary>
    /// Starts a ray slightly off the surface, on the side the new ray leaves through. Uses the geometric
    /// normal: a perturbed shading normal (normal maps, smooth normals) would cause self-hits.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private readonly Ray OffsetRay(Vector3 direction)
    {
        float side = _geometricNormal * direction >= 0f ? 1f : -1f;
        return new Ray(Position + _geometricNormal * (LowLevel.CpuRayTracer.SurfaceBias * side), direction);
    }

    internal readonly uint ChildSeed(Vector3 direction)
        => ShaderMath.Hash(Seed ^ ShaderMath.Hash(ShaderMath.FloatBits(direction.X) + (uint)Depth)
                                ^ ShaderMath.FloatBits(direction.Z));
}
