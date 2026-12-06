namespace Neo3dEngine;

/// <summary>
/// Flat, unmanaged snapshot of a <see cref="Light"/> taken once per frame by the ray tracer.
/// This is the per-light record a GPU backend uploads into its light buffer.
/// </summary>
public readonly struct LightData
{
    public readonly LightType Type;
    public readonly Vector3 Position;
    /// <summary>Unit direction the light travels (Directional, Spot).</summary>
    public readonly Vector3 Direction;
    public readonly ColorF Color;
    public readonly float Intensity;
    public readonly float SpotCosOuter;
    public readonly float SpotCosInner;
    public readonly float Radius;
    public readonly bool CastShadows;

    public LightData(Light light)
    {
        Type = light.Type;
        Position = light.Position;
        float length = light.Direction.Length();
        Direction = length > 0f ? light.Direction / length : new Vector3(0, -1, 0);
        Color = light.Color;
        Intensity = light.Intensity;
        float outer = MathF.Max(light.SpotAngle, 1e-3f);
        SpotCosOuter = MathF.Cos(outer);
        SpotCosInner = MathF.Cos(outer * (1f - Math.Clamp(light.SpotSoftness, 0f, 1f)));
        Radius = MathF.Max(light.Radius, 0f);
        CastShadows = light.CastShadows;
    }
}
