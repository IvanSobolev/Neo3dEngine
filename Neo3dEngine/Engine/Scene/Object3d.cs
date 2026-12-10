using System.Runtime.InteropServices;
using Neo3dEngine.LowLevel;

namespace Neo3dEngine;

/// <summary>
/// Triangle mesh. The geometry stays in local space with its own BVH (built once); rays are moved
/// into local space instead of moving the vertices, so changing <see cref="GameObject.Position"/> or the
/// rotation costs nothing and needs no update call.
/// </summary>
public class Object3d : GameObject, IDisplays
{
    private readonly Triangle[] _faces;
    private readonly Vector3[] _vertices;         // local space
    private readonly Vector3[] _faceNormals;      // local, geometric, one per face
    private readonly Vector3[] _cornerNormals;    // local, shading, three per face
    private readonly Vector2[] _faceUvs;          // three per face
    private readonly Vector3[] _faceTangents;     // local, one per face (direction of +U)
    private readonly Vector3[] _faceBitangents;   // local, one per face (direction of +V)
    private readonly Bvh _bvh = new();
    private readonly Aabb _localBounds;

    // Transform snapshot, written on the game thread by SyncTransform, read by render threads.
    private Matrix3 _rotation = Matrix3.Identity;
    private Vector3 _origin;
    private Aabb _worldBounds;

    public Material Material { get; set; } = Material.From(new SolidColorShader(ColorF.White));

    /// <summary>
    /// false (default): triangles are only hit from the front (counter-clockwise side), the usual
    /// back-face culling. true: both sides are hit — needed for glass and other transparent meshes,
    /// whose rays must find the back (exit) faces. Normals still point out of the front side.
    /// </summary>
    public bool DoubleSided { get; set; }

    /// <param name="vertex">Local-space positions.</param>
    /// <param name="normals">Normals referenced by <see cref="FacingInfo.Normal1"/>..Normal3.</param>
    /// <param name="facingInfos">Triangles (1-based indices, counter-clockwise seen from outside).</param>
    /// <param name="uvs">Texture coordinates referenced by <see cref="FacingInfo.Uv1"/>..Uv3. Faces without UVs
    /// get (0,0), (1,0), (0,1), i.e. the hit's barycentric coordinates.</param>
    public Object3d(Vector3[] vertex, Vector3[] normals, FacingInfo[] facingInfos, Vector2[]? uvs = null)
        : base(Vector3.Zero, Vector3.Zero)
    {
        int count = facingInfos.Length;
        _vertices = (Vector3[])vertex.Clone();
        _faces = new Triangle[count];
        _faceNormals = new Vector3[count];
        _cornerNormals = new Vector3[count * 3];
        _faceUvs = new Vector2[count * 3];
        _faceTangents = new Vector3[count];
        _faceBitangents = new Vector3[count];

        for (int i = 0; i < count; i++)
        {
            FacingInfo f = facingInfos[i];
            var tri = new Triangle(f.Vertex1 - 1, f.Vertex2 - 1, f.Vertex3 - 1);
            _faces[i] = tri;

            Vector3 p0 = _vertices[tri.I0], p1 = _vertices[tri.I1], p2 = _vertices[tri.I2];
            Vector3 cross = Vector3.Cross(p1 - p0, p2 - p0);
            float area = cross.Length();
            Vector3 geometric = area > 0f ? cross / area : FallbackNormal(normals, f.Normal1);
            _faceNormals[i] = geometric;

            _cornerNormals[i * 3] = CornerNormal(normals, f.Normal1, geometric);
            _cornerNormals[i * 3 + 1] = CornerNormal(normals, f.Normal2, geometric);
            _cornerNormals[i * 3 + 2] = CornerNormal(normals, f.Normal3, geometric);

            bool hasUv = uvs is not null && f.HasUv;
            Vector2 uv0 = hasUv ? uvs![f.Uv1 - 1] : new Vector2(0, 0);
            Vector2 uv1 = hasUv ? uvs![f.Uv2 - 1] : new Vector2(1, 0);
            Vector2 uv2 = hasUv ? uvs![f.Uv3 - 1] : new Vector2(0, 1);
            _faceUvs[i * 3] = uv0;
            _faceUvs[i * 3 + 1] = uv1;
            _faceUvs[i * 3 + 2] = uv2;

            (_faceTangents[i], _faceBitangents[i]) = TangentFrame(p1 - p0, p2 - p0, uv1 - uv0, uv2 - uv0, geometric);
        }

        var boxes = new Aabb[count];
        for (int i = 0; i < count; i++) boxes[i] = _faces[i].Bounds(_vertices);
        _bvh.Build(boxes);
        _localBounds = _bvh.Bounds;

        SyncTransform();
    }

    // ---- Read-only geometry, e.g. for uploading to a GPU backend (BLAS in local space + instance transform) ----

    public int TriangleCount => _faces.Length;
    /// <summary>Local-space vertex positions. World = <see cref="GameObject.Rotation"/> × local + <see cref="GameObject.Position"/>.</summary>
    public ReadOnlySpan<Vector3> LocalVertices => _vertices;
    /// <summary>Three 0-based vertex indices per triangle.</summary>
    public ReadOnlySpan<int> TriangleIndices => MemoryMarshal.Cast<Triangle, int>(_faces);
    /// <summary>One local-space unit geometric normal per triangle.</summary>
    public ReadOnlySpan<Vector3> FaceNormals => _faceNormals;
    /// <summary>Three local-space unit shading normals per triangle (equal for flat faces).</summary>
    public ReadOnlySpan<Vector3> CornerNormals => _cornerNormals;
    /// <summary>Three texture coordinates per triangle.</summary>
    public ReadOnlySpan<Vector2> FaceUVs => _faceUvs;
    /// <summary>One local-space unit tangent (+U direction) per triangle.</summary>
    public ReadOnlySpan<Vector3> FaceTangents => _faceTangents;
    /// <summary>One local-space unit bitangent (+V direction) per triangle.</summary>
    public ReadOnlySpan<Vector3> FaceBitangents => _faceBitangents;
    /// <summary>Bounds of the mesh in local space.</summary>
    public Aabb LocalBounds => _localBounds;

    /// <summary>World-space bounds as of the last frame start.</summary>
    public Aabb Bounds => _worldBounds;

    internal override void SyncTransform()
    {
        _rotation = Rotation;
        _origin = Position;
        _worldBounds = _localBounds.Transformed(in _rotation, _origin);
    }

    public bool Intersect(in Ray ray, ref RayHit hit)
    {
        // Rotation keeps lengths, so distances along the local ray equal world distances.
        var local = new Ray(
            _rotation.TransformTransposed(ray.RayStart - _origin),
            _rotation.TransformTransposed(ray.RayDirection));

        var visitor = new TriangleVisitor(_faces, _vertices, !DoubleSided);
        if (!_bvh.Traverse(in local, ref hit, ref visitor, anyHit: false)) return false;

        hit.Object = this;
        return true;
    }

    public SurfaceInput GetSurface(in Ray ray, in RayHit hit)
    {
        int face = hit.Primitive, i = face * 3;
        float u = hit.Barycentric.X, v = hit.Barycentric.Y, w = 1f - u - v;

        Vector2 uv0 = _faceUvs[i], uv1 = _faceUvs[i + 1], uv2 = _faceUvs[i + 2];
        var uv = new Vector2(
            uv0.X * w + uv1.X * u + uv2.X * v,
            uv0.Y * w + uv1.Y * u + uv2.Y * v);

        Vector3 shading = _cornerNormals[i] * w + _cornerNormals[i + 1] * u + _cornerNormals[i + 2] * v;

        return new SurfaceInput(
            ray.GetIntersectionPoint(hit.Distance),
            _rotation.Transform(shading).Norm(),
            _rotation.Transform(_faceNormals[face]),
            _rotation.Transform(_faceTangents[face]),
            _rotation.Transform(_faceBitangents[face]),
            uv,
            ray.RayDirection);
    }

    private readonly struct TriangleVisitor(Triangle[] faces, Vector3[] vertices, bool cullBackFaces) : IBvhVisitor
    {
        public bool Visit(int primitive, in Ray ray, ref RayHit hit)
        {
            if (!faces[primitive].Intersect(in ray, vertices, hit.Distance, cullBackFaces, out float t, out float u, out float v))
                return false;

            hit.Distance = t;
            hit.Primitive = primitive;
            hit.Barycentric = new Vector2(u, v);
            return true;
        }
    }

    private static Vector3 CornerNormal(Vector3[] normals, int index, Vector3 fallback)
    {
        if (index <= 0 || index > normals.Length) return fallback;
        Vector3 n = normals[index - 1];
        float length = n.Length();
        return length > 0f ? n / length : fallback;
    }

    private static Vector3 FallbackNormal(Vector3[] normals, int index)
        => CornerNormal(normals, index, new Vector3(0, 1, 0));

    /// <summary>Tangent (+U) and bitangent (+V) of a triangle from its edges and UV deltas.</summary>
    private static (Vector3 Tangent, Vector3 Bitangent) TangentFrame(Vector3 e1, Vector3 e2, Vector2 duv1, Vector2 duv2, Vector3 normal)
    {
        float det = duv1.X * duv2.Y - duv2.X * duv1.Y;
        if (MathF.Abs(det) > 1e-12f)
        {
            float r = 1f / det;
            Vector3 t = (e1 * duv2.Y - e2 * duv1.Y) * r;
            Vector3 b = (e2 * duv1.X - e1 * duv2.X) * r;
            float tl = t.Length(), bl = b.Length();
            if (tl > 0f && bl > 0f) return (t / tl, b / bl);
        }

        Vector3 tangent = SurfaceInput.ArbitraryTangent(normal);
        return (tangent, Vector3.Cross(normal, tangent));
    }
}
