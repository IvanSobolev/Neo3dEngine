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
}
