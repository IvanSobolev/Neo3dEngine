namespace Neo3dEngine;

public class Sphere(Vector3 position, Vector3 localRotate, float r = 1) : GameObject(position, localRotate), IDisplays
{
    private const float MinDistance = 1e-4f;

    public float R = r;

    public Material Material { get; set; } = Material.From(new SolidColorShader(ColorF.White));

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

        // Spherical mapping: U around the Y axis, V from bottom (0) to top (1).
        var uv = new Vector2(
            0.5f + MathF.Atan2(normal.Z, normal.X) / (2f * MathF.PI),
            0.5f + MathF.Asin(Math.Clamp(normal.Y, -1f, 1f)) / MathF.PI);

        return new SurfaceInput(point, normal, uv, ray.RayDirection);
    }
}
