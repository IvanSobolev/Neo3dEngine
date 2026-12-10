using Neo3dEngine;
using static Neo3dEngine.ShaderMath;
using static Neo3dEngine.ShadingMath;

namespace SampleGame.Shaders;

/// <summary>
/// Whitted-style ray tracing written entirely as a shader: Fresnel mirror reflections, glass
/// refraction (recursive secondary rays via <see cref="SurfaceData.TraceRay"/>), Blinn-Phong
/// highlights and hard shadows. The engine only supplies the ray-tracing intrinsics.
/// </summary>
public struct RaytracedLighting() : ILightingShader
{
    public ColorF AmbientColor = new(0.04f);
    public float Shininess = 48f;
    public float SpecularStrength = 0.6f;

    public readonly ColorF Ambient(in SurfaceData surface)
    {
        ColorF local = surface.Emission + surface.Albedo * AmbientColor * (surface.Occlusion * (1f - surface.Metallic));
        return SecondaryRays(in surface, local, roughnessSamples: 0);
    }

    public readonly ColorF Direct(in SurfaceData surface, in LightSample light)
    {
        float nDotL = Dot(surface.Normal, light.Direction);
        if (nDotL <= 0f) return ColorF.Black;

        float attenuation = Attenuation(in light);
        if (attenuation <= 0f) return ColorF.Black;

        float visibility = light.Visibility();
        if (visibility <= 0f) return ColorF.Black;

        return DirectTerm(in surface, in light, nDotL, Shininess, SpecularStrength) * (attenuation * visibility);
    }

    /// <summary>
    /// Diffuse + specular of one light. Diffuse is reduced by reflection, transmission and metalness;
    /// roughness widens the highlight; metals tint the highlight with their albedo.
    /// </summary>
    public static ColorF DirectTerm(in SurfaceData surface, in LightSample light, float nDotL, float shininess, float specularStrength)
    {
        float cosView = -Dot(surface.RayDirection, surface.Normal);
        float reflectivity = MirrorReflectivity(in surface);
        float mirror = reflectivity > 0f ? FresnelSchlick(cosView, reflectivity) : 0f;
        float diffuseWeight = (1f - surface.Transmission) * (1f - mirror) * (1f - surface.Metallic);

        ColorF diffuse = surface.Albedo * (nDotL * diffuseWeight);
        float exponent = Mix(shininess, 4f, Saturate(surface.Roughness));
        float specular = BlinnPhong(surface.Normal, light.Direction, surface.RayDirection, exponent) * specularStrength;
        ColorF specularColor = Mix(ColorF.White, surface.Albedo, surface.Metallic) * specular;
        return light.Color * (diffuse + specularColor);
    }

    /// <summary>Mirror reflectance at normal incidence: the material's Reflectivity, raised to 1 for metals.</summary>
    public static float MirrorReflectivity(in SurfaceData surface) => Mix(surface.Reflectivity, 1f, Saturate(surface.Metallic));

    /// <summary>
    /// Adds reflection and refraction to <paramref name="local"/>. With <paramref name="roughnessSamples"/> &gt; 0,
    /// rough surfaces average that many jittered reflection rays (glossy reflections).
    /// </summary>
    public static ColorF SecondaryRays(in SurfaceData surface, ColorF local, int roughnessSamples)
    {
        Vector3 rd = surface.RayDirection;
        float cosView = -Dot(rd, surface.Normal);

        if (surface.Transmission > 0f)
        {
            // Entering or leaving the object? Normals point outward.
            bool inside = cosView < 0f;
            Vector3 n = inside ? -surface.Normal : surface.Normal;
            float c = Abs(cosView);
            float eta = inside ? surface.Ior : 1f / surface.Ior;

            float f0 = (1f - surface.Ior) / (1f + surface.Ior);
            float fresnel = FresnelSchlick(c, f0 * f0);

            Vector3 refracted = Refract(rd, n, eta);
            ColorF transmitted;
            if (refracted == Vector3.Zero)
            {
                fresnel = 1f; // total internal reflection
                transmitted = ColorF.Black;
            }
            else
            {
                transmitted = surface.Trace(refracted) * surface.Albedo;
            }

            ColorF reflected = fresnel > 0.02f ? surface.Trace(Reflect(rd, n)) : ColorF.Black;
            ColorF glass = Mix(transmitted, reflected, fresnel);
            return Mix(local, glass, surface.Transmission);
        }

        float reflectivity = MirrorReflectivity(in surface);
        if (reflectivity > 0f)
        {
            float k = FresnelSchlick(cosView, reflectivity);
            Vector3 mirrorDir = Reflect(rd, surface.Normal);

            ColorF reflected;
            if (roughnessSamples > 0 && surface.Roughness > 0f && surface.Depth == 0)
            {
                ColorF sum = ColorF.Black;
                for (int i = 0; i < roughnessSamples; i++)
                {
                    Vector3 jitter = RandomInSphere(surface.Roughness, surface.Random(i * 3), surface.Random(i * 3 + 1), surface.Random(i * 3 + 2));
                    Vector3 dir = Normalize(mirrorDir + jitter);
                    if (Dot(dir, surface.Normal) <= 0f) dir = mirrorDir;
                    sum += surface.Trace(dir);
                }
                reflected = sum / roughnessSamples;
            }
            else
            {
                reflected = surface.Trace(mirrorDir);
            }

            // Metals tint their reflection with the albedo.
            return local * (1f - k) + reflected * surface.Albedo * k;
        }

        return local;
    }
}
