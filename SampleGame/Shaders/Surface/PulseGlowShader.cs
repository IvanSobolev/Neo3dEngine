using Neo3dEngine;
using static Neo3dEngine.ShaderMath;

namespace SampleGame.Shaders;

/// <summary>Self-lit material whose glow pulses over time.</summary>
public struct PulseGlowShader(ColorF color, float speed = 2f) : ISurfaceShader
{
    public ColorF Color = color;
    public float Speed = speed;

    public readonly void Surface(in SurfaceInput input, ref SurfaceData surface)
    {
        float pulse = 0.65f + 0.35f * Sin(input.Time * Speed);
        surface.Albedo = Color;
        surface.Emission = Color * pulse;
    }
}
