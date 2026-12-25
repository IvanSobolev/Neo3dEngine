using System.Runtime.CompilerServices;

namespace Neo3dEngine;

/// <summary>
/// Engine-owned texture table. Textures are added from the game thread (usually in Scene.Start) and
/// sampled concurrently by render threads: the table is copy-on-write, so readers never lock.
/// </summary>
internal static class TextureStorage
{
    private static readonly Lock WriteLock = new();
    private static TextureData?[] _textures = [null]; // id 0 = no texture

    public static Texture2D Add(TextureData data)
    {
        lock (WriteLock)
        {
            var next = new TextureData?[_textures.Length + 1];
            Array.Copy(_textures, next, _textures.Length);
            next[^1] = data;
            _textures = next;
            return new Texture2D(next.Length - 1);
        }
    }

    /// <summary>Number of texture ids handed out, including the empty id 0.</summary>
    public static int Count => _textures.Length;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static TextureData? Get(int id)
    {
        var textures = _textures;
        return (uint)id < (uint)textures.Length ? textures[id] : null;
    }

    public static ColorF Sample(int id, Vector2 uv)
    {
        TextureData? texture = Get(id);
        if (texture is null) return ColorF.White;

        int w = texture.Width, h = texture.Height;
        float x = uv.X * w - 0.5f;
        float y = (1f - uv.Y) * h - 0.5f;   // v = 0 is the bottom row
        float fx0 = MathF.Floor(x), fy0 = MathF.Floor(y);
        float tx = x - fx0, ty = y - fy0;

        int x0 = Wrap((int)fx0, w), x1 = Wrap((int)fx0 + 1, w);
        int y0 = Wrap((int)fy0, h), y1 = Wrap((int)fy0 + 1, h);

        ColorF[] p = texture.Pixels;
        ColorF top = ShaderMath.Mix(p[y0 * w + x0], p[y0 * w + x1], tx);
        ColorF bottom = ShaderMath.Mix(p[y1 * w + x0], p[y1 * w + x1], tx);
        return ShaderMath.Mix(top, bottom, ty);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int Wrap(int i, int size)
    {
        int r = i % size;
        return r < 0 ? r + size : r;
    }
}
