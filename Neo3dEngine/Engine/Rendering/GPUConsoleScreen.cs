using Neo3dEngine.LowLevel;

namespace Neo3dEngine;

/// <summary>
/// Console screen rendered by the Vulkan backend. Throws when Vulkan or a ray tracing capable GPU is missing
/// (check with <see cref="VulkanProbe.Run"/>, or fall back to <see cref="CPUConsoleScreen"/>).
/// Work in progress: scene tracing is not on the GPU yet, it shows a test pattern (see docs/gpu-backend.md).
/// </summary>
public class GPUConsoleScreen() : ConsoleScreen(new GpuRayTracer());
