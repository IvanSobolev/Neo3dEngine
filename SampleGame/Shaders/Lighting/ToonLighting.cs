using Neo3dEngine;
using static Neo3dEngine.ShaderMath;
using static Neo3dEngine.ShadingMath;

namespace SampleGame.Shaders;

/// <summary>
/// Cartoon look: light quantized into bands, hard highlight, rim light and dark outlines.
/// Same scene, same materials — only the lighting shader changes.
/// </summary>
public struct ToonLighting() : ILightingShader
{
    public int Bands = 3;
    public ColorF AmbientColor = new(0.08f);
    public ColorF RimColor = new(0.35f, 0.45f, 0.6f);
    public float OutlineWidth = 0.22f;

    public readonly ColorF Ambient(in SurfaceData surface)
    {
        float facing = -Dot(surface.RayDirection, surface.Normal);
        if (IsOutline(in surface, facing)) return ColorF.Black;

        float rim = SmoothStep(0.55f, 0.35f, facing);
        return surface.Emission + surface.Albedo * AmbientColor * surface.Occlusion + RimColor * (rim * 0.5f);
    }

    public readonly ColorF Direct(in SurfaceData surface, in LightSample light)
    {
        float facing = -Dot(surface.RayDirection, surface.Normal);
        if (IsOutline(in surface, facing)) return ColorF.Black;

        float nDotL = Dot(surface.Normal, light.Direction);
        if (nDotL <= 0f) return ColorF.Black;

        float energy = nDotL * Attenuation(in light) * light.Visibility();
        float band = Floor(Saturate(energy * 1.5f) * Bands + 0.5f) / Bands;   // quantize

        float highlight = Step(0.92f, BlinnPhong(surface.Normal, light.Direction, surface.RayDirection, 32f)) * Step(0.05f, energy);
        return light.Color * (surface.Albedo * band + new ColorF(highlight * 0.6f));
    }

    /// <summary>
    /// Silhouette: the surface is seen nearly edge-on. Floors (normal close to vertical) are skipped,
    /// otherwise the far floor at the horizon would turn into one big outline.
    /// </summary>
    private readonly bool IsOutline(in SurfaceData surface, float facing)
        => facing < OutlineWidth && Abs(surface.Normal.Y) < 0.9f;
}
