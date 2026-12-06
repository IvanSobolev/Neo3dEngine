using static Neo3dEngine.ShaderMath;

namespace Neo3dEngine;

/// <summary>
/// Default lighting: Lambert diffuse with <c>1 / (d² + 1)</c> falloff and hard shadows.
/// </summary>
public struct LambertLighting : ILightingShader
{
    /// <summary>Light that reaches every surface regardless of scene lights.</summary>
    public ColorF AmbientColor;

    public readonly ColorF Ambient(in SurfaceData surface)
        => surface.Emission + surface.Albedo * AmbientColor;

    public readonly ColorF Direct(in SurfaceData surface, in LightSample light)
    {
        float nDotL = Dot(surface.Normal, light.Direction);
        if (nDotL <= 0f) return ColorF.Black;

        float attenuation = light.Intensity / (light.Distance * light.Distance + 1f);
        // Shadow ray last: it is by far the most expensive part.
        return surface.Albedo * light.Color * (nDotL * attenuation * light.Visibility());
    }
}
