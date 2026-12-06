using Neo3dEngine;
using static Neo3dEngine.ShaderMath;

namespace SampleGame.Shaders;

/// <summary>
/// Ray-traced lighting written entirely as a shader, outside the engine:
/// Fresnel-weighted mirror reflections (recursive secondary rays via <see cref="SurfaceData.Trace"/>),
/// Blinn-Phong highlights and hard shadows. The engine only supplies the ray-tracing intrinsics.
/// Enable with <c>Lighting = LightingModel.From(new RaytracedLighting());</c>
/// </summary>
public struct RaytracedLighting() : ILightingShader
{
    public ColorF AmbientColor = new(0.03f);
    public float Shininess = 48f;
    public float SpecularStrength = 0.6f;

    public readonly ColorF Ambient(in SurfaceData surface)
    {
        float k = Fresnel(in surface);
        ColorF color = surface.Emission + surface.Albedo * AmbientColor * (1f - k);

        if (k > 0.001f)
        {
            // Mirror bounce: shade whatever the reflected ray sees (it runs this shader again).
            Vector3 reflected = Reflect(surface.RayDirection, surface.Normal);
            color += surface.Trace(reflected) * k;
        }
        return color;
    }

    public readonly ColorF Direct(in SurfaceData surface, in LightSample light)
    {
        float nDotL = Dot(surface.Normal, light.Direction);
        if (nDotL <= 0f) return ColorF.Black;

        float visibility = light.Visibility();
        if (visibility <= 0f) return ColorF.Black;

        float attenuation = light.Intensity / (light.Distance * light.Distance + 1f);

        // Diffuse part shrinks as the surface becomes more mirror-like (energy goes to the reflection).
        ColorF diffuse = surface.Albedo * (nDotL * (1f - Fresnel(in surface)));

        // Blinn-Phong highlight: the reflection of the point light itself.
        Vector3 halfway = Normalize(light.Direction - surface.RayDirection);
        float specular = Pow(Max(Dot(surface.Normal, halfway), 0f), Shininess) * SpecularStrength;

        return light.Color * (diffuse + new ColorF(specular)) * (attenuation * visibility);
    }

    /// <summary>Schlick's Fresnel: surfaces reflect more at grazing angles. 0 for non-reflective materials.</summary>
    private static float Fresnel(in SurfaceData surface)
    {
        float r0 = surface.Reflectivity;
        if (r0 <= 0f) return 0f;

        float cosTheta = Saturate(-Dot(surface.RayDirection, surface.Normal));
        return r0 + (1f - r0) * Pow(1f - cosTheta, 5f);
    }
}

/// <summary>Mirror-like material for <see cref="RaytracedLighting"/>.</summary>
public struct MirrorShader(ColorF tint, float reflectivity) : ISurfaceShader
{
    public ColorF Tint = tint;
    public float Reflectivity = reflectivity;

    public readonly void Surface(in SurfaceInput input, ref SurfaceData surface)
    {
        surface.Albedo = Tint;
        surface.Reflectivity = Reflectivity;
    }
}
