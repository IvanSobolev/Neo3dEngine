namespace Neo3dEngine;

public enum LightType
{
    /// <summary>Shines in all directions from <see cref="GameObject.Position"/>.</summary>
    Point = 0,
    /// <summary>Infinitely far away (sun): parallel rays along <see cref="Light.Direction"/>, no falloff.</summary>
    Directional = 1,
    /// <summary>Cone from <see cref="GameObject.Position"/> along <see cref="Light.Direction"/>.</summary>
    Spot = 2,
}

/// <summary>
/// A light source. Pure data: how it lights a surface (falloff, cone, shadows) is decided by
/// the scene's lighting shader (<see cref="Scene.Lighting"/>), usually via <see cref="ShadingMath.Attenuation"/>.
/// </summary>
public class Light(Vector3 position, float intensity) : GameObject(position, Vector3.Zero)
{
    public LightType Type = LightType.Point;
    public float Intensity = intensity;
    public ColorF Color = ColorF.White;
    public bool CastShadows = true;

    /// <summary>Direction the light travels (Directional and Spot). Does not need to be normalized.</summary>
    public Vector3 Direction = new Vector3(0, -1, 0);

    /// <summary>Spot: half-angle of the cone, radians.</summary>
    public float SpotAngle = 0.5f;

    /// <summary>Spot: fraction of the cone (0..1) that fades out towards the edge.</summary>
    public float SpotSoftness = 0.3f;

    /// <summary>Physical size of the light. 0 = point-sized (hard shadows); lighting shaders may use it for soft shadows.</summary>
    public float Radius;

    public static Light Directional(Vector3 direction, float intensity) => new(Vector3.Zero, intensity)
    {
        Type = LightType.Directional,
        Direction = direction,
    };

    public static Light Spot(Vector3 position, Vector3 direction, float angle, float intensity) => new(position, intensity)
    {
        Type = LightType.Spot,
        Direction = direction,
        SpotAngle = angle,
    };
}
