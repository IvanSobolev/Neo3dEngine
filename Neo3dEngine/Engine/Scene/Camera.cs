namespace Neo3dEngine;

/// <summary>
/// Looks along +X; <c>LocalRotate.Z</c> is the pitch and <c>LocalRotate.Y</c> the yaw (X is ignored).
/// </summary>
public class Camera(Vector3 position, Vector3 localRotate) : GameObject(position, localRotate), ICamera
{
    // Cached on the game thread (SyncTransform) so per-pixel ray generation does no trigonometry.
    private Matrix3 _basis = BasisFor(localRotate);
    private Vector3 _origin = position;

    /// <summary>Camera rotation as of the last frame start (raygen: direction = basis × (3, v, u), normalized).</summary>
    internal Matrix3 Basis => _basis;
    /// <summary>Camera position as of the last frame start.</summary>
    internal Vector3 Origin => _origin;

    public Ray GetRayForUv(Vector2 uv)
    {
        Vector3 direction = _basis.Transform(new Vector3(3, uv.Y, uv.X));
        return new Ray(_origin, direction.Norm());
    }

    internal override void SyncTransform()
    {
        _basis = BasisFor(LocalRotate);
        _origin = Position;
    }

    /// <summary>Pitch about Z first, then yaw about Y.</summary>
    private static Matrix3 BasisFor(Vector3 rotate)
        => Matrix3.FromEuler(new Vector3(0, rotate.Y, 0)) * Matrix3.FromEuler(new Vector3(0, 0, rotate.Z));
}
