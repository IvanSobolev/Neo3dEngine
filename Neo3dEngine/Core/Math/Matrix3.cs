using System.Runtime.CompilerServices;

namespace Neo3dEngine;

/// <summary>
/// 3×3 matrix, row-major (<c>M12</c> = row 1, column 2). Used for rotations: an object's
/// local → world transform is <c>world = Rotation * local + Position</c>.
/// </summary>
public readonly struct Matrix3
{
    public readonly float M11, M12, M13;
    public readonly float M21, M22, M23;
    public readonly float M31, M32, M33;

    public Matrix3(float m11, float m12, float m13,
                   float m21, float m22, float m23,
                   float m31, float m32, float m33)
    {
        M11 = m11; M12 = m12; M13 = m13;
        M21 = m21; M22 = m22; M23 = m23;
        M31 = m31; M32 = m32; M33 = m33;
    }

    public static readonly Matrix3 Identity = new(1, 0, 0, 0, 1, 0, 0, 0, 1);

    /// <summary>
    /// Rotation equal to <see cref="Vector3.Rotate"/>: about X by <c>euler.X</c>, then Y, then Z
    /// (radians, world axes). <c>FromEuler(e).Transform(v) == v.Rotate(e)</c>.
    /// </summary>
    public static Matrix3 FromEuler(Vector3 euler)
    {
        float cx = MathF.Cos(euler.X), sx = MathF.Sin(euler.X);
        float cy = MathF.Cos(euler.Y), sy = MathF.Sin(euler.Y);
        float cz = MathF.Cos(euler.Z), sz = MathF.Sin(euler.Z);

        var rx = new Matrix3(1, 0, 0, 0, cx, -sx, 0, sx, cx);
        var ry = new Matrix3(cy, 0, sy, 0, 1, 0, -sy, 0, cy);
        var rz = new Matrix3(cz, -sz, 0, sz, cz, 0, 0, 0, 1);
        return rz * ry * rx;
    }

    /// <summary>Matrix product: <c>(a * b).Transform(v) == a.Transform(b.Transform(v))</c>.</summary>
    public static Matrix3 operator *(in Matrix3 a, in Matrix3 b) => new(
        a.M11 * b.M11 + a.M12 * b.M21 + a.M13 * b.M31,
        a.M11 * b.M12 + a.M12 * b.M22 + a.M13 * b.M32,
        a.M11 * b.M13 + a.M12 * b.M23 + a.M13 * b.M33,
        a.M21 * b.M11 + a.M22 * b.M21 + a.M23 * b.M31,
        a.M21 * b.M12 + a.M22 * b.M22 + a.M23 * b.M32,
        a.M21 * b.M13 + a.M22 * b.M23 + a.M23 * b.M33,
        a.M31 * b.M11 + a.M32 * b.M21 + a.M33 * b.M31,
        a.M31 * b.M12 + a.M32 * b.M22 + a.M33 * b.M32,
        a.M31 * b.M13 + a.M32 * b.M23 + a.M33 * b.M33);

    public Matrix3 Transposed() => new(M11, M21, M31, M12, M22, M32, M13, M23, M33);

    /// <summary>Matrix × vector.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Vector3 Transform(Vector3 v) => new(
        M11 * v.X + M12 * v.Y + M13 * v.Z,
        M21 * v.X + M22 * v.Y + M23 * v.Z,
        M31 * v.X + M32 * v.Y + M33 * v.Z);

    /// <summary>Transposed matrix × vector: the inverse transform for a rotation.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Vector3 TransformTransposed(Vector3 v) => new(
        M11 * v.X + M21 * v.Y + M31 * v.Z,
        M12 * v.X + M22 * v.Y + M32 * v.Z,
        M13 * v.X + M23 * v.Y + M33 * v.Z);
}
