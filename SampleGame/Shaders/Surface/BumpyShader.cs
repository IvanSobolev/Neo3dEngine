using Neo3dEngine;
using static Neo3dEngine.ShaderMath;

namespace SampleGame.Shaders;

/// <summary>Bumpy surface: perturbs the shading normal with moving waves (no extra geometry).</summary>
public struct BumpyShader(ColorF color) : ISurfaceShader
{
    public ColorF Color = color;
    public float Frequency = 7f;
    public float Strength = 0.35f;
    public float Speed = 1.5f;

    public readonly void Surface(in SurfaceInput input, ref SurfaceData surface)
    {
        Vector3 p = input.Position * Frequency;
        float t = input.Time * Speed;
        var bump = new Vector3(Sin(p.Y + t) * Cos(p.Z), Sin(p.Z + t) * Cos(p.X), Sin(p.X + t) * Cos(p.Y));
        surface.Normal = Normalize(input.Normal + bump * Strength);
        surface.Albedo = Color;
    }
}
