using static Neo3dEngine.ShaderMath;

namespace Neo3dEngine;

/// <summary>Checkerboard on the world XZ plane.</summary>
public struct ChessShader() : ISurfaceShader
{
    /// <summary>Cells per world unit.</summary>
    public float Scale = 2f;
    public ColorF ColorA = ColorF.White;
    public ColorF ColorB = ColorF.Black;
    /// <summary>Mirror-like coating (used by lighting shaders that trace reflections).</summary>
    public float Reflectivity;
    public float Roughness;

    public readonly void Surface(in SurfaceInput input, ref SurfaceData surface)
    {
        float cell = Floor(input.Position.X * Scale) + Floor(input.Position.Z * Scale);
        surface.Albedo = Mix(ColorA, ColorB, Mod(cell, 2f));
        surface.Reflectivity = Reflectivity;
        surface.Roughness = Roughness;
    }
}
