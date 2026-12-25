using static Neo3dEngine.LowLevel.GpuIntrinsics;
using static Neo3dEngine.LowLevel.GpuSceneLayout;

namespace Neo3dEngine.LowLevel;

/// <summary>
/// GPU versions of the CPU-only engine intrinsics. <see cref="IlShaderTranslator"/> calls these instead of
/// <see cref="SurfaceData.TraceRay"/>, <see cref="SurfaceData.Occluded"/>, <see cref="LightSample.Visibility"/> and
/// <see cref="Texture2D.Sample"/>, so shaders keep calling the same API on both backends. Each mirrors its CPU
/// counterpart (ray offset, child seed, bounce limit, bilinear repeat sampling) so the images match.
/// Translated to SPIR-V, never run on the CPU.
/// </summary>
internal static class GpuShaderRuntime
{
    public static TraceResult TraceRay(in SurfaceData surface, Vector3 direction, float maxDistance)
    {
        int depth = surface.Depth + 1;
        if (depth > SceneInt(HeaderMaxBounces)) return new TraceResult(false, float.PositiveInfinity, ColorF.Black);

        TraceRadiance(OffsetOrigin(in surface, direction), direction, MathF.Min(maxDistance, MaxRayDistance), depth, surface.ChildSeed(direction));
        return new TraceResult(RadianceHit(), RadianceDistance(), RadianceColor());
    }

    public static bool Occluded(in SurfaceData surface, Vector3 direction, float maxDistance)
        => TraceShadow(OffsetOrigin(in surface, direction), direction, MathF.Min(maxDistance, MaxRayDistance));

    public static float Visibility(in LightSample light)
    {
        if (!light.CastShadows) return 1f;
        return TraceShadow(light._shadowOrigin, light.Direction, MathF.Min(light.Distance, MaxRayDistance)) ? 0f : 1f;
    }

    /// <summary>Same as the CPU sampler (TextureStorage.Sample): bilinear, repeat, v = 0 is the bottom row.</summary>
    public static ColorF Sample(in Texture2D texture, Vector2 uv)
    {
        int id = texture.Id;
        if (id <= 0 || id >= GeometryInt(GeometryTextureCount)) return ColorF.White;
        int entry = GeometryInt(GeometryTextureTable) + id * TextureEntryWords;
        int texels = GeometryInt(entry), w = GeometryInt(entry + 1), h = GeometryInt(entry + 2);
        if (w <= 0 || h <= 0) return ColorF.White;

        float x = uv.X * w - 0.5f;
        float y = (1f - uv.Y) * h - 0.5f;
        float fx0 = MathF.Floor(x), fy0 = MathF.Floor(y);
        float tx = x - fx0, ty = y - fy0;

        int x0 = Wrap((int)fx0, w), x1 = Wrap((int)fx0 + 1, w);
        int y0 = Wrap((int)fy0, h), y1 = Wrap((int)fy0 + 1, h);

        ColorF top = ShaderMath.Mix(Texel(texels, y0 * w + x0), Texel(texels, y0 * w + x1), tx);
        ColorF bottom = ShaderMath.Mix(Texel(texels, y1 * w + x0), Texel(texels, y1 * w + x1), tx);
        return ShaderMath.Mix(top, bottom, ty);
    }

    public static int TextureWidth(in Texture2D texture) => TextureSize(texture.Id, 1);
    public static int TextureHeight(in Texture2D texture) => TextureSize(texture.Id, 2);

    private static int TextureSize(int id, int word)
    {
        if (id <= 0 || id >= GeometryInt(GeometryTextureCount)) return 0;
        return GeometryInt(GeometryInt(GeometryTextureTable) + id * TextureEntryWords + word);
    }

    private static ColorF Texel(int texels, int index) => GeometryLoad<ColorF>(texels + index * 3);

    private static int Wrap(int i, int size)
    {
        int r = i % size;
        return r < 0 ? r + size : r;
    }

    /// <summary>Same offset as SurfaceData.OffsetRay: off the geometric normal, on the side the ray leaves through.</summary>
    private static Vector3 OffsetOrigin(in SurfaceData surface, Vector3 direction)
    {
        float side = surface._geometricNormal * direction >= 0f ? 1f : -1f;
        return surface.Position + surface._geometricNormal * (CpuRayTracer.SurfaceBias * side);
    }
}
