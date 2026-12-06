using System.Runtime.CompilerServices;

namespace Neo3dEngine;

/// <summary>
/// Math intrinsics for shaders. Every function has the same name-for-name semantics as its GLSL
/// built-in (<c>mod</c> is floor-based, not C# <c>%</c>), so shader code written with these
/// can later be translated to GLSL/SPIR-V without rewriting.
/// Use it with <c>using static Neo3dEngine.ShaderMath;</c>.
/// </summary>
public static class ShaderMath
{
    public const float Pi = MathF.PI;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Dot(Vector3 a, Vector3 b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Dot(Vector2 a, Vector2 b) => a.X * b.X + a.Y * b.Y;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector3 Cross(Vector3 a, Vector3 b) => Vector3.Cross(a, b);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Length(Vector3 v) => MathF.Sqrt(Dot(v, v));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Distance(Vector3 a, Vector3 b) => Length(a - b);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector3 Normalize(Vector3 v) => v * (1f / Length(v));

    /// <summary>Reflects incident vector <paramref name="i"/> about normal <paramref name="n"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector3 Reflect(Vector3 i, Vector3 n) => i - n * (2f * Dot(n, i));

    /// <summary>
    /// GLSL <c>refract</c>: refraction of unit incident <paramref name="i"/> through unit normal
    /// <paramref name="n"/> with ratio <paramref name="eta"/>. Zero vector on total internal reflection.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector3 Refract(Vector3 i, Vector3 n, float eta)
    {
        float nDotI = Dot(n, i);
        float k = 1f - eta * eta * (1f - nDotI * nDotI);
        if (k < 0f) return Vector3.Zero;
        return i * eta - n * (eta * nDotI + MathF.Sqrt(k));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Abs(float x) => MathF.Abs(x);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Min(float a, float b) => MathF.Min(a, b);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Max(float a, float b) => MathF.Max(a, b);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Clamp(float x, float min, float max) => MathF.Min(MathF.Max(x, min), max);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Saturate(float x) => Clamp(x, 0f, 1f);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Floor(float x) => MathF.Floor(x);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Fract(float x) => x - MathF.Floor(x);

    /// <summary>GLSL <c>mod</c>: <c>x - y * floor(x / y)</c>. Result has the sign of <paramref name="y"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Mod(float x, float y) => x - y * MathF.Floor(x / y);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Step(float edge, float x) => x < edge ? 0f : 1f;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float SmoothStep(float edge0, float edge1, float x)
    {
        float t = Saturate((x - edge0) / (edge1 - edge0));
        return t * t * (3f - 2f * t);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Mix(float a, float b, float t) => a + (b - a) * t;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ColorF Mix(ColorF a, ColorF b, float t) => a + (b - a) * t;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector3 Mix(Vector3 a, Vector3 b, float t) => a + (b - a) * t;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Pow(float x, float y) => MathF.Pow(x, y);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Sqrt(float x) => MathF.Sqrt(x);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Sin(float x) => MathF.Sin(x);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Cos(float x) => MathF.Cos(x);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Atan2(float y, float x) => MathF.Atan2(y, x);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Asin(float x) => MathF.Asin(x);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Exp(float x) => MathF.Exp(x);

    // ---------- Random numbers and noise (stateless, identical on CPU and GPU) ----------

    /// <summary>Integer hash (lowbias32). Same bits on CPU and in GLSL (<c>uint</c> arithmetic wraps).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static uint Hash(uint x)
    {
        x ^= x >> 16;
        x *= 0x7feb352du;
        x ^= x >> 15;
        x *= 0x846ca68bu;
        x ^= x >> 16;
        return x;
    }

    /// <summary>GLSL <c>floatBitsToUint</c>: raw bits of a float, e.g. to mix a value into a hash seed.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static uint FloatBits(float x) => BitConverter.SingleToUInt32Bits(x);

    /// <summary>
    /// Random number in [0, 1) for a seed and a sample index. Stateless: the same (seed, index) always
    /// gives the same value. Use <c>surface.Seed</c> (differs per pixel, frame and bounce) as the seed.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Random01(uint seed, int index)
        => (Hash(seed + (uint)index * 0x9E3779B9u) >> 8) * (1f / 16777216f);

    /// <summary>Smooth 3D value noise in [0, 1].</summary>
    public static float Noise(Vector3 p)
    {
        float ix = MathF.Floor(p.X), iy = MathF.Floor(p.Y), iz = MathF.Floor(p.Z);
        float fx = p.X - ix, fy = p.Y - iy, fz = p.Z - iz;
        float ux = fx * fx * (3f - 2f * fx);
        float uy = fy * fy * (3f - 2f * fy);
        float uz = fz * fz * (3f - 2f * fz);
        int x = (int)ix, y = (int)iy, z = (int)iz;

        float c000 = Lattice(x, y, z),         c100 = Lattice(x + 1, y, z);
        float c010 = Lattice(x, y + 1, z),     c110 = Lattice(x + 1, y + 1, z);
        float c001 = Lattice(x, y, z + 1),     c101 = Lattice(x + 1, y, z + 1);
        float c011 = Lattice(x, y + 1, z + 1), c111 = Lattice(x + 1, y + 1, z + 1);

        float x00 = Mix(c000, c100, ux), x10 = Mix(c010, c110, ux);
        float x01 = Mix(c001, c101, ux), x11 = Mix(c011, c111, ux);
        return Mix(Mix(x00, x10, uy), Mix(x01, x11, uy), uz);
    }

    /// <summary>Fractal (layered) noise in about [0, 1]: <paramref name="octaves"/> layers of <see cref="Noise"/>.</summary>
    public static float Fbm(Vector3 p, int octaves)
    {
        float sum = 0f, amplitude = 0.5f, total = 0f;
        for (int i = 0; i < octaves; i++)
        {
            sum += Noise(p) * amplitude;
            total += amplitude;
            p = p * 2.03f;
            amplitude *= 0.5f;
        }
        return sum / total;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float Lattice(int x, int y, int z)
        => (Hash((uint)x * 73856093u ^ (uint)y * 19349663u ^ (uint)z * 83492791u) >> 8) * (1f / 16777216f);
}
