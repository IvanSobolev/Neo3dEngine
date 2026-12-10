namespace Neo3dEngine;

// Shader authoring rules. They keep a shader translatable to GLSL, so the same C# source can
// run on the CPU (CpuRayTracer) and, later, on the GPU (a Vulkan ray tracer):
//  * a shader is an `unmanaged` struct (enforced by the compiler through Material.From etc.);
//    its public fields are its parameters (GPU: uniform/storage buffer data).
//    Allowed field types: float, int, uint, bool, enums, Vector2, Vector3, ColorF, Texture2D;
//  * use ShaderMath / ShadingMath (GLSL semantics) instead of Math/MathF and `%`;
//  * engine intrinsics: SurfaceData.TraceRay / Trace / Occluded, LightSample.Visibility,
//    Texture2D.Sample, ShaderMath.Random01 with surface.Seed;
//  * no allocations, no class references, no virtual/interface calls, no static mutable state,
//    no recursion (bounces go through TraceRay);
//  * shaders run in parallel for many pixels: never write to the shader's own fields.

/// <summary>
/// Material shader (GPU: closest-hit, first half): decides what a surface looks like —
/// albedo, normal, emission and material hints. Runs once per shaded hit.
/// Wrap it with <see cref="Material.From{T}"/>.
/// </summary>
public interface ISurfaceShader
{
    void Surface(in SurfaceInput input, ref SurfaceData surface);
}
