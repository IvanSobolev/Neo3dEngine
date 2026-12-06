namespace Neo3dEngine;

/// <summary>Ready-made meshes with texture coordinates.</summary>
public static class Primitives
{
    /// <summary>Axis-aligned cube centred on the origin; every face has UVs 0..1.</summary>
    public static Object3d Cube(float size = 2f)
    {
        float h = size * 0.5f;
        Vector3[] faceNormals =
        [
            new(1, 0, 0), new(-1, 0, 0), new(0, 1, 0), new(0, -1, 0), new(0, 0, 1), new(0, 0, -1),
        ];

        var vertices = new List<Vector3>();
        var faces = new List<FacingInfo>();
        Vector2[] uvs = [new(0, 0), new(1, 0), new(1, 1), new(0, 1)];

        for (int f = 0; f < faceNormals.Length; f++)
        {
            Vector3 n = faceNormals[f];
            AddQuad(vertices, faces, n * h, n, h, h, normalIndex: f + 1);
        }

        return new Object3d(vertices.ToArray(), faceNormals, faces.ToArray(), uvs);
    }

    /// <summary>
    /// Horizontal square (normal +Y) centred on the origin. UVs go 0..<paramref name="uvRepeat"/>
    /// across it, so a tiling texture repeats that many times.
    /// </summary>
    public static Object3d Plane(float size = 10f, float uvRepeat = 1f)
    {
        float h = size * 0.5f;
        var vertices = new List<Vector3>();
        var faces = new List<FacingInfo>();
        AddQuad(vertices, faces, Vector3.Zero, new Vector3(0, 1, 0), h, h, normalIndex: 1);

        Vector2[] uvs = [new(0, 0), new(uvRepeat, 0), new(uvRepeat, uvRepeat), new(0, uvRepeat)];
        return new Object3d(vertices.ToArray(), [new Vector3(0, 1, 0)], faces.ToArray(), uvs);
    }

    /// <summary>
    /// Adds a quad facing <paramref name="normal"/> as two counter-clockwise triangles with
    /// UV indices 1..4 = (0,0), (1,0), (1,1), (0,1).
    /// </summary>
    private static void AddQuad(List<Vector3> vertices, List<FacingInfo> faces,
        Vector3 center, Vector3 normal, float halfWidth, float halfHeight, int normalIndex)
    {
        Vector3 up = MathF.Abs(normal.Y) > 0.9f ? new Vector3(0, 0, 1) : new Vector3(0, 1, 0);
        Vector3 tangent = Vector3.Cross(up, normal).Norm();
        Vector3 bitangent = Vector3.Cross(normal, tangent);   // tangent × bitangent = normal: CCW from outside

        int first = vertices.Count + 1; // 1-based
        vertices.Add(center - tangent * halfWidth - bitangent * halfHeight);
        vertices.Add(center + tangent * halfWidth - bitangent * halfHeight);
        vertices.Add(center + tangent * halfWidth + bitangent * halfHeight);
        vertices.Add(center - tangent * halfWidth + bitangent * halfHeight);

        faces.Add(new FacingInfo([first, first + 1, first + 2], normalIndex, [1, 2, 3]));
        faces.Add(new FacingInfo([first, first + 2, first + 3], normalIndex, [1, 3, 4]));
    }
}
