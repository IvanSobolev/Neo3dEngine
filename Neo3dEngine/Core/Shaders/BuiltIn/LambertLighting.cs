using static Neo3dEngine.ShaderMath;

namespace Neo3dEngine;

/// <summary>
/// Default lighting: Lambert diffuse, light falloff/cones from <see cref="ShadingMath.Attenuation"/>, hard shadows.
/// Ignores reflectivity/transmission hints: no secondary rays.
/// </summary>
public struct LambertLighting : ILightingShader
{
    /// <summary>Light that reaches every surface regardless of scene lights.</summary>
    public ColorF AmbientColor;

    public readonly ColorF Ambient(in SurfaceData surface)
        => surface.Emission + surface.Albedo * AmbientColor * surface.Occlusion;

    public readonly ColorF Direct(in SurfaceData surface, in LightSample light)
    {
        float nDotL = Dot(surface.Normal, light.Direction);
        if (nDotL <= 0f) return ColorF.Black;

        float attenuation = ShadingMath.Attenuation(in light);
        if (attenuation <= 0f) return ColorF.Black;

        // Shadow ray last: it is by far the most expensive part.
        return surface.Albedo * light.Color * (nDotL * attenuation * light.Visibility());
    }
}
