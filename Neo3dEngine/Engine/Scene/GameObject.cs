namespace Neo3dEngine;

/// <summary>
/// Something placed in the world. Change <see cref="Position"/> / <see cref="LocalRotate"/> /
/// <see cref="GlobalRotate"/> freely in <c>Scene.Update</c>: the renderer picks the new transform up
/// at the start of every frame (<see cref="SyncTransform"/>), no manual update call is needed.
/// </summary>
public abstract class GameObject(Vector3 position, Vector3 localRotate)
{
    public Vector3 Position = position;

    /// <summary>Euler rotation (radians) about the object's own axes, applied first.</summary>
    public Vector3 LocalRotate = localRotate;

    /// <summary>Euler rotation (radians) applied after <see cref="LocalRotate"/>, e.g. to turn the object around the world axes.</summary>
    public Vector3 GlobalRotate = Vector3.Zero;

    /// <summary>
    /// Local → world rotation: <see cref="LocalRotate"/> first, then <see cref="GlobalRotate"/>.
    /// The two are composed as rotations, not added as angles.
    /// </summary>
    public Matrix3 Rotation => Matrix3.FromEuler(GlobalRotate) * Matrix3.FromEuler(LocalRotate);

    /// <summary>
    /// Called by the renderer on the game thread once per frame, before rendering starts: objects cache
    /// whatever their render-thread code needs (rotation matrices, world bounds) from the public fields.
    /// </summary>
    internal virtual void SyncTransform() { }
}
