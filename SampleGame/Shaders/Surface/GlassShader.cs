using Neo3dEngine;
using static Neo3dEngine.ShaderMath;

namespace SampleGame.Shaders;

/// <summary>Transparent, refracting material. On meshes set <see cref="Object3d.DoubleSided"/> so rays find the exit faces.</summary>
public struct GlassShader(ColorF tint, float ior = 1.5f) : ISurfaceShader
{
    public ColorF Tint = tint;
    public float Ior = ior;

    public readonly void Surface(in SurfaceInput input, ref SurfaceData surface)
    {
        surface.Albedo = Tint;
        surface.Transmission = 1f;
        surface.Ior = Ior;
    }
}
