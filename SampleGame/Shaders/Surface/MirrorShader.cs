using Neo3dEngine;
using static Neo3dEngine.ShaderMath;

namespace SampleGame.Shaders;

/// <summary>Mirror-like material (polished metal when tinted).</summary>
public struct MirrorShader(ColorF tint, float reflectivity) : ISurfaceShader
{
    public ColorF Tint = tint;
    public float Reflectivity = reflectivity;
    public float Roughness;

    public readonly void Surface(in SurfaceInput input, ref SurfaceData surface)
    {
        surface.Albedo = Tint;
        surface.Reflectivity = Reflectivity;
        surface.Roughness = Roughness;
    }
}
