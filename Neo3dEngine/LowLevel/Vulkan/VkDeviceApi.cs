using System.Runtime.InteropServices;

namespace Neo3dEngine.LowLevel;

/// <summary>
/// Device-level Vulkan entry points of one <c>VkDevice</c>, resolved once with <c>vkGetDeviceProcAddr</c>
/// (direct driver calls, no loader trampoline). Fields mirror the C prototypes: handles first, VkResult = int.
/// </summary>
internal sealed unsafe class VkDeviceApi
{
    // Device and queue
    public readonly delegate* unmanaged<nint, void*, void> DestroyDevice;
    public readonly delegate* unmanaged<nint, int> DeviceWaitIdle;
    public readonly delegate* unmanaged<nint, uint, uint, nint*, void> GetDeviceQueue;
    public readonly delegate* unmanaged<nint, uint, Vk.SubmitInfo*, ulong, int> QueueSubmit;

    // Memory and buffers
    public readonly delegate* unmanaged<nint, Vk.BufferCreateInfo*, void*, ulong*, int> CreateBuffer;
    public readonly delegate* unmanaged<nint, ulong, void*, void> DestroyBuffer;
    public readonly delegate* unmanaged<nint, ulong, Vk.MemoryRequirements*, void> GetBufferMemoryRequirements;
    public readonly delegate* unmanaged<nint, Vk.MemoryAllocateInfo*, void*, ulong*, int> AllocateMemory;
    public readonly delegate* unmanaged<nint, ulong, void*, void> FreeMemory;
    public readonly delegate* unmanaged<nint, ulong, ulong, ulong, int> BindBufferMemory;
    public readonly delegate* unmanaged<nint, ulong, ulong, ulong, uint, void**, int> MapMemory;
    public readonly delegate* unmanaged<nint, ulong, void> UnmapMemory;
    public readonly delegate* unmanaged<nint, uint, Vk.MappedMemoryRange*, int> InvalidateMappedMemoryRanges;

    // Commands and synchronization
    public readonly delegate* unmanaged<nint, Vk.CommandPoolCreateInfo*, void*, ulong*, int> CreateCommandPool;
    public readonly delegate* unmanaged<nint, ulong, void*, void> DestroyCommandPool;
    public readonly delegate* unmanaged<nint, Vk.CommandBufferAllocateInfo*, nint*, int> AllocateCommandBuffers;
    public readonly delegate* unmanaged<nint, Vk.CommandBufferBeginInfo*, int> BeginCommandBuffer;
    public readonly delegate* unmanaged<nint, int> EndCommandBuffer;
    public readonly delegate* unmanaged<nint, uint, int> ResetCommandBuffer;
    public readonly delegate* unmanaged<nint, Vk.FenceCreateInfo*, void*, ulong*, int> CreateFence;
    public readonly delegate* unmanaged<nint, ulong, void*, void> DestroyFence;
    public readonly delegate* unmanaged<nint, uint, ulong*, uint, ulong, int> WaitForFences;
    public readonly delegate* unmanaged<nint, uint, ulong*, int> ResetFences;

    // Recorded commands
    public readonly delegate* unmanaged<nint, int, ulong, void> CmdBindPipeline;
    public readonly delegate* unmanaged<nint, int, ulong, uint, uint, ulong*, uint, uint*, void> CmdBindDescriptorSets;
    public readonly delegate* unmanaged<nint, ulong, uint, uint, uint, void*, void> CmdPushConstants;
    public readonly delegate* unmanaged<nint, uint, uint, uint, void> CmdDispatch;
    public readonly delegate* unmanaged<nint, uint, uint, uint, uint, Vk.MemoryBarrier*, uint, void*, uint, void*, void> CmdPipelineBarrier;

    // Shaders, descriptors, pipelines
    public readonly delegate* unmanaged<nint, Vk.ShaderModuleCreateInfo*, void*, ulong*, int> CreateShaderModule;
    public readonly delegate* unmanaged<nint, ulong, void*, void> DestroyShaderModule;
    public readonly delegate* unmanaged<nint, Vk.DescriptorSetLayoutCreateInfo*, void*, ulong*, int> CreateDescriptorSetLayout;
    public readonly delegate* unmanaged<nint, ulong, void*, void> DestroyDescriptorSetLayout;
    public readonly delegate* unmanaged<nint, Vk.PipelineLayoutCreateInfo*, void*, ulong*, int> CreatePipelineLayout;
    public readonly delegate* unmanaged<nint, ulong, void*, void> DestroyPipelineLayout;
    public readonly delegate* unmanaged<nint, ulong, uint, Vk.ComputePipelineCreateInfo*, void*, ulong*, int> CreateComputePipelines;
    public readonly delegate* unmanaged<nint, ulong, void*, void> DestroyPipeline;
    public readonly delegate* unmanaged<nint, Vk.DescriptorPoolCreateInfo*, void*, ulong*, int> CreateDescriptorPool;
    public readonly delegate* unmanaged<nint, ulong, void*, void> DestroyDescriptorPool;
    public readonly delegate* unmanaged<nint, Vk.DescriptorSetAllocateInfo*, ulong*, int> AllocateDescriptorSets;
    public readonly delegate* unmanaged<nint, uint, Vk.WriteDescriptorSet*, uint, void*, void> UpdateDescriptorSets;

    // Buffer device address and copies
    public readonly delegate* unmanaged<nint, Vk.BufferDeviceAddressInfo*, ulong> GetBufferDeviceAddress;

    // Acceleration structures (VK_KHR_acceleration_structure)
    public readonly delegate* unmanaged<nint, Vk.AccelerationStructureCreateInfoKhr*, void*, ulong*, int> CreateAccelerationStructure;
    public readonly delegate* unmanaged<nint, ulong, void*, void> DestroyAccelerationStructure;
    public readonly delegate* unmanaged<nint, int, Vk.AccelerationStructureBuildGeometryInfoKhr*, uint*, Vk.AccelerationStructureBuildSizesInfoKhr*, void> GetAccelerationStructureBuildSizes;
    public readonly delegate* unmanaged<nint, Vk.AccelerationStructureDeviceAddressInfoKhr*, ulong> GetAccelerationStructureDeviceAddress;
    public readonly delegate* unmanaged<nint, uint, Vk.AccelerationStructureBuildGeometryInfoKhr*, Vk.AccelerationStructureBuildRangeInfoKhr**, void> CmdBuildAccelerationStructures;

    // Ray tracing pipeline (VK_KHR_ray_tracing_pipeline)
    public readonly delegate* unmanaged<nint, ulong, ulong, uint, Vk.RayTracingPipelineCreateInfoKhr*, void*, ulong*, int> CreateRayTracingPipelines;
    public readonly delegate* unmanaged<nint, ulong, uint, uint, nuint, void*, int> GetRayTracingShaderGroupHandles;
    public readonly delegate* unmanaged<nint, Vk.StridedDeviceAddressRegionKhr*, Vk.StridedDeviceAddressRegionKhr*, Vk.StridedDeviceAddressRegionKhr*, Vk.StridedDeviceAddressRegionKhr*, uint, uint, uint, void> CmdTraceRays;

    /// <summary>Resolves every entry point; throws naming the first one the driver does not provide.</summary>
    public VkDeviceApi(delegate* unmanaged<nint, byte*, nint> getDeviceProcAddr, nint device)
    {
        DestroyDevice = (delegate* unmanaged<nint, void*, void>)Resolve(getDeviceProcAddr, device, "vkDestroyDevice");
        DeviceWaitIdle = (delegate* unmanaged<nint, int>)Resolve(getDeviceProcAddr, device, "vkDeviceWaitIdle");
        GetDeviceQueue = (delegate* unmanaged<nint, uint, uint, nint*, void>)Resolve(getDeviceProcAddr, device, "vkGetDeviceQueue");
        QueueSubmit = (delegate* unmanaged<nint, uint, Vk.SubmitInfo*, ulong, int>)Resolve(getDeviceProcAddr, device, "vkQueueSubmit");

        CreateBuffer = (delegate* unmanaged<nint, Vk.BufferCreateInfo*, void*, ulong*, int>)Resolve(getDeviceProcAddr, device, "vkCreateBuffer");
        DestroyBuffer = (delegate* unmanaged<nint, ulong, void*, void>)Resolve(getDeviceProcAddr, device, "vkDestroyBuffer");
        GetBufferMemoryRequirements = (delegate* unmanaged<nint, ulong, Vk.MemoryRequirements*, void>)Resolve(getDeviceProcAddr, device, "vkGetBufferMemoryRequirements");
        AllocateMemory = (delegate* unmanaged<nint, Vk.MemoryAllocateInfo*, void*, ulong*, int>)Resolve(getDeviceProcAddr, device, "vkAllocateMemory");
        FreeMemory = (delegate* unmanaged<nint, ulong, void*, void>)Resolve(getDeviceProcAddr, device, "vkFreeMemory");
        BindBufferMemory = (delegate* unmanaged<nint, ulong, ulong, ulong, int>)Resolve(getDeviceProcAddr, device, "vkBindBufferMemory");
        MapMemory = (delegate* unmanaged<nint, ulong, ulong, ulong, uint, void**, int>)Resolve(getDeviceProcAddr, device, "vkMapMemory");
        UnmapMemory = (delegate* unmanaged<nint, ulong, void>)Resolve(getDeviceProcAddr, device, "vkUnmapMemory");
        InvalidateMappedMemoryRanges = (delegate* unmanaged<nint, uint, Vk.MappedMemoryRange*, int>)Resolve(getDeviceProcAddr, device, "vkInvalidateMappedMemoryRanges");

        CreateCommandPool = (delegate* unmanaged<nint, Vk.CommandPoolCreateInfo*, void*, ulong*, int>)Resolve(getDeviceProcAddr, device, "vkCreateCommandPool");
        DestroyCommandPool = (delegate* unmanaged<nint, ulong, void*, void>)Resolve(getDeviceProcAddr, device, "vkDestroyCommandPool");
        AllocateCommandBuffers = (delegate* unmanaged<nint, Vk.CommandBufferAllocateInfo*, nint*, int>)Resolve(getDeviceProcAddr, device, "vkAllocateCommandBuffers");
        BeginCommandBuffer = (delegate* unmanaged<nint, Vk.CommandBufferBeginInfo*, int>)Resolve(getDeviceProcAddr, device, "vkBeginCommandBuffer");
        EndCommandBuffer = (delegate* unmanaged<nint, int>)Resolve(getDeviceProcAddr, device, "vkEndCommandBuffer");
        ResetCommandBuffer = (delegate* unmanaged<nint, uint, int>)Resolve(getDeviceProcAddr, device, "vkResetCommandBuffer");
        CreateFence = (delegate* unmanaged<nint, Vk.FenceCreateInfo*, void*, ulong*, int>)Resolve(getDeviceProcAddr, device, "vkCreateFence");
        DestroyFence = (delegate* unmanaged<nint, ulong, void*, void>)Resolve(getDeviceProcAddr, device, "vkDestroyFence");
        WaitForFences = (delegate* unmanaged<nint, uint, ulong*, uint, ulong, int>)Resolve(getDeviceProcAddr, device, "vkWaitForFences");
        ResetFences = (delegate* unmanaged<nint, uint, ulong*, int>)Resolve(getDeviceProcAddr, device, "vkResetFences");

        CmdBindPipeline = (delegate* unmanaged<nint, int, ulong, void>)Resolve(getDeviceProcAddr, device, "vkCmdBindPipeline");
        CmdBindDescriptorSets = (delegate* unmanaged<nint, int, ulong, uint, uint, ulong*, uint, uint*, void>)Resolve(getDeviceProcAddr, device, "vkCmdBindDescriptorSets");
        CmdPushConstants = (delegate* unmanaged<nint, ulong, uint, uint, uint, void*, void>)Resolve(getDeviceProcAddr, device, "vkCmdPushConstants");
        CmdDispatch = (delegate* unmanaged<nint, uint, uint, uint, void>)Resolve(getDeviceProcAddr, device, "vkCmdDispatch");
        CmdPipelineBarrier = (delegate* unmanaged<nint, uint, uint, uint, uint, Vk.MemoryBarrier*, uint, void*, uint, void*, void>)Resolve(getDeviceProcAddr, device, "vkCmdPipelineBarrier");

        CreateShaderModule = (delegate* unmanaged<nint, Vk.ShaderModuleCreateInfo*, void*, ulong*, int>)Resolve(getDeviceProcAddr, device, "vkCreateShaderModule");
        DestroyShaderModule = (delegate* unmanaged<nint, ulong, void*, void>)Resolve(getDeviceProcAddr, device, "vkDestroyShaderModule");
        CreateDescriptorSetLayout = (delegate* unmanaged<nint, Vk.DescriptorSetLayoutCreateInfo*, void*, ulong*, int>)Resolve(getDeviceProcAddr, device, "vkCreateDescriptorSetLayout");
        DestroyDescriptorSetLayout = (delegate* unmanaged<nint, ulong, void*, void>)Resolve(getDeviceProcAddr, device, "vkDestroyDescriptorSetLayout");
        CreatePipelineLayout = (delegate* unmanaged<nint, Vk.PipelineLayoutCreateInfo*, void*, ulong*, int>)Resolve(getDeviceProcAddr, device, "vkCreatePipelineLayout");
        DestroyPipelineLayout = (delegate* unmanaged<nint, ulong, void*, void>)Resolve(getDeviceProcAddr, device, "vkDestroyPipelineLayout");
        CreateComputePipelines = (delegate* unmanaged<nint, ulong, uint, Vk.ComputePipelineCreateInfo*, void*, ulong*, int>)Resolve(getDeviceProcAddr, device, "vkCreateComputePipelines");
        DestroyPipeline = (delegate* unmanaged<nint, ulong, void*, void>)Resolve(getDeviceProcAddr, device, "vkDestroyPipeline");
        CreateDescriptorPool = (delegate* unmanaged<nint, Vk.DescriptorPoolCreateInfo*, void*, ulong*, int>)Resolve(getDeviceProcAddr, device, "vkCreateDescriptorPool");
        DestroyDescriptorPool = (delegate* unmanaged<nint, ulong, void*, void>)Resolve(getDeviceProcAddr, device, "vkDestroyDescriptorPool");
        AllocateDescriptorSets = (delegate* unmanaged<nint, Vk.DescriptorSetAllocateInfo*, ulong*, int>)Resolve(getDeviceProcAddr, device, "vkAllocateDescriptorSets");
        UpdateDescriptorSets = (delegate* unmanaged<nint, uint, Vk.WriteDescriptorSet*, uint, void*, void>)Resolve(getDeviceProcAddr, device, "vkUpdateDescriptorSets");

        GetBufferDeviceAddress = (delegate* unmanaged<nint, Vk.BufferDeviceAddressInfo*, ulong>)Resolve(getDeviceProcAddr, device, "vkGetBufferDeviceAddress");

        CreateAccelerationStructure = (delegate* unmanaged<nint, Vk.AccelerationStructureCreateInfoKhr*, void*, ulong*, int>)Resolve(getDeviceProcAddr, device, "vkCreateAccelerationStructureKHR");
        DestroyAccelerationStructure = (delegate* unmanaged<nint, ulong, void*, void>)Resolve(getDeviceProcAddr, device, "vkDestroyAccelerationStructureKHR");
        GetAccelerationStructureBuildSizes = (delegate* unmanaged<nint, int, Vk.AccelerationStructureBuildGeometryInfoKhr*, uint*, Vk.AccelerationStructureBuildSizesInfoKhr*, void>)Resolve(getDeviceProcAddr, device, "vkGetAccelerationStructureBuildSizesKHR");
        GetAccelerationStructureDeviceAddress = (delegate* unmanaged<nint, Vk.AccelerationStructureDeviceAddressInfoKhr*, ulong>)Resolve(getDeviceProcAddr, device, "vkGetAccelerationStructureDeviceAddressKHR");
        CmdBuildAccelerationStructures = (delegate* unmanaged<nint, uint, Vk.AccelerationStructureBuildGeometryInfoKhr*, Vk.AccelerationStructureBuildRangeInfoKhr**, void>)Resolve(getDeviceProcAddr, device, "vkCmdBuildAccelerationStructuresKHR");

        CreateRayTracingPipelines = (delegate* unmanaged<nint, ulong, ulong, uint, Vk.RayTracingPipelineCreateInfoKhr*, void*, ulong*, int>)Resolve(getDeviceProcAddr, device, "vkCreateRayTracingPipelinesKHR");
        GetRayTracingShaderGroupHandles = (delegate* unmanaged<nint, ulong, uint, uint, nuint, void*, int>)Resolve(getDeviceProcAddr, device, "vkGetRayTracingShaderGroupHandlesKHR");
        CmdTraceRays = (delegate* unmanaged<nint, Vk.StridedDeviceAddressRegionKhr*, Vk.StridedDeviceAddressRegionKhr*, Vk.StridedDeviceAddressRegionKhr*, Vk.StridedDeviceAddressRegionKhr*, uint, uint, uint, void>)Resolve(getDeviceProcAddr, device, "vkCmdTraceRaysKHR");
    }

    private static nint Resolve(delegate* unmanaged<nint, byte*, nint> getDeviceProcAddr, nint device, string name)
    {
        byte* utf8 = (byte*)Marshal.StringToCoTaskMemUTF8(name);
        try
        {
            nint address = getDeviceProcAddr(device, utf8);
            return address != 0 ? address : throw new InvalidOperationException($"Vulkan device entry point {name} not found");
        }
        finally { Marshal.FreeCoTaskMem((nint)utf8); }
    }
}
