using Neo3dEngine.LowLevel;

namespace Neo3dEngine;

public class Object3d : GameObject, IDisplays
{
    private readonly Triangle[] _faces;

    private readonly Vector3[] _localVertices;
    private readonly Vector3[] _worldVertices;
    private readonly Vector3[] _localNormals;   // one per face
    private readonly Vector3[] _worldNormals;   // one per face
    private readonly float _boundingRadius;

    public Material Material { get; set; } = Material.From(new SolidColorShader(ColorF.White));

    public Object3d(Vector3[] vertex, Vector3[] normals, FacingInfo[] facingInfos) : base(Vector3.Zero, Vector3.Zero)
    {
        _localVertices = vertex;
        _worldVertices = new Vector3[vertex.Length];

        foreach (var v in _localVertices)
        {
            _boundingRadius = MathF.Max(_boundingRadius, v.Length());
        }

        _faces = new Triangle[facingInfos.Length];
        _localNormals = new Vector3[facingInfos.Length];
        _worldNormals = new Vector3[facingInfos.Length];
        for (int i = 0; i < facingInfos.Length; i++)
        {
            var f = facingInfos[i];
            _faces[i] = new Triangle(f.Vertex1 - 1, f.Vertex2 - 1, f.Vertex3 - 1);
            _localNormals[i] = normals[f.NormalIndex - 1];
        }

        UpdateGeometry();
    }

    /// <summary>Recomputes world vertices and normals. Call after changing Position or rotation.</summary>
    public void UpdateGeometry()
    {
        Vector3 totalRot = LocalRotate + GlobalRotate;

        for (int i = 0; i < _localVertices.Length; i++)
        {
            _worldVertices[i] = _localVertices[i].Rotate(totalRot) + Position;
        }

        for (int i = 0; i < _localNormals.Length; i++)
        {
            _worldNormals[i] = _localNormals[i].Rotate(totalRot).Norm();
        }
    }

    public bool Intersect(in Ray ray, ref RayHit hit)
    {
        // Bounding-sphere early-out (ray direction is unit length).
        Vector3 l = Position - ray.RayStart;
        float tca = l * ray.RayDirection;
        float d2 = l * l - tca * tca;
        float r2 = _boundingRadius * _boundingRadius;
        if (d2 > r2) return false;

        float thc = MathF.Sqrt(r2 - d2);
        if (tca + thc < 0 || tca - thc > hit.Distance) return false;

        bool found = false;
        for (int i = 0; i < _faces.Length; i++)
        {
            if (_faces[i].Intersect(in ray, _worldVertices, hit.Distance, out float t, out float u, out float v))
            {
                hit.Distance = t;
                hit.Primitive = i;
                hit.Barycentric = new Vector2(u, v);
                found = true;
            }
        }

        if (found) hit.Object = this;
        return found;
    }

    public SurfaceInput GetSurface(in Ray ray, in RayHit hit)
    {
        return new SurfaceInput(
            ray.GetIntersectionPoint(hit.Distance),
            _worldNormals[hit.Primitive],
            hit.Barycentric,
            ray.RayDirection);
    }
}
