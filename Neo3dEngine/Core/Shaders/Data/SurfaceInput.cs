using System.Runtime.CompilerServices;

namespace Neo3dEngine;

/// <summary>
/// What the engine knows about a ray hit, handed to <see cref="ISurfaceShader.Surface"/>.
/// Computed once per shaded hit (closest hit only). Read-only for shaders.
/// </summary>
public readonly struct SurfaceInput
{
    /// <summary>World-space hit position.</summary>
    public readonly Vector3 Position;
    /// <summary>
    /// World-space unit shading normal, pointing out of the object: interpolated vertex normals on smooth
    /// meshes, the face normal on flat ones. The starting value of <see cref="SurfaceData.Normal"/>.
    /// </summary>
    public readonly Vector3 Normal;
    /// <summary>World-space unit normal of the actual geometry (the triangle's plane), pointing out of the object.</summary>
    public readonly Vector3 GeometricNormal;
    /// <summary>World-space unit direction in which <see cref="UV"/>.X grows along the surface (normal-map tangent).</summary>
    public readonly Vector3 Tangent;
    /// <summary>World-space unit direction in which <see cref="UV"/>.Y grows along the surface (normal-map bitangent).</summary>
    public readonly Vector3 Bitangent;
    /// <summary>Texture coordinates. Meshes: from the model (or barycentric if it has none); spheres: spherical mapping.</summary>
    public readonly Vector2 UV;
    /// <summary>Unit direction of the ray that hit the surface (from the eye towards the surface).</summary>
    public readonly Vector3 RayDirection;
    /// <summary>Scene time in seconds (<see cref="Scene.Time"/>), for animated shaders.</summary>
    public readonly float Time;
    /// <summary>Random seed, different per pixel, frame and bounce. Use with <see cref="ShaderMath.Random01"/>.</summary>
    public readonly uint Seed;

    /// <summary>
    /// For simple <see cref="IDisplays.GetSurface"/> implementations: <paramref name="normal"/> is both the
    /// shading and the geometric normal, the tangent frame is derived from it. The engine fills in time and seed.
    /// </summary>
    public SurfaceInput(Vector3 position, Vector3 normal, Vector2 uv, Vector3 rayDirection)
        : this(position, normal, normal, ArbitraryTangent(normal), Vector3.Zero, uv, rayDirection) { }

    /// <summary>
    /// Full form. <paramref name="tangent"/>/<paramref name="bitangent"/> follow the UV directions; a zero
    /// bitangent is replaced by <c>cross(normal, tangent)</c>.
    /// </summary>
    public SurfaceInput(Vector3 position, Vector3 normal, Vector3 geometricNormal, Vector3 tangent, Vector3 bitangent,
        Vector2 uv, Vector3 rayDirection)
        : this(position, normal, geometricNormal, tangent,
               bitangent == Vector3.Zero ? Vector3.Cross(normal, tangent) : bitangent, uv, rayDirection, 0f, 0u) { }

    private SurfaceInput(Vector3 position, Vector3 normal, Vector3 geometricNormal, Vector3 tangent, Vector3 bitangent,
        Vector2 uv, Vector3 rayDirection, float time, uint seed)
    {
        Position = position;
        Normal = normal;
        GeometricNormal = geometricNormal;
        Tangent = tangent;
        Bitangent = bitangent;
        UV = uv;
        RayDirection = rayDirection;
        Time = time;
        Seed = seed;
    }

    internal SurfaceInput WithFrame(float time, uint seed)
        => new(Position, Normal, GeometricNormal, Tangent, Bitangent, UV, RayDirection, time, seed);

    /// <summary>Some unit vector perpendicular to <paramref name="n"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Vector3 ArbitraryTangent(Vector3 n)
        => Vector3.Cross(MathF.Abs(n.Y) < 0.99f ? new Vector3(0, 1, 0) : new Vector3(1, 0, 0), n).Norm();
}
