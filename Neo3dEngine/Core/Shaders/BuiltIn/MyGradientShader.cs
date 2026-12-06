using static Neo3dEngine.ShaderMath;

namespace Neo3dEngine;

/// <summary>Red/green gradient from the surface UV.</summary>
public struct MyGradientShader : ISurfaceShader
{
    public readonly void Surface(in SurfaceInput input, ref SurfaceData surface)
    {
        surface.Albedo = new ColorF(Saturate(input.UV.X), Saturate(input.UV.Y), 0f);
    }
}
