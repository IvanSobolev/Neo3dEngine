using System.Runtime.CompilerServices;

namespace Neo3dEngine;

/// <summary>
/// Handle to a texture owned by the engine (GPU: index into a bindless texture array / sampler).
/// It is just an id, so it can be a field of a shader struct. Sample it with <see cref="Sample"/>.
/// UV convention: (0, 0) is the bottom-left of the image, (1, 1) the top-right; coordinates repeat.
/// </summary>
public readonly struct Texture2D : IEquatable<Texture2D>
{
    /// <summary>0 = no texture.</summary>
    public readonly int Id;

    internal Texture2D(int id) => Id = id;

    public bool IsValid => Id > 0;
    public int Width => TextureStorage.Get(Id)?.Width ?? 0;
    public int Height => TextureStorage.Get(Id)?.Height ?? 0;

    /// <summary>
    /// Intrinsic (GLSL: <c>texture(sampler, uv)</c>): bilinear-filtered, repeating sample.
    /// An invalid texture samples as white.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ColorF Sample(Vector2 uv) => TextureStorage.Sample(Id, uv);

    /// <summary>Pixels, row-major, first row = top of the image. For uploading to a GPU.</summary>
    public ReadOnlySpan<ColorF> GetPixels() => TextureStorage.Get(Id)?.Pixels ?? [];

    /// <summary>Creates a texture from pixels: row-major, first row = top of the image.</summary>
    public static Texture2D Create(int width, int height, ColorF[] pixels)
    {
        if (width <= 0 || height <= 0) throw new ArgumentOutOfRangeException(nameof(width), "Texture size must be positive.");
        if (pixels.Length != width * height) throw new ArgumentException("Pixel count must be width * height.", nameof(pixels));
        return TextureStorage.Add(new TextureData(width, height, (ColorF[])pixels.Clone()));
    }

    /// <summary>Creates a texture by calling <paramref name="pixel"/>(x, y) for every pixel (y = 0 is the top row).</summary>
    public static Texture2D Create(int width, int height, Func<int, int, ColorF> pixel)
    {
        var pixels = new ColorF[width * height];
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
                pixels[y * width + x] = pixel(x, y);
        return Create(width, height, pixels);
    }

    /// <summary>
    /// Loads an uncompressed 24- or 32-bit .bmp file. <paramref name="srgb"/>: the file stores colors as seen
    /// on screen (photos, painted base-color maps) — they are converted to linear for lighting. Leave it false
    /// for data maps (normal, metallic, roughness, occlusion), which must be read as-is.
    /// </summary>
    public static Texture2D LoadBmp(string path, bool srgb = false)
    {
        try
        {
            Texture2D texture = BmpLoader.Load(path, srgb);
            Log.Debug($"Loaded texture '{path}' (srgb: {srgb})");
            return texture;
        }
        catch (Exception e)
        {
            Log.Error($"Failed to load texture '{path}'", e);
            throw;
        }
    }

    public bool Equals(Texture2D other) => Id == other.Id;
    public override bool Equals(object? obj) => obj is Texture2D other && Equals(other);
    public override int GetHashCode() => Id;
    public static bool operator ==(Texture2D a, Texture2D b) => a.Id == b.Id;
    public static bool operator !=(Texture2D a, Texture2D b) => a.Id != b.Id;
}
