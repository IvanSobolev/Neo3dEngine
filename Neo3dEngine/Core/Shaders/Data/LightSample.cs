using System.Runtime.CompilerServices;

namespace Neo3dEngine;

/// <summary>
/// One light as seen from a surface point, handed to <see cref="ILightingShader.Direct"/>.
/// Falloff, the cone and shadows are applied by the lighting shader (see <see cref="ShadingMath.Attenuation"/>).
/// </summary>
public readonly ref struct LightSample
{
    public readonly LightType Type;
    /// <summary>Unit vector from the surface point towards the light.</summary>
    public readonly Vector3 Direction;
    /// <summary>Distance from the surface point to the light; +∞ for directional lights.</summary>
    public readonly float Distance;
    /// <summary>Light position (meaningless for directional lights).</summary>
    public readonly Vector3 Position;
    public readonly ColorF Color;
    public readonly float Intensity;
    /// <summary>Unit direction the light shines in (Spot, Directional).</summary>
    public readonly Vector3 SpotDirection;
    /// <summary>Spot: cosine of the outer cone half-angle (light ends here).</summary>
    public readonly float SpotCosOuter;
    /// <summary>Spot: cosine of the inner cone half-angle (full intensity inside).</summary>
    public readonly float SpotCosInner;
    /// <summary>Light size for soft shadows (0 = point).</summary>
    public readonly float Radius;
    public readonly bool CastShadows;

    private readonly LowLevel.CpuRayTracer? _tracer;
    internal readonly Vector3 _shadowOrigin; // internal: the GPU runtime (GpuShaderRuntime) casts shadow rays from it

    internal LightSample(in LightData light, Vector3 direction, float distance,
        LowLevel.CpuRayTracer? tracer, Vector3 shadowOrigin)
    {
        Type = light.Type;
        Direction = direction;
        Distance = distance;
        Position = light.Position;
        Color = light.Color;
        Intensity = light.Intensity;
        SpotDirection = light.Direction;
        SpotCosOuter = light.SpotCosOuter;
        SpotCosInner = light.SpotCosInner;
        Radius = light.Radius;
        CastShadows = light.CastShadows;
        _tracer = tracer;
        _shadowOrigin = shadowOrigin;
    }

    /// <summary>
    /// 1 if nothing blocks the light centre, 0 if the point is in shadow. Casts a shadow ray, so call it
    /// last, after the cheap math. Always 1 when <see cref="CastShadows"/> is off.
    /// For soft shadows sample points around <see cref="Position"/> with <see cref="SurfaceData.Occluded"/>.
    /// </summary>
    public float Visibility()
    {
        if (_tracer is null || !CastShadows) return 1f;
        return _tracer.Occluded(new Ray(_shadowOrigin, Direction), Distance) ? 0f : 1f;
    }
}
