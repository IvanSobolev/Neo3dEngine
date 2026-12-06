using System.Runtime.CompilerServices;

namespace Neo3dEngine;

/// <summary>Axis-aligned bounding box. <see cref="Empty"/> contains nothing; <see cref="Infinite"/> everything.</summary>
public struct Aabb(Vector3 min, Vector3 max)
{
    public Vector3 Min = min;
    public Vector3 Max = max;

    public static Aabb Empty => new(new Vector3(float.PositiveInfinity), new Vector3(float.NegativeInfinity));
    public static Aabb Infinite => new(new Vector3(float.NegativeInfinity), new Vector3(float.PositiveInfinity));

    public readonly bool IsEmpty => Min.X > Max.X || Min.Y > Max.Y || Min.Z > Max.Z;

    /// <summary>Non-empty and every coordinate is finite (can be put into a BVH).</summary>
    public readonly bool IsFinite => !IsEmpty
        && float.IsFinite(Min.X) && float.IsFinite(Min.Y) && float.IsFinite(Min.Z)
        && float.IsFinite(Max.X) && float.IsFinite(Max.Y) && float.IsFinite(Max.Z);

    public readonly Vector3 Center => (Min + Max) * 0.5f;
    public readonly Vector3 Size => Max - Min;

    /// <summary>Half the surface area (enough for SAH cost comparisons).</summary>
    public readonly float HalfArea
    {
        get
        {
            if (IsEmpty) return 0f;
            Vector3 d = Max - Min;
            return d.X * d.Y + d.Y * d.Z + d.Z * d.X;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Grow(Vector3 p)
    {
        Min = new Vector3(MathF.Min(Min.X, p.X), MathF.Min(Min.Y, p.Y), MathF.Min(Min.Z, p.Z));
        Max = new Vector3(MathF.Max(Max.X, p.X), MathF.Max(Max.Y, p.Y), MathF.Max(Max.Z, p.Z));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Grow(in Aabb b)
    {
        Min = new Vector3(MathF.Min(Min.X, b.Min.X), MathF.Min(Min.Y, b.Min.Y), MathF.Min(Min.Z, b.Min.Z));
        Max = new Vector3(MathF.Max(Max.X, b.Max.X), MathF.Max(Max.Y, b.Max.Y), MathF.Max(Max.Z, b.Max.Z));
    }

    /// <summary>Bounds of this box after rotating it by <paramref name="rotation"/> and moving it by <paramref name="offset"/>.</summary>
    public readonly Aabb Transformed(in Matrix3 rotation, Vector3 offset)
    {
        if (IsEmpty) return Empty;
        Aabb result = Empty;
        for (int i = 0; i < 8; i++)
        {
            var corner = new Vector3((i & 1) == 0 ? Min.X : Max.X, (i & 2) == 0 ? Min.Y : Max.Y, (i & 4) == 0 ? Min.Z : Max.Z);
            result.Grow(rotation.Transform(corner) + offset);
        }
        return result;
    }

    /// <summary>
    /// Slab test. <paramref name="invDirection"/> = 1 / ray direction (see <see cref="SafeInverse"/>).
    /// Returns the entry distance, or +∞ if the ray misses the box or enters it beyond <paramref name="maxDistance"/>.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly float IntersectRay(Vector3 origin, Vector3 invDirection, float maxDistance)
    {
        float tx1 = (Min.X - origin.X) * invDirection.X, tx2 = (Max.X - origin.X) * invDirection.X;
        float tmin = MathF.Min(tx1, tx2), tmax = MathF.Max(tx1, tx2);
        float ty1 = (Min.Y - origin.Y) * invDirection.Y, ty2 = (Max.Y - origin.Y) * invDirection.Y;
        tmin = MathF.Max(tmin, MathF.Min(ty1, ty2)); tmax = MathF.Min(tmax, MathF.Max(ty1, ty2));
        float tz1 = (Min.Z - origin.Z) * invDirection.Z, tz2 = (Max.Z - origin.Z) * invDirection.Z;
        tmin = MathF.Max(tmin, MathF.Min(tz1, tz2)); tmax = MathF.Min(tmax, MathF.Max(tz1, tz2));

        return tmax >= MathF.Max(tmin, 0f) && tmin < maxDistance ? tmin : float.PositiveInfinity;
    }

    /// <summary>1 / direction, with zero components replaced by a huge finite value (keeps the slab test NaN-free).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector3 SafeInverse(Vector3 d) => new(
        1f / (MathF.Abs(d.X) > 1e-20f ? d.X : 1e-20f),
        1f / (MathF.Abs(d.Y) > 1e-20f ? d.Y : 1e-20f),
        1f / (MathF.Abs(d.Z) > 1e-20f ? d.Z : 1e-20f));
}
