using System.Globalization;

namespace Neo3dEngine;

public class ObjLoader
{
    /// <summary>
    /// Loads a Wavefront .obj mesh: positions (v), normals (vn), texture coordinates (vt) and polygon faces
    /// (f v, v//vn, v/vt, v/vt/vn; negative = relative indices), fan-triangulated.
    /// Normals are per corner, so models exported with smooth normals are shaded smoothly;
    /// faces without normals are flat, with the normal computed from the triangle.
    /// </summary>
    public static Object3d Load(string filePath)
    {
        if (!File.Exists(filePath))
            throw new FileNotFoundException($"Model file not found: {filePath}");

        var vertices = new List<Vector3>();
        var normals = new List<Vector3>();
        var uvs = new List<Vector2>();
        var faces = new List<FacingInfo>();
        var vertexIndices = new List<int>();
        var uvIndices = new List<int>();
        var normalIndices = new List<int>();

        CultureInfo ci = CultureInfo.InvariantCulture;

        foreach (string line in File.ReadLines(filePath))
        {
            if (line.StartsWith('#') || string.IsNullOrWhiteSpace(line)) continue;

            string[] parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            switch (parts[0])
            {
                case "v":
                    vertices.Add(new Vector3(float.Parse(parts[1], ci), float.Parse(parts[2], ci), float.Parse(parts[3], ci)));
                    break;
                case "vn":
                    normals.Add(new Vector3(float.Parse(parts[1], ci), float.Parse(parts[2], ci), float.Parse(parts[3], ci)));
                    break;
                case "vt":
                    uvs.Add(new Vector2(float.Parse(parts[1], ci), parts.Length > 2 ? float.Parse(parts[2], ci) : 0f));
                    break;
                case "f":
                    vertexIndices.Clear();
                    uvIndices.Clear();
                    normalIndices.Clear();

                    for (int i = 1; i < parts.Length; i++)
                    {
                        string[] corner = parts[i].Split('/');
                        if (!int.TryParse(corner[0], out int v)) continue;
                        vertexIndices.Add(Resolve(v, vertices.Count));
                        uvIndices.Add(corner.Length > 1 && int.TryParse(corner[1], out int t) ? Resolve(t, uvs.Count) : 0);
                        normalIndices.Add(corner.Length > 2 && int.TryParse(corner[2], out int n) ? Resolve(n, normals.Count) : 0);
                    }

                    // Fan triangulation: (0, i, i + 1).
                    for (int i = 1; i + 1 < vertexIndices.Count; i++)
                    {
                        faces.Add(new FacingInfo(
                            [vertexIndices[0], vertexIndices[i], vertexIndices[i + 1]],
                            [normalIndices[0], normalIndices[i], normalIndices[i + 1]],
                            [uvIndices[0], uvIndices[i], uvIndices[i + 1]]));
                    }
                    break;
            }
        }

        Log.Debug($"Loaded model '{filePath}': {vertices.Count} vertices, {faces.Count} faces, {uvs.Count} UVs, {normals.Count} normals");
        return new Object3d(vertices.ToArray(), normals.ToArray(), faces.ToArray(), uvs.ToArray());
    }

    /// <summary>OBJ indices are 1-based; negative ones count back from the last element read so far.</summary>
    private static int Resolve(int index, int count) => index < 0 ? count + index + 1 : index;
}
