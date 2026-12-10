using System.Runtime.CompilerServices;
using static Neo3dEngine.ShaderMath;

namespace Neo3dEngine;

/// <summary>
/// Reusable lighting building blocks for lighting shaders. Plain shader math (GLSL-translatable),
/// kept here so every lighting model treats light types the same way.
/// </summary>
public static class ShadingMath
{
    /// <summary>
    /// How much of a light reaches the surface, before the angle term and shadows:
    /// intensity × distance falloff <c>1 / (d² + 1)</c> (none for directional) × spot cone.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Attenuation(in LightSample light)
    {
        float attenuation = light.Type == LightType.Directional
            ? light.Intensity
            : light.Intensity / (light.Distance * light.Distance + 1f);

        if (light.Type == LightType.Spot)
        {
            float cosAngle = -Dot(light.Direction, light.SpotDirection);
            attenuation *= SmoothStep(light.SpotCosOuter, light.SpotCosInner, cosAngle);
        }
        return attenuation;
    }

    /// <summary>Schlick's Fresnel: reflectance at angle with cosine <paramref name="cosTheta"/>, base reflectance <paramref name="f0"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float FresnelSchlick(float cosTheta, float f0)
    {
        float m = 1f - Saturate(cosTheta);
        float m2 = m * m;
        return f0 + (1f - f0) * (m2 * m2 * m);
    }

    /// <summary>Blinn-Phong highlight for unit normal, unit direction to light and the incoming ray direction.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float BlinnPhong(Vector3 normal, Vector3 toLight, Vector3 rayDirection, float shininess)
    {
        Vector3 halfway = Normalize(toLight - rayDirection);
        return Pow(Max(Dot(normal, halfway), 0f), shininess);
    }

    /// <summary>
    /// Decodes a tangent-space normal-map texel (RGB 0..1 → XYZ −1..1). <paramref name="strength"/> scales the
    /// bumps (0 = flat, 1 = as authored). <paramref name="flipY"/> for DirectX-style maps (green = down).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector3 UnpackNormal(ColorF texel, float strength, bool flipY)
    {
        float x = (texel.R * 2f - 1f) * strength;
        float y = (texel.G * 2f - 1f) * strength * (flipY ? -1f : 1f);
        float z = Max(texel.B * 2f - 1f, 1e-3f);
        return Normalize(new Vector3(x, y, z));
    }

    /// <summary>
    /// Tangent space → world space around the surface's shading normal: X follows +U, Y follows +V, Z is the
    /// normal. The tangent frame is re-orthogonalized against <c>input.Normal</c> (smooth normals bend it).
    /// </summary>
    public static Vector3 TangentToWorld(in SurfaceInput input, Vector3 tangentSpace)
    {
        Vector3 n = input.Normal;
        Vector3 t = input.Tangent - n * Dot(n, input.Tangent);
        float tLength = Length(t);
        t = tLength > 1e-6f ? t / tLength : SurfaceInput.ArbitraryTangent(n);

        // Keep the handedness the UVs define (mirrored UVs flip the bitangent).
        Vector3 b = Cross(n, t);
        if (Dot(b, input.Bitangent) < 0f) b = -b;

        return Normalize(t * tangentSpace.X + b * tangentSpace.Y + n * tangentSpace.Z);
    }

    /// <summary>Perceived brightness of a color.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Luminance(ColorF c) => c.R * 0.2126f + c.G * 0.7152f + c.B * 0.0722f;

    /// <summary>
    /// Random unit vector in the hemisphere around <paramref name="normal"/>, cosine-weighted
    /// (more samples near the normal). <paramref name="u1"/>, <paramref name="u2"/> are random numbers in [0, 1).
    /// </summary>
    public static Vector3 CosineHemisphere(Vector3 normal, float u1, float u2)
    {
        float r = Sqrt(u1);
        float phi = 2f * Pi * u2;
        Vector3 tangent = Normalize(Cross(Abs(normal.Y) < 0.99f ? new Vector3(0, 1, 0) : new Vector3(1, 0, 0), normal));
        Vector3 bitangent = Cross(normal, tangent);
        return Normalize(tangent * (r * Cos(phi)) + bitangent * (r * Sin(phi)) + normal * Sqrt(Max(0f, 1f - u1)));
    }

    /// <summary>Random point offset inside a sphere of radius <paramref name="radius"/> (u1..u3 in [0, 1)).</summary>
    public static Vector3 RandomInSphere(float radius, float u1, float u2, float u3)
    {
        float z = u1 * 2f - 1f;
        float phi = 2f * Pi * u2;
        float r = Sqrt(Max(0f, 1f - z * z));
        float scale = radius * Pow(u3, 1f / 3f);
        return new Vector3(r * Cos(phi), r * Sin(phi), z) * scale;
    }
}
