using static Neo3dEngine.ShaderMath;

namespace Neo3dEngine;

/// <summary>Checkerboard on the world XZ plane.</summary>
public struct ChessShader() : ISurfaceShader
{
    /// <summary>Cells per world unit.</summary>
    public float Scale = 2f;
    public ColorF ColorA = ColorF.White;
    public ColorF ColorB = ColorF.Black;

    public readonly void Surface(in SurfaceInput input, ref SurfaceData surface)
    {
        float cell = Floor(input.Position.X * Scale) + Floor(input.Position.Z * Scale);
        surface.Albedo = Mix(ColorA, ColorB, Mod(cell, 2f));
    }
}
