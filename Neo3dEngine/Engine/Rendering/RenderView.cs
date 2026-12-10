namespace Neo3dEngine;

/// <summary>
/// What to render this frame: output size, cell shape and frame number.
/// Also defines the raygen mapping from a pixel to camera UV, so every backend frames the scene identically.
/// </summary>
public readonly struct RenderView(int width, int height, float pixelAspect, int frameIndex)
{
    public readonly int Width = width;
    public readonly int Height = height;
    /// <summary>Width / height of one output cell (console character ≈ 11/24, real pixels = 1).</summary>
    public readonly float PixelAspect = pixelAspect;
    /// <summary>Increments every frame; seeds the per-pixel random numbers.</summary>
    public readonly int FrameIndex = frameIndex;

    /// <summary>Camera UV for pixel (<paramref name="x"/>, <paramref name="y"/>): [-1, 1] vertically, aspect-corrected horizontally, +Y up.</summary>
    public Vector2 GetUV(int x, int y)
    {
        float aspect = (float)Width / Height * PixelAspect;
        float u = ((float)x / (Width - 1) * 2f - 1f) * aspect;
        float v = -((float)y / (Height - 1) * 2f - 1f);
        return new Vector2(u, v);
    }
}
