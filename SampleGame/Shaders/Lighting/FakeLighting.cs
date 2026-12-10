using Neo3dEngine;
using static Neo3dEngine.ShaderMath;
using static Neo3dEngine.ShadingMath;

namespace SampleGame.Shaders;

/// <summary>
/// Cheap "looks like ray tracing" lighting. Reflections sample a fake environment (a procedural sky in
/// <see cref="Environment"/>) instead of the scene, the way games used environment maps before RT.
/// Glass shows what is behind it through one straight, slightly bent ray (like alpha blending — no
/// reflection/refraction tree), tinted by its real thickness, with a fake Fresnel reflection rim.
/// Shadows are optional (one any-hit ray per light). Away from glass the cost is close to <see cref="LambertLighting"/>.
/// </summary>
public struct FakeLighting() : ILightingShader
{
    /// <summary>Fake environment: what reflections and glass "see". Match it to the scene sky for a believable look.</summary>
    public GradientSky Environment = new();
    /// <summary>Ambient strength: hemisphere light taken from <see cref="Environment"/> (sky above, ground below).</summary>
    public float AmbientStrength = 0.25f;
    /// <summary>How strongly the environment shows in reflections (0..1).</summary>
    public float ReflectionStrength = 1f;
    public float Shininess = 48f;
    public float SpecularStrength = 0.6f;
    /// <summary>Cast shadow rays. Off = the cheapest mode: no rays at all besides the camera ray.</summary>
    public bool Shadows = false;
    /// <summary>How much glass darkens and tints towards its centre, where it is "thicker".</summary>
    public float GlassThickness = 1.5f;
    /// <summary>
    /// Glass shows the objects behind it: one straight ray per glass pixel (like alpha blending), never split
    /// into reflection/refraction trees. Off = glass shows only the fake environment, zero rays.
    /// </summary>
    public bool SeeThrough = true;
    /// <summary>How much the see-through ray bends towards real refraction (0 = straight, 1 = physical).</summary>
    public float Distortion = 0.35f;

    public readonly ColorF Ambient(in SurfaceData surface)
    {
        Vector3 rd = surface.RayDirection;
        Vector3 n = surface.Normal;
        float cosView = -Dot(rd, n);

        // Hemisphere ambient: the environment straight above/below the normal, desaturated towards the horizon.
        ColorF sky = Environment.Background(n, surface.Time);
        ColorF local = surface.Emission + surface.Albedo * sky * (AmbientStrength * surface.Occlusion * (1f - surface.Metallic));

        if (surface.Transmission > 0f)
            return Mix(local, FakeGlass(in surface, cosView), surface.Transmission);

        float reflectivity = Mix(surface.Reflectivity, 1f, Saturate(surface.Metallic));
        if (reflectivity <= 0f) return local;

        float k = FresnelSchlick(Abs(cosView), reflectivity) * ReflectionStrength;
        ColorF reflected = FakeReflection(in surface, Reflect(rd, n));
        return local * (1f - k) + reflected * surface.Albedo * k;
    }

    public readonly ColorF Direct(in SurfaceData surface, in LightSample light)
    {
        // Inside faces of glass are only passed through.
        if (surface.Transmission > 0f && Dot(surface.RayDirection, surface.Normal) > 0f) return ColorF.Black;

        float nDotL = Dot(surface.Normal, light.Direction);
        if (nDotL <= 0f) return ColorF.Black;

        float attenuation = Attenuation(in light);
        if (attenuation <= 0f) return ColorF.Black;

        float cosView = Abs(Dot(surface.RayDirection, surface.Normal));
        float reflectivity = Mix(surface.Reflectivity, 1f, Saturate(surface.Metallic));
        float mirror = reflectivity > 0f ? FresnelSchlick(cosView, reflectivity) : 0f;
        float diffuseWeight = (1f - surface.Transmission) * (1f - mirror) * (1f - surface.Metallic);

        // Glossier surfaces get a tighter, brighter highlight: it stands in for "the light seen in the mirror".
        float gloss = Max(Max(reflectivity, surface.Transmission), 0.2f) * (1f - Saturate(surface.Roughness));
        float exponent = Mix(8f, Shininess * 4f, gloss);
        float specular = BlinnPhong(surface.Normal, light.Direction, surface.RayDirection, exponent) * SpecularStrength * (0.5f + gloss * 1.5f);
        ColorF specularColor = Mix(ColorF.White, surface.Albedo, surface.Metallic) * specular;

        ColorF result = light.Color * (surface.Albedo * (nDotL * diffuseWeight) + specularColor) * attenuation;
        if (Shadows && light.Visibility() <= 0f) return ColorF.Black;
        return result;
    }

    /// <summary>
    /// Environment along a reflected direction. Roughness blurs it by bending the lookup towards the normal
    /// (a rough surface reflects a wider, flatter patch of sky).
    /// </summary>
    private readonly ColorF FakeReflection(in SurfaceData surface, Vector3 direction)
    {
        float roughness = Saturate(surface.Roughness);
        if (roughness > 0f) direction = Normalize(Mix(direction, surface.Normal, roughness * 0.7f));
        ColorF env = Environment.Background(direction, surface.Time);

        // Fake contact: reflections that point down "hit the floor" — darken them so mirrors are not lit from below.
        float down = Saturate(-direction.Y);
        return env * (1f - down * 0.6f);
    }

    /// <summary>
    /// Glass without refraction rays: the environment seen through a bent direction, tinted by the albedo
    /// more at the centre (looking through more glass) than at the edges, plus a Fresnel reflection rim.
    /// </summary>
    private readonly ColorF FakeGlass(in SurfaceData surface, float cosView)
    {
        Vector3 rd = surface.RayDirection;
        bool inside = cosView < 0f;
        bool seeThrough = SeeThrough && surface.Depth < MaxSeeThroughDepth;

        // Back face (leaving the object): no refraction, no tint, no reflection — just keep going straight.
        // The front face already applied all of that.
        if (inside && seeThrough) return surface.Trace(rd);

        Vector3 n = inside ? -surface.Normal : surface.Normal;
        float c = Abs(cosView);
        float ior = Max(surface.Ior, 1.0001f);
        Vector3 refracted = Refract(rd, n, inside ? ior : 1f / ior);

        ColorF transmitted;
        float thickness;
        if (seeThrough)
        {
            // One straight "alpha blend" ray, only slightly bent: shows what is really behind the glass.
            // It is never split (no reflection rays, no total internal reflection), so the cost stays flat.
            Vector3 dir = refracted == Vector3.Zero ? rd : Normalize(Mix(rd, refracted, Distortion));
            TraceResult behind = surface.TraceRay(dir);
            transmitted = behind.Color;
            // The ray stops at the back face first, so its distance is the real thickness of the glass.
            thickness = (behind.Hit ? Min(behind.Distance, 4f) : c) * GlassThickness;
        }
        else
        {
            // No ray at all: the environment through an exaggerated refraction.
            Vector3 bent = refracted == Vector3.Zero ? Reflect(rd, n) : Normalize(rd + (refracted - rd) * 2f);
            transmitted = Environment.Background(bent, surface.Time);
            // Path length through a sphere-like object ~ facing: centre = thick, rim = thin.
            thickness = c * GlassThickness;
        }

        ColorF tint = new(Pow(surface.Albedo.R, thickness), Pow(surface.Albedo.G, thickness), Pow(surface.Albedo.B, thickness));
        transmitted *= tint;

        float f0 = (1f - ior) / (1f + ior);
        float fresnel = FresnelSchlick(c, f0 * f0);
        ColorF reflected = FakeReflection(in surface, Reflect(rd, n));
        return Mix(transmitted, reflected, Saturate(fresnel * ReflectionStrength));
    }

    /// <summary>Camera ray → glass front → glass back → what is behind; deeper glass layers fall back to the fake environment.</summary>
    private const int MaxSeeThroughDepth = 3;
}
