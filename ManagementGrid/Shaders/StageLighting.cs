using Neo3dEngine;
using static Neo3dEngine.ShaderMath;
using static Neo3dEngine.ShadingMath;

namespace ManagementGrid.Shaders;

/// <summary>
/// «Сценический» свет: Ламберт + блик Блинна–Фонга, жёсткие тени и одно отражение для блестящих
/// поверхностей (пол отражает светящиеся клетки и фигуры).
/// </summary>
public struct StageLighting() : ILightingShader
{
    public ColorF AmbientColor = new(0.035f);
    public float Shininess = 40f;

    public readonly ColorF Ambient(in SurfaceData surface)
    {
        ColorF local = surface.Emission + surface.Albedo * AmbientColor * surface.Occlusion;
        float reflectivity = Mix(surface.Reflectivity, 1f, surface.Metallic);
        if (reflectivity <= 0f || surface.Depth > 1) return local;

        float k = FresnelSchlick(-Dot(surface.RayDirection, surface.Normal), reflectivity);
        ColorF reflected = surface.Trace(Reflect(surface.RayDirection, surface.Normal));
        ColorF tint = Mix(ColorF.White, surface.Albedo, surface.Metallic);
        return local * (1f - k) + reflected * tint * k;
    }

    public readonly ColorF Direct(in SurfaceData surface, in LightSample light)
    {
        if (light.Intensity <= 0.001f) return ColorF.Black; // выключенный свет не тратит теневой луч

        float nDotL = Dot(surface.Normal, light.Direction);
        if (nDotL <= 0f) return ColorF.Black;

        float attenuation = Attenuation(in light);
        if (attenuation <= 0.001f) return ColorF.Black;

        float visibility = light.Visibility();
        if (visibility <= 0f) return ColorF.Black;

        float specular = BlinnPhong(surface.Normal, light.Direction, surface.RayDirection, Shininess) * 0.5f;
        ColorF diffuse = surface.Albedo * (nDotL * (1f - surface.Metallic));
        ColorF specColor = Mix(ColorF.White, surface.Albedo, surface.Metallic) * specular;
        return light.Color * (diffuse + specColor) * (attenuation * visibility);
    }
}
