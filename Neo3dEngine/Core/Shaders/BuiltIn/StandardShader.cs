using static Neo3dEngine.ShaderMath;

namespace Neo3dEngine;

/// <summary>
/// Texture-driven material ("PBR-style" maps). Every map is optional: an unset <see cref="Texture2D"/>
/// samples as white, so the plain value is used. Scalar maps (metallic, roughness, occlusion) read the red
/// channel and multiply the matching value.
/// <code>
/// obj.Material = Material.From(new StandardShader
/// {
///     BaseColorMap = Texture2D.LoadBmp("bricks.bmp", srgb: true),
///     NormalMap = Texture2D.LoadBmp("bricks_normal.bmp"),
///     RoughnessMap = Texture2D.LoadBmp("bricks_rough.bmp"),
/// });
/// </code>
/// What the lighting shader makes of Metallic/Roughness/Occlusion depends on it (see <see cref="SurfaceData"/>).
/// </summary>
public struct StandardShader() : ISurfaceShader
{
    /// <summary>Base color, multiplied with <see cref="BaseColorMap"/>.</summary>
    public ColorF BaseColor = ColorF.White;
    public Texture2D BaseColorMap;

    /// <summary>Tangent-space normal map (OpenGL convention: green = +V). Load it with <c>srgb: false</c>.</summary>
    public Texture2D NormalMap;
    /// <summary>0 = ignore the normal map, 1 = as authored, more = exaggerated.</summary>
    public float NormalStrength = 1f;
    /// <summary>Set for DirectX-style normal maps (green = −V).</summary>
    public bool NormalMapFlipY;

    /// <summary>0 = dielectric, 1 = metal. Multiplied with <see cref="MetallicMap"/> (red channel).</summary>
    public float Metallic;
    public Texture2D MetallicMap;

    /// <summary>0 = polished, 1 = rough. Multiplied with <see cref="RoughnessMap"/> (red channel).</summary>
    public float Roughness = 0.5f;
    public Texture2D RoughnessMap;

    /// <summary>Baked ambient occlusion (red channel), blended in by <see cref="OcclusionStrength"/>.</summary>
    public Texture2D OcclusionMap;
    public float OcclusionStrength = 1f;

    /// <summary>Light the surface emits, multiplied with <see cref="EmissionMap"/>. Black = none.</summary>
    public ColorF Emission = ColorF.Black;
    public Texture2D EmissionMap;

    /// <summary>Mirror reflectance of non-metals (0.04 is typical but costs a reflection ray per hit; 0 = off).</summary>
    public float Reflectivity;

    /// <summary>UV scale and offset applied before sampling any map.</summary>
    public Vector2 Tiling = new(1, 1);
    public Vector2 Offset = new(0, 0);

    public readonly void Surface(in SurfaceInput input, ref SurfaceData surface)
    {
        var uv = new Vector2(input.UV.X * Tiling.X + Offset.X, input.UV.Y * Tiling.Y + Offset.Y);

        surface.Albedo = BaseColor * BaseColorMap.Sample(uv);
        surface.Metallic = Saturate(Metallic * MetallicMap.Sample(uv).R);
        surface.Roughness = Saturate(Roughness * RoughnessMap.Sample(uv).R);
        surface.Occlusion = Mix(1f, OcclusionMap.Sample(uv).R, Saturate(OcclusionStrength));
        surface.Reflectivity = Reflectivity;

        if (Emission.MaxComponent > 0f) surface.Emission = Emission * EmissionMap.Sample(uv);

        if (NormalMap.IsValid && NormalStrength != 0f)
        {
            Vector3 tangentNormal = ShadingMath.UnpackNormal(NormalMap.Sample(uv), NormalStrength, NormalMapFlipY);
            surface.Normal = ShadingMath.TangentToWorld(in input, tangentNormal);
        }
    }
}
