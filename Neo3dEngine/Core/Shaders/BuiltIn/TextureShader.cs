namespace Neo3dEngine;

/// <summary>Albedo from a texture, tiled and tinted.</summary>
public struct TextureShader(Texture2D texture) : ISurfaceShader
{
    public Texture2D Texture = texture;
    /// <summary>How many times the texture repeats across the UV range.</summary>
    public Vector2 Tiling = new(1, 1);
    public ColorF Tint = ColorF.White;
    public float Reflectivity;
    public float Roughness;

    public readonly void Surface(in SurfaceInput input, ref SurfaceData surface)
    {
        var uv = new Vector2(input.UV.X * Tiling.X, input.UV.Y * Tiling.Y);
        surface.Albedo = Texture.Sample(uv) * Tint;
        surface.Reflectivity = Reflectivity;
        surface.Roughness = Roughness;
    }
}
