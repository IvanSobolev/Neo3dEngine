using System.Runtime.CompilerServices;

namespace Neo3dEngine.LowLevel;

/// <summary>Indices of a mesh triangle into the owner's local vertex array (0-based).</summary>
internal readonly struct Triangle(int i0, int i1, int i2)
{
    public readonly int I0 = i0;
    public readonly int I1 = i1;
    public readonly int I2 = i2;

    /// <summary>
    /// Möller–Trumbore. Returns true for a hit with 0 &lt; t &lt; <paramref name="maxT"/>.
    /// <paramref name="cullBackFaces"/>: ignore triangles seen from behind (counter-clockwise = front).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Intersect(in Ray ray, Vector3[] vertices, float maxT, bool cullBackFaces, out float t, out float u, out float v)
    {
        t = u = v = 0;

        Vector3 v0 = vertices[I0];
        Vector3 e1 = vertices[I1] - v0;
        Vector3 e2 = vertices[I2] - v0;

        Vector3 p = Vector3.Cross(ray.RayDirection, e2);
        float det = e1 * p;

        // det > 0: front face; det < 0: back face; ~0: ray parallel to the plane.
        if (cullBackFaces ? det < 1e-8f : MathF.Abs(det) < 1e-8f) return false;

        float invDet = 1.0f / det;
        Vector3 s = ray.RayStart - v0;
        u = s * p * invDet;
        if (u < 0 || u > 1) return false;

        Vector3 q = Vector3.Cross(s, e1);
        v = ray.RayDirection * q * invDet;
        if (v < 0 || u + v > 1) return false;

        t = e2 * q * invDet;
        return t > 0 && t < maxT;
    }

    public Aabb Bounds(Vector3[] vertices)
    {
        Aabb box = Aabb.Empty;
        box.Grow(vertices[I0]);
        box.Grow(vertices[I1]);
        box.Grow(vertices[I2]);
        return box;
    }
}
