namespace Neo3dEngine.LowLevel;

/// <summary>
/// Operations the shader translator (<see cref="IlShaderTranslator"/>) emits directly as SPIR-V: buffer reads, ray
/// tracing built-ins, payload access and <c>OpTraceRayKHR</c>. C# code written for the GPU
/// (<see cref="GpuShadingProgram"/>, <see cref="GpuShaderRuntime"/>) calls them; they cannot run on the CPU.
/// Scene buffer = binding 2 (per frame), geometry buffer = binding 3 (meshes and textures), both arrays of 32-bit words.
/// </summary>
internal static class GpuIntrinsics
{
    private static NotSupportedException CpuCall() => new("GPU intrinsic called on the CPU");

    public static int SceneInt(int index) => throw CpuCall();
    public static float SceneFloat(int index) => throw CpuCall();
    /// <summary>Reads a struct stored with <see cref="GpuStructLayout"/> starting at word <paramref name="index"/>.</summary>
    public static T SceneLoad<T>(int index) where T : unmanaged => throw CpuCall();

    public static int GeometryInt(int index) => throw CpuCall();
    public static float GeometryFloat(int index) => throw CpuCall();
    public static T GeometryLoad<T>(int index) where T : unmanaged => throw CpuCall();

    /// <summary><c>gl_InstanceCustomIndexEXT</c>: index of the hit display in the frame's display list.</summary>
    public static int InstanceIndex() => throw CpuCall();
    /// <summary><c>gl_PrimitiveID</c>: hit triangle.</summary>
    public static int PrimitiveIndex() => throw CpuCall();
    /// <summary><c>gl_HitTEXT</c> (closest hit) / <c>gl_RayTmaxEXT</c>.</summary>
    public static float HitT() => throw CpuCall();
    /// <summary>Triangle hit attribute: weights of vertex 1 and 2.</summary>
    public static Vector2 Barycentrics() => throw CpuCall();
    public static Vector3 WorldRayOrigin() => throw CpuCall();
    public static Vector3 WorldRayDirection() => throw CpuCall();

    /// <summary>Bounce depth of the incoming radiance ray (0 = camera ray).</summary>
    public static int PayloadDepth() => throw CpuCall();
    /// <summary>Random seed of the incoming radiance ray.</summary>
    public static uint PayloadSeed() => throw CpuCall();
    /// <summary>Writes the result of the incoming radiance ray.</summary>
    public static void SetPayload(ColorF color, float distance, bool hit) => throw CpuCall();

    /// <summary>Traces a radiance ray (miss shader 0); read the result with <see cref="RadianceColor"/> etc.</summary>
    public static void TraceRadiance(Vector3 origin, Vector3 direction, float maxDistance, int depth, uint seed) => throw CpuCall();
    public static ColorF RadianceColor() => throw CpuCall();
    public static float RadianceDistance() => throw CpuCall();
    public static bool RadianceHit() => throw CpuCall();

    /// <summary>Any-hit shadow query (miss shader 1, no closest-hit shader): true if something is closer than <paramref name="maxDistance"/>.</summary>
    public static bool TraceShadow(Vector3 origin, Vector3 direction, float maxDistance) => throw CpuCall();
}
