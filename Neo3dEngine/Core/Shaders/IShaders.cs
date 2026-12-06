namespace Neo3dEngine;

// Shader authoring rules — they keep a shader translatable to GLSL for a future GPU backend,
// so the same C# source runs on both the CPU and the GPU:
//  * a shader is a struct; its public fields are its parameters (uniforms) and must be
//    plain values: float, int, bool, Vector2, Vector3, ColorF;
//  * use ShaderMath functions (GLSL semantics) instead of Math/MathF and `%`;
//  * no allocations, no class references, no virtual/interface calls, no static mutable state;
//  * shaders run in parallel for many pixels: never write to fields from shader code.

/// <summary>
/// Material shader: decides what a surface looks like (albedo, normal, emission).
/// Runs once per pixel, for the closest hit only. Wrap it with <see cref="Material.From{T}"/>.
/// </summary>
public interface ISurfaceShader
{
    void Surface(in SurfaceInput input, ref SurfaceData surface);
}

/// <summary>
/// Lighting model of a scene: turns surface data and lights into the final color.
/// Final color = <see cref="Ambient"/> + sum of <see cref="Direct"/> over all lights.
/// Wrap it with <see cref="LightingModel.From{T}"/> and assign to <see cref="Scene.Lighting"/>.
/// </summary>
public interface ILightingShader
{
    /// <summary>Light that does not depend on scene lights (ambient, emission). Called once per pixel.</summary>
    ColorF Ambient(in SurfaceData surface);

    /// <summary>Contribution of one light. Called once per light per pixel.</summary>
    ColorF Direct(in SurfaceData surface, in LightSample light);
}
