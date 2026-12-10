using Neo3dEngine;
using static Neo3dEngine.ShaderMath;

namespace SampleGame.Shaders;

/// <summary>Procedural marble: sine veins distorted by fractal noise, in world space.</summary>
public struct MarbleShader() : ISurfaceShader
{
    public ColorF Base = new(0.92f, 0.90f, 0.86f);
    public ColorF Vein = new(0.25f, 0.28f, 0.40f);
    public float Scale = 2.5f;
    public float Turbulence = 6f;
    public float Reflectivity = 0.08f;

    public readonly void Surface(in SurfaceInput input, ref SurfaceData surface)
    {
        Vector3 p = input.Position * Scale;
        float veins = Sin(p.X + p.Y * 0.5f + Fbm(p, 5) * Turbulence) * 0.5f + 0.5f;
        surface.Albedo = Mix(Vein, Base, SmoothStep(0.0f, 0.35f, veins));
        surface.Reflectivity = Reflectivity;
    }
}
