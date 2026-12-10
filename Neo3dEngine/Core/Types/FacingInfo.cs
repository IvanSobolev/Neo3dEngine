namespace Neo3dEngine;

/// <summary>
/// One triangle of a mesh. All indices are 1-based (OBJ convention); 0 means "not given".
/// Normals are per corner: three different indices give smooth shading (interpolated), one index or
/// 0 gives flat shading (0 = the normal is computed from the triangle itself).
/// </summary>
public readonly struct FacingInfo
{
    public readonly int Vertex1, Vertex2, Vertex3;
    public readonly int Normal1, Normal2, Normal3;
    public readonly int Uv1, Uv2, Uv3;

    /// <summary>Flat triangle: one normal for the whole face (0 = computed from the vertices).</summary>
    public FacingInfo(int[] vertexIndex, int normalIndex, int[]? uvIndex = null)
        : this(vertexIndex, [normalIndex, normalIndex, normalIndex], uvIndex) { }

    /// <summary>Triangle with a normal per corner (smooth shading). Any 0 index falls back to the face normal.</summary>
    public FacingInfo(int[] vertexIndex, int[] normalIndex, int[]? uvIndex = null)
    {
        Vertex1 = vertexIndex[0];
        Vertex2 = vertexIndex[1];
        Vertex3 = vertexIndex[2];
        Normal1 = normalIndex[0];
        Normal2 = normalIndex[1];
        Normal3 = normalIndex[2];
        Uv1 = uvIndex?[0] ?? 0;
        Uv2 = uvIndex?[1] ?? 0;
        Uv3 = uvIndex?[2] ?? 0;
    }

    /// <summary>Normal of the first corner (the face normal for flat triangles).</summary>
    public int NormalIndex => Normal1;

    public bool HasUv => Uv1 > 0 && Uv2 > 0 && Uv3 > 0;
}
