namespace Neo3dEngine;

/// <summary>Analytic sphere. Rotation turns its texture mapping (UVs and tangents); the shape itself is unaffected.</summary>
public class Sphere(Vector3 position, Vector3 localRotate, float r = 1) : GameObject(position, localRotate), IDisplays
{
    private const float MinDistance = 1e-4f;

    public float R = r;

    // Rotation snapshot for the UV mapping (SyncTransform, game thread).
    private Matrix3 _rotation = Matrix3.FromEuler(localRotate);

    public Material Material { get; set; } = Material.From(new SolidColorShader(ColorF.White));

    public Aabb Bounds => new(Position - new Vector3(R), Position + new Vector3(R));

    internal override void SyncTransform() => _rotation = Rotation;

    public bool Intersect(in Ray ray, ref RayHit hit)
    {
        Vector3 oc = ray.RayStart - Position;
        float a = ray.RayDirection * ray.RayDirection;
        float halfB = oc * ray.RayDirection;
        float c = oc * oc - R * R;

        float discriminant = halfB * halfB - a * c;
        if (discriminant < 0) return false;

        float sqrtD = MathF.Sqrt(discriminant);
        float t = (-halfB - sqrtD) / a;
        if (t <= MinDistance) t = (-halfB + sqrtD) / a; // ray starts inside the sphere
        if (t <= MinDistance || t >= hit.Distance) return false;

        hit.Distance = t;
        hit.Object = this;
        hit.Primitive = 0;
        return true;
    }

    public SurfaceInput GetSurface(in Ray ray, in RayHit hit)
    {
        Vector3 point = ray.GetIntersectionPoint(hit.Distance);
        Vector3 normal = (point - Position) / R;
        Vector3 local = _rotation.TransformTransposed(normal);

        // Spherical mapping in local space: U around the Y axis, V from bottom (0) to top (1).
        var uv = new Vector2(
            0.5f + MathF.Atan2(local.Z, local.X) / (2f * MathF.PI),
            0.5f + MathF.Asin(Math.Clamp(local.Y, -1f, 1f)) / MathF.PI);

        // +U runs around the Y axis; at the poles it is undefined, pick any perpendicular.
        var around = new Vector3(-local.Z, 0, local.X);
        float length = around.Length();
        Vector3 tangent = length > 1e-6f
            ? _rotation.Transform(around / length)
            : SurfaceInput.ArbitraryTangent(normal);

        return new SurfaceInput(point, normal, normal, tangent, Vector3.Cross(tangent, normal), uv, ray.RayDirection);
    }
}
