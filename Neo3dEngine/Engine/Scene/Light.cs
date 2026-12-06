namespace Neo3dEngine;

/// <summary>
/// Point light. Pure data: how it lights a surface (falloff, angle, shadows) is decided by
/// the scene's lighting shader (<see cref="Scene.Lighting"/>).
/// </summary>
public class Light(Vector3 position, float intensity) : GameObject(position, Vector3.Zero)
{
    public float Intensity = intensity;
    public ColorF Color = ColorF.White;
    public bool CastShadows = true;
}
