using Neo3dEngine;
using static Neo3dEngine.ShaderMath;
using static Neo3dEngine.ShadingMath;

namespace SampleGame.Shaders;

public enum DebugView
{
    Normals = 0,
    UV = 1,
    Albedo = 2,
}

/// <summary>Debug views: shading normals, texture coordinates or unlit albedo. Shows what shaders receive.</summary>
public struct DebugLighting(DebugView view) : ILightingShader
{
    public DebugView View = view;

    public readonly ColorF Ambient(in SurfaceData surface)
    {
        switch (View)
        {
            case DebugView.Normals:
                Vector3 n = surface.Normal * 0.5f + new Vector3(0.5f);
                return new ColorF(n.X, n.Y, n.Z);
            case DebugView.UV:
                return new ColorF(Fract(surface.UV.X), Fract(surface.UV.Y), 0.25f);
            default:
                return surface.Albedo + surface.Emission;
        }
    }

    public readonly ColorF Direct(in SurfaceData surface, in LightSample light) => ColorF.Black;
}
