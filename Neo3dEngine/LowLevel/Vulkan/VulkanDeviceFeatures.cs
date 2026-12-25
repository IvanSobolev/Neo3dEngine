namespace Neo3dEngine.LowLevel;

/// <summary>
/// The feature structs the ray tracing backend queries and enables. Used both to read what a device supports
/// (<see cref="VulkanInstance.QueryFeatures"/>) and to build the <c>pNext</c> chain of <c>vkCreateDevice</c>.
/// <c>PNext</c> fields are kept null here; the chain is linked on the stack right before the native call.
/// </summary>
internal struct VulkanDeviceFeatures
{
    public Vk.PhysicalDeviceVulkan12Features Vulkan12;
    public Vk.PhysicalDeviceAccelerationStructureFeaturesKhr AccelerationStructure;
    public Vk.PhysicalDeviceRayTracingPipelineFeaturesKhr RayTracingPipeline;

    /// <summary>All features off, structure types set.</summary>
    public static VulkanDeviceFeatures Empty() => new()
    {
        Vulkan12 = new() { SType = Vk.StructureTypePhysicalDeviceVulkan12Features },
        AccelerationStructure = new() { SType = Vk.StructureTypePhysicalDeviceAccelerationStructureFeaturesKhr },
        RayTracingPipeline = new() { SType = Vk.StructureTypePhysicalDeviceRayTracingPipelineFeaturesKhr },
    };

    /// <summary>
    /// What the backend turns on: buffer device addresses (acceleration structure inputs, shader binding table),
    /// bindless textures (<c>sampler2D[]</c> indexed by <c>Texture2D.Id</c>), scalar block layout (shader parameter
    /// structs keep the C# layout: <c>vec3</c> = 12 bytes, see docs/gpu-backend.md §4) and ray tracing itself.
    /// </summary>
    public static VulkanDeviceFeatures Required()
    {
        var f = Empty();
        f.Vulkan12.BufferDeviceAddress = Vk.True;
        f.Vulkan12.DescriptorIndexing = Vk.True;
        f.Vulkan12.RuntimeDescriptorArray = Vk.True;
        f.Vulkan12.ShaderSampledImageArrayNonUniformIndexing = Vk.True;
        f.Vulkan12.DescriptorBindingPartiallyBound = Vk.True;
        f.Vulkan12.DescriptorBindingVariableDescriptorCount = Vk.True;
        f.Vulkan12.ScalarBlockLayout = Vk.True;
        f.AccelerationStructure.AccelerationStructure = Vk.True;
        f.RayTracingPipeline.RayTracingPipeline = Vk.True;
        return f;
    }
}
