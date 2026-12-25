using static Neo3dEngine.LowLevel.GpuIntrinsics;
using static Neo3dEngine.LowLevel.GpuSceneLayout;

namespace Neo3dEngine.LowLevel;

/// <summary>
/// The GPU ray tracing stages that run the scene's C# shaders, written in C# and translated to SPIR-V per shader
/// combination by <see cref="ShaderModuleCompiler"/>. They mirror <see cref="CpuRayTracer"/>: the closest-hit entries
/// rebuild what <c>GetSurface</c> computes (<see cref="Object3d"/>, <see cref="Sphere"/>), then run the surface shader,
/// the lighting shader's Ambient once and Direct per light; the miss entry runs the background shader.
/// </summary>
internal static class GpuShadingProgram
{
    /// <summary>Closest hit on a triangle mesh (Object3d.GetSurface on the GPU).</summary>
    public static void MeshClosestHit<TSurface, TLighting>()
        where TSurface : unmanaged, ISurfaceShader
        where TLighting : unmanaged, ILightingShader
    {
        int record = SceneInt(HeaderDisplays) + InstanceIndex() * DisplayWords;
        Matrix3 rotation = SceneLoad<Matrix3>(record + DisplayRotation);
        int face = SceneInt(record + DisplayMesh) + PrimitiveIndex() * FaceWords;

        Vector2 barycentric = Barycentrics();
        float u = barycentric.X, v = barycentric.Y, w = 1f - u - v;

        Vector2 uv0 = GeometryLoad<Vector2>(face + FaceUvs);
        Vector2 uv1 = GeometryLoad<Vector2>(face + FaceUvs + 2);
        Vector2 uv2 = GeometryLoad<Vector2>(face + FaceUvs + 4);
        var uv = new Vector2(
            uv0.X * w + uv1.X * u + uv2.X * v,
            uv0.Y * w + uv1.Y * u + uv2.Y * v);

        Vector3 shading = GeometryLoad<Vector3>(face + FaceCornerNormals) * w
                          + GeometryLoad<Vector3>(face + FaceCornerNormals + 3) * u
                          + GeometryLoad<Vector3>(face + FaceCornerNormals + 6) * v;

        Vector3 direction = WorldRayDirection();
        float distance = HitT();
        var input = new SurfaceInput(
            WorldRayOrigin() + direction * distance,
            rotation.Transform(shading).Norm(),
            rotation.Transform(GeometryLoad<Vector3>(face + FaceNormal)),
            rotation.Transform(GeometryLoad<Vector3>(face + FaceTangent)),
            rotation.Transform(GeometryLoad<Vector3>(face + FaceBitangent)),
            uv,
            direction);
        Shade<TSurface, TLighting>(in input, record, distance);
    }

    /// <summary>Closest hit on a sphere (Sphere.GetSurface on the GPU); the hit itself comes from <c>sphere.rint</c>.</summary>
    public static void SphereClosestHit<TSurface, TLighting>()
        where TSurface : unmanaged, ISurfaceShader
        where TLighting : unmanaged, ILightingShader
    {
        int record = SceneInt(HeaderDisplays) + InstanceIndex() * DisplayWords;
        Matrix3 rotation = SceneLoad<Matrix3>(record + DisplayRotation);
        Vector3 center = SceneLoad<Vector3>(record + DisplayPosition);
        float radius = SceneFloat(record + DisplayRadius);

        Vector3 direction = WorldRayDirection();
        float distance = HitT();
        Vector3 point = WorldRayOrigin() + direction * distance;
        Vector3 normal = (point - center) / radius;
        Vector3 local = rotation.TransformTransposed(normal);

        var uv = new Vector2(
            0.5f + MathF.Atan2(local.Z, local.X) / (2f * MathF.PI),
            0.5f + MathF.Asin(Math.Clamp(local.Y, -1f, 1f)) / MathF.PI);

        var around = new Vector3(-local.Z, 0, local.X);
        float length = around.Length();
        Vector3 tangent = length > 1e-6f
            ? rotation.Transform(around / length)
            : SurfaceInput.ArbitraryTangent(normal);

        var input = new SurfaceInput(point, normal, normal, tangent, Vector3.Cross(tangent, normal), uv, direction);
        Shade<TSurface, TLighting>(in input, record, distance);
    }

    /// <summary>Radiance miss: the background shader.</summary>
    public static void BackgroundMiss<TBackground>() where TBackground : unmanaged, IBackgroundShader
    {
        TBackground background = SceneLoad<TBackground>(SceneInt(HeaderBackground));
        ColorF color = background.Background(WorldRayDirection(), SceneFloat(HeaderTime));
        SetPayload(color, float.PositiveInfinity, false);
    }

    /// <summary>CpuRayTracer.Shade: surface shader, then Ambient once and Direct per light.</summary>
    private static void Shade<TSurface, TLighting>(in SurfaceInput hit, int record, float distance)
        where TSurface : unmanaged, ISurfaceShader
        where TLighting : unmanaged, ILightingShader
    {
        SurfaceInput input = hit.WithFrame(SceneFloat(HeaderTime), PayloadSeed());
        TSurface material = SceneLoad<TSurface>(SceneInt(record + DisplayMaterial));
        var surface = new SurfaceData(in input, null, PayloadDepth());
        material.Surface(in input, ref surface);

        TLighting lighting = SceneLoad<TLighting>(SceneInt(HeaderLighting));
        ColorF color = lighting.Ambient(in surface);

        float side = input.GeometricNormal * input.RayDirection <= 0f ? 1f : -1f;
        Vector3 shadowOrigin = input.Position + input.GeometricNormal * (CpuRayTracer.SurfaceBias * side);
        int lightCount = SceneInt(HeaderLightCount), lights = SceneInt(HeaderLights);
        for (int i = 0; i < lightCount; i++)
        {
            LightData light = SceneLoad<LightData>(lights + i * LightWords);
            Vector3 toward;
            float lightDistance;
            if (light.Type == LightType.Directional)
            {
                toward = -light.Direction;
                lightDistance = float.PositiveInfinity;
            }
            else
            {
                Vector3 toLight = light.Position - surface.Position;
                lightDistance = toLight.Length();
                if (lightDistance <= 0f) continue;
                toward = toLight / lightDistance;
            }

            var sample = new LightSample(in light, toward, lightDistance, null, shadowOrigin);
            color += lighting.Direct(in surface, in sample);
        }

        SetPayload(color, distance, true);
    }
}
