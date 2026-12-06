using Neo3dEngine;
using static Neo3dEngine.ShaderMath;

namespace SampleGame.Shaders;

/// <summary>Animated rainbow bands moving along the world Y axis.</summary>
public struct RainbowShader() : ISurfaceShader
{
    public float Frequency = 1.5f;
    public float Speed = 0.4f;

    public readonly void Surface(in SurfaceInput input, ref SurfaceData surface)
    {
        float hue = Fract((input.Position.Y + input.Position.X * 0.5f) * Frequency + input.Time * Speed);
        surface.Albedo = Hue(hue);
    }

    /// <summary>Fully saturated color for hue 0..1.</summary>
    public static ColorF Hue(float h)
    {
        float r = Saturate(Abs(h * 6f - 3f) - 1f);
        float g = Saturate(2f - Abs(h * 6f - 2f));
        float b = Saturate(2f - Abs(h * 6f - 4f));
        return new ColorF(r, g, b);
    }
}
