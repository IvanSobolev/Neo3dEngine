namespace Neo3dEngine;

/// <summary>
/// A rendering backend: turns a scene into a buffer of colors, one per output cell.
/// Implementations: <c>CpuRayTracer</c> (managed, multi-threaded). A future GPU (Vulkan) ray tracer
/// implements the same contract with the same shaders, so screens do not care which one runs.
/// The contract every backend must honour is described in docs/gpu-backend.md.
/// </summary>
public interface IRayTracer : IDisposable
{
    /// <summary>Short name for overlays/logs, e.g. "CPU".</summary>
    string Name { get; }

    /// <summary>
    /// Renders <paramref name="scene"/> into <paramref name="target"/> (row-major, <c>Width × Height</c>,
    /// first row = top). Called from the game thread; the scene is not modified during the call.
    /// </summary>
    void Render(Scene scene, in RenderView view, ColorF[] target);
}
