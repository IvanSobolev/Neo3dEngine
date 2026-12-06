using System.Runtime.CompilerServices;

namespace Neo3dEngine.LowLevel;

/// <summary>Indices of a mesh triangle into the owner's world vertex array (0-based).</summary>
internal readonly struct Triangle(int i0, int i1, int i2)
{
    public readonly int I0 = i0;
    public readonly int I1 = i1;
    public readonly int I2 = i2;

    /// <summary>
    /// Möller–Trumbore, back faces culled. Returns true for a hit with 0 &lt; t &lt; <paramref name="maxT"/>.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Intersect(in Ray ray, Vector3[] worldVertices, float maxT, out float t, out float u, out float v)
    {
        t = u = v = 0;

        Vector3 v0 = worldVertices[I0];
        Vector3 e1 = worldVertices[I1] - v0;
        Vector3 e2 = worldVertices[I2] - v0;

        Vector3 p = Vector3.Cross(ray.RayDirection, e2);
        float det = e1 * p;

        // det <= 0: back face (or parallel), same culling as the geometric-normal test.
        if (det < 1e-6f) return false;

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
}
