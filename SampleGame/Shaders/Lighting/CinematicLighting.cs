using Neo3dEngine;
using static Neo3dEngine.ShaderMath;
using static Neo3dEngine.ShadingMath;

namespace SampleGame.Shaders;

/// <summary>
/// Stochastic ray tracing: everything <see cref="RaytracedLighting"/> does, plus soft shadows from
/// sized lights (<see cref="Light.Radius"/>), ambient occlusion and glossy reflections on rough surfaces.
/// Uses random rays, so the image has frame-to-frame noise (there is no accumulation yet).
/// </summary>
public struct CinematicLighting() : ILightingShader
{
    public ColorF AmbientColor = new(0.12f, 0.13f, 0.16f);
    public int ShadowSamples = 4;
    public int AoSamples = 4;
    public float AoDistance = 1.2f;
    public int GlossySamples = 3;
    public float Shininess = 64f;
    public float SpecularStrength = 0.5f;

    public readonly ColorF Ambient(in SurfaceData surface)
    {
        // Ambient occlusion: how much of the hemisphere above the point is open. Camera hits only.
        float ao = 1f;
        if (AoSamples > 0 && surface.Depth == 0)
        {
            int open = 0;
            for (int i = 0; i < AoSamples; i++)
            {
                Vector3 dir = CosineHemisphere(surface.Normal, surface.Random(100 + i * 2), surface.Random(101 + i * 2));
                if (!surface.Occluded(dir, AoDistance)) open++;
            }
            ao = (float)open / AoSamples;
        }

        ColorF local = surface.Emission + surface.Albedo * AmbientColor * (ao * surface.Occlusion * (1f - surface.Metallic));
        return RaytracedLighting.SecondaryRays(in surface, local, GlossySamples);
    }

    public readonly ColorF Direct(in SurfaceData surface, in LightSample light)
    {
        float nDotL = Dot(surface.Normal, light.Direction);
        if (nDotL <= 0f) return ColorF.Black;

        float attenuation = Attenuation(in light);
        if (attenuation <= 0f) return ColorF.Black;

        float visibility = SoftVisibility(in surface, in light);
        if (visibility <= 0f) return ColorF.Black;

        return RaytracedLighting.DirectTerm(in surface, in light, nDotL, Shininess, SpecularStrength) * (attenuation * visibility);
    }

    /// <summary>Fraction of the light's area visible from the point (penumbra), by random shadow rays.</summary>
    private readonly float SoftVisibility(in SurfaceData surface, in LightSample light)
    {
        if (!light.CastShadows) return 1f;
        if (light.Radius <= 0f || ShadowSamples <= 1 || surface.Depth > 0) return light.Visibility();

        // Different random stream per light: mix the light's position into the seed.
        uint seed = Hash(surface.Seed ^ FloatBits(light.Position.X * 3f + light.Position.Z) ^ (uint)light.Type);
        int visible = 0;
        for (int i = 0; i < ShadowSamples; i++)
        {
            Vector3 jitter = RandomInSphere(light.Radius, Random01(seed, i * 3), Random01(seed, i * 3 + 1), Random01(seed, i * 3 + 2));
            if (light.Type == LightType.Directional)
            {
                // Sun: Radius is the angular size, jitter the direction.
                Vector3 dir = Normalize(light.Direction + jitter);
                if (!surface.Occluded(dir, float.PositiveInfinity)) visible++;
            }
            else
            {
                Vector3 toLight = light.Position + jitter - surface.Position;
                float distance = Length(toLight);
                if (!surface.Occluded(toLight / distance, distance)) visible++;
            }
        }
        return (float)visible / ShadowSamples;
    }
}
