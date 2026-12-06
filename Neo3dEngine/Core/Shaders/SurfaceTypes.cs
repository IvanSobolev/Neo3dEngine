namespace Neo3dEngine;

/// <summary>
/// What the engine knows about a ray hit, handed to <see cref="ISurfaceShader.Surface"/>.
/// Computed once per pixel, for the closest hit only.
/// </summary>
public readonly struct SurfaceInput(Vector3 position, Vector3 normal, Vector2 uv, Vector3 rayDirection)
{
    /// <summary>World-space hit position.</summary>
    public readonly Vector3 Position = position;
    /// <summary>World-space unit geometric normal.</summary>
    public readonly Vector3 Normal = normal;
    /// <summary>Surface coordinates: barycentric (u, v) on meshes, spherical mapping on spheres.</summary>
    public readonly Vector2 UV = uv;
    /// <summary>Unit direction of the ray that hit the surface (from the eye towards the surface).</summary>
    public readonly Vector3 RayDirection = rayDirection;
}

/// <summary>
/// Output of a surface shader and input of the lighting shader.
/// The engine pre-fills it with defaults (white albedo, geometric normal, no emission),
/// so a surface shader only writes what it changes.
/// </summary>
public struct SurfaceData
{
    public Vector3 Position;
    /// <summary>Shading normal (unit length). Shaders may perturb it.</summary>
    public Vector3 Normal;
    public Vector3 RayDirection;
    /// <summary>Base color reflected by the surface.</summary>
    public ColorF Albedo;
    /// <summary>Light emitted by the surface itself, independent of scene lights.</summary>
    public ColorF Emission;
    /// <summary>How mirror-like the surface is, 0..1. Interpreted by the lighting shader (0 by default).</summary>
    public float Reflectivity;

    private readonly LowLevel.CpuRayTracer? _tracer;
    private readonly int _depth;

    internal SurfaceData(in SurfaceInput input, LowLevel.CpuRayTracer? tracer, int depth)
    {
        Position = input.Position;
        Normal = input.Normal;
        RayDirection = input.RayDirection;
        Albedo = ColorF.White;
        Emission = ColorF.Black;
        Reflectivity = 0f;
        _tracer = tracer;
        _depth = depth;
    }

    /// <summary>
    /// Shader intrinsic (GLSL: <c>traceRayEXT</c>): traces a secondary ray from this surface point
    /// and returns the fully shaded color of what it hits (black on a miss or past the bounce limit).
    /// Expensive: one more full pixel of work per call.
    /// </summary>
    public readonly ColorF Trace(Vector3 direction)
    {
        if (_tracer is null) return ColorF.Black;

        // Start slightly off the surface, on the side the new ray leaves through.
        float side = Normal * direction >= 0f ? 1f : -1f;
        var ray = new Ray(Position + Normal * (LowLevel.CpuRayTracer.SurfaceBias * side), direction);
        return _tracer.Shade(in ray, _depth + 1);
    }
}

/// <summary>
/// One light as seen from a surface point, handed to <see cref="ILightingShader.Direct"/>.
/// Falloff and the angle term are computed by the lighting shader, not here.
/// </summary>
public readonly ref struct LightSample
{
    /// <summary>Unit vector from the surface point towards the light.</summary>
    public readonly Vector3 Direction;
    /// <summary>Distance from the surface point to the light.</summary>
    public readonly float Distance;
    public readonly ColorF Color;
    public readonly float Intensity;

    private readonly LowLevel.CpuRayTracer? _tracer;
    private readonly Vector3 _shadowOrigin;

    internal LightSample(Vector3 direction, float distance, ColorF color, float intensity,
        LowLevel.CpuRayTracer? tracer, Vector3 shadowOrigin)
    {
        Direction = direction;
        Distance = distance;
        Color = color;
        Intensity = intensity;
        _tracer = tracer;
        _shadowOrigin = shadowOrigin;
    }

    /// <summary>
    /// 1 if nothing blocks the light, 0 if the point is in shadow. Casts a shadow ray,
    /// so call it only when the light actually contributes (after the cheap math).
    /// Always 1 for lights with <see cref="Light.CastShadows"/> off.
    /// </summary>
    public float Visibility()
    {
        if (_tracer is null) return 1f;
        return _tracer.Occluded(new Ray(_shadowOrigin, Direction), Distance) ? 0f : 1f;
    }
}
