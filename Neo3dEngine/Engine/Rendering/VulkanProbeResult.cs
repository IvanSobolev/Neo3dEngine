using System.Text;

namespace Neo3dEngine;

/// <summary>Outcome of <see cref="VulkanProbe.Run"/>: which GPUs Vulkan sees and whether the ray tracing backend can start.</summary>
/// <param name="Success">True when a ray tracing capable device was created and the GPU test pattern matched C#.</param>
/// <param name="SelectedDevice">Name of the device the GPU backend would use; null on failure.</param>
/// <param name="Adapters">One line per physical device: name, type, Vulkan version, ray tracing status.</param>
/// <param name="Shaders">Embedded SPIR-V shaders (checked by the driver on success).</param>
/// <param name="ComputeCheck">Result of rendering the GPU test pattern and comparing it with C#; null if not run.</param>
/// <param name="SceneCheck">Result of tracing a test scene on the GPU and comparing hits and colors with the CPU tracer; null if not run.</param>
/// <param name="Error">Why the backend cannot start; null on success.</param>
public sealed record VulkanProbeResult(bool Success, string? SelectedDevice, IReadOnlyList<string> Adapters, IReadOnlyList<string> Shaders, string? ComputeCheck, string? SceneCheck, string? ShadingCheck, string? Error)
{
    public override string ToString()
    {
        var text = new StringBuilder();
        text.AppendLine("Vulkan devices:");
        if (Adapters.Count == 0) text.AppendLine("  (none)");
        foreach (string adapter in Adapters) text.Append("  ").AppendLine(adapter);
        text.AppendLine($"SPIR-V shaders ({Shaders.Count}): {string.Join(", ", Shaders)}");
        if (ComputeCheck != null) text.AppendLine(ComputeCheck);
        if (SceneCheck != null) text.AppendLine(SceneCheck);
        if (ShadingCheck != null) text.AppendLine(ShadingCheck);
        text.Append(Success ? $"GPU ray tracing backend: available, would use {SelectedDevice}" : $"GPU ray tracing backend: unavailable ({Error})");
        return text.ToString();
    }
}
