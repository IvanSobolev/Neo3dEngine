using System.Runtime.CompilerServices;

namespace Neo3dEngine;

/// <summary>
/// Floating-point RGB color used by shaders (GLSL <c>vec3</c>). 1.0 is "full" intensity,
/// values above 1 are allowed while lighting is accumulated.
/// </summary>
public readonly struct ColorF(float r, float g, float b) : IEquatable<ColorF>
{
    public readonly float R = r;
    public readonly float G = g;
    public readonly float B = b;

    public ColorF(float value) : this(value, value, value) { }

    public static readonly ColorF Black = new(0f);
    public static readonly ColorF White = new(1f);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ColorF operator +(ColorF a, ColorF b) => new(a.R + b.R, a.G + b.G, a.B + b.B);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ColorF operator -(ColorF a, ColorF b) => new(a.R - b.R, a.G - b.G, a.B - b.B);

    /// <summary>Component-wise multiply (like <c>vec3 * vec3</c> in GLSL).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ColorF operator *(ColorF a, ColorF b) => new(a.R * b.R, a.G * b.G, a.B * b.B);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ColorF operator *(ColorF a, float k) => new(a.R * k, a.G * k, a.B * k);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ColorF operator *(float k, ColorF a) => new(a.R * k, a.G * k, a.B * k);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ColorF operator /(ColorF a, float k) => new(a.R / k, a.G / k, a.B / k);

    public static implicit operator ColorF(Color c) => new(c.R / 255f, c.G / 255f, c.B / 255f);

    /// <summary>Largest component: the "value" of the color in HSV terms.</summary>
    public float MaxComponent => MathF.Max(R, MathF.Max(G, B));

    /// <summary>Clamps to [0, 1] and converts to an 8-bit <see cref="Color"/>.</summary>
    public Color ToColor() => new(ToByte(R), ToByte(G), ToByte(B));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static byte ToByte(float v) => (byte)(Math.Clamp(v, 0f, 1f) * 255f + 0.5f);

    public bool Equals(ColorF other) => R.Equals(other.R) && G.Equals(other.G) && B.Equals(other.B);
    public override bool Equals(object? obj) => obj is ColorF other && Equals(other);
    public override int GetHashCode() => HashCode.Combine(R, G, B);
    public static bool operator ==(ColorF a, ColorF b) => a.Equals(b);
    public static bool operator !=(ColorF a, ColorF b) => !a.Equals(b);

    public override string ToString() => $"({R:0.###}, {G:0.###}, {B:0.###})";
}
