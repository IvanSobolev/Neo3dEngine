namespace Neo3dEngine.LowLevel;

/// <summary>
/// A physical device as seen by <see cref="VulkanInstance.EnumerateAdapters"/>: identity, capabilities and
/// what (if anything) prevents the ray tracing backend from using it.
/// </summary>
internal sealed class VulkanAdapter
{
    public required nint Handle { get; init; }
    public required string Name { get; init; }
    public required int DeviceType { get; init; }
    public required uint ApiVersion { get; init; }
    public required uint VendorId { get; init; }
    public required uint DeviceId { get; init; }
    /// <summary>Queue family with compute support used for ray tracing dispatches and transfers; -1 if none.</summary>
    public required int ComputeQueueFamily { get; init; }
    public required IReadOnlySet<string> Extensions { get; init; }
    /// <summary>Empty when the device can run the backend, else human-readable reasons.</summary>
    public required IReadOnlyList<string> Missing { get; init; }
    public required Vk.PhysicalDeviceRayTracingPipelinePropertiesKhr RayTracingProperties { get; init; }

    public bool IsSuitable => Missing.Count == 0;
    public string TypeName => Vk.DeviceTypeName(DeviceType);

    /// <summary>Higher is better; suitable devices always beat unsuitable ones, discrete beats integrated.</summary>
    public int Score => (IsSuitable ? 1000 : 0) + DeviceType switch
    {
        Vk.PhysicalDeviceTypeDiscreteGpu => 100,
        Vk.PhysicalDeviceTypeIntegratedGpu => 50,
        Vk.PhysicalDeviceTypeVirtualGpu => 25,
        _ => 0,
    };

    public override string ToString()
    {
        string status = IsSuitable
            ? $"ray tracing OK (recursion {RayTracingProperties.MaxRayRecursionDepth}, handle {RayTracingProperties.ShaderGroupHandleSize} B)"
            : "unsuitable: " + string.Join("; ", Missing);
        return $"{Name} [{TypeName}, Vulkan {Vk.FormatVersion(ApiVersion)}] {status}";
    }
}
