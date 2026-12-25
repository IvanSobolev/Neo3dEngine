using System.Runtime.InteropServices;
using System.Text;

namespace Neo3dEngine.LowLevel;

/// <summary>
/// Hand-written Vulkan bindings: only what the backend uses, no third-party packages.
/// Constants and helpers live here, native structs in <c>Vk.Structs.cs</c>.
/// Dispatchable handles (instance, physical device, device, queue) are <see cref="nint"/>,
/// non-dispatchable ones (buffers, memory, messengers, …) are <see cref="ulong"/>, as in the C headers.
/// Entry points are resolved at run time (<see cref="VulkanLibrary"/>, <c>vkGet*ProcAddr</c>) and called
/// through <c>delegate* unmanaged</c> pointers.
/// </summary>
internal static unsafe partial class Vk
{
    public const int Success = 0;
    public const int Incomplete = 5;

    public const uint True = 1;
    public const uint False = 0;

    public const int MaxExtensionNameSize = 256;
    public const int MaxDescriptionSize = 256;
    public const int MaxPhysicalDeviceNameSize = 256;

    public static uint MakeApiVersion(uint major, uint minor, uint patch) => (major << 22) | (minor << 12) | patch;
    public static uint ApiVersionMajor(uint version) => (version >> 22) & 0x7F;
    public static uint ApiVersionMinor(uint version) => (version >> 12) & 0x3FF;
    public static uint ApiVersionPatch(uint version) => version & 0xFFF;
    public static string FormatVersion(uint version) => $"{ApiVersionMajor(version)}.{ApiVersionMinor(version)}.{ApiVersionPatch(version)}";

    /// <summary>The backend targets Vulkan 1.2: buffer device address, descriptor indexing, SPIR-V 1.4 and scalar layout are core there.</summary>
    public static readonly uint RequiredApiVersion = MakeApiVersion(1, 2, 0);

    // VkStructureType
    public const int StructureTypeApplicationInfo = 0;
    public const int StructureTypeInstanceCreateInfo = 1;
    public const int StructureTypeDeviceQueueCreateInfo = 2;
    public const int StructureTypeDeviceCreateInfo = 3;
    public const int StructureTypeSubmitInfo = 4;
    public const int StructureTypeMemoryAllocateInfo = 5;
    public const int StructureTypeMappedMemoryRange = 6;
    public const int StructureTypeFenceCreateInfo = 8;
    public const int StructureTypeBufferCreateInfo = 12;
    public const int StructureTypeShaderModuleCreateInfo = 16;
    public const int StructureTypePipelineShaderStageCreateInfo = 18;
    public const int StructureTypeComputePipelineCreateInfo = 29;
    public const int StructureTypePipelineLayoutCreateInfo = 30;
    public const int StructureTypeDescriptorSetLayoutCreateInfo = 32;
    public const int StructureTypeDescriptorPoolCreateInfo = 33;
    public const int StructureTypeDescriptorSetAllocateInfo = 34;
    public const int StructureTypeWriteDescriptorSet = 35;
    public const int StructureTypeCommandPoolCreateInfo = 39;
    public const int StructureTypeCommandBufferAllocateInfo = 40;
    public const int StructureTypeCommandBufferBeginInfo = 42;
    public const int StructureTypeMemoryBarrier = 46;
    public const int StructureTypeMemoryAllocateFlagsInfo = 1000060000;
    public const int StructureTypeBufferDeviceAddressInfo = 1000244001;
    public const int StructureTypeAccelerationStructureBuildGeometryInfoKhr = 1000150000;
    public const int StructureTypeAccelerationStructureDeviceAddressInfoKhr = 1000150002;
    public const int StructureTypeAccelerationStructureGeometryAabbsDataKhr = 1000150003;
    public const int StructureTypeAccelerationStructureGeometryInstancesDataKhr = 1000150004;
    public const int StructureTypeAccelerationStructureGeometryTrianglesDataKhr = 1000150005;
    public const int StructureTypeAccelerationStructureGeometryKhr = 1000150006;
    public const int StructureTypeWriteDescriptorSetAccelerationStructureKhr = 1000150007;
    public const int StructureTypeRayTracingPipelineCreateInfoKhr = 1000150015;
    public const int StructureTypeRayTracingShaderGroupCreateInfoKhr = 1000150016;
    public const int StructureTypeAccelerationStructureCreateInfoKhr = 1000150017;
    public const int StructureTypeAccelerationStructureBuildSizesInfoKhr = 1000150020;
    public const int StructureTypePhysicalDeviceVulkan12Features = 51;
    public const int StructureTypePhysicalDeviceFeatures2 = 1000059000;
    public const int StructureTypePhysicalDeviceProperties2 = 1000059001;
    public const int StructureTypeDebugUtilsMessengerCallbackDataExt = 1000128003;
    public const int StructureTypeDebugUtilsMessengerCreateInfoExt = 1000128004;
    public const int StructureTypePhysicalDeviceAccelerationStructureFeaturesKhr = 1000150013;
    public const int StructureTypePhysicalDeviceRayTracingPipelineFeaturesKhr = 1000347000;
    public const int StructureTypePhysicalDeviceRayTracingPipelinePropertiesKhr = 1000347001;

    public const ulong WholeSize = ulong.MaxValue;
    public const ulong NoTimeout = ulong.MaxValue;

    // VkBufferUsageFlagBits
    public const uint BufferUsageTransferSrc = 0x1;
    public const uint BufferUsageTransferDst = 0x2;
    public const uint BufferUsageStorageBuffer = 0x20;
    public const uint BufferUsageShaderDeviceAddress = 0x20000;
    public const uint BufferUsageShaderBindingTable = 0x400;
    public const uint BufferUsageAccelerationStructureBuildInput = 0x80000;
    public const uint BufferUsageAccelerationStructureStorage = 0x100000;
    public const uint MemoryAllocateDeviceAddress = 0x2;

    // VkMemoryPropertyFlagBits
    public const uint MemoryPropertyDeviceLocal = 0x1;
    public const uint MemoryPropertyHostVisible = 0x2;
    public const uint MemoryPropertyHostCoherent = 0x4;
    public const uint MemoryPropertyHostCached = 0x8;

    // Commands, stages, access
    public const uint CommandPoolCreateResetCommandBuffer = 0x2;
    public const uint CommandBufferUsageOneTimeSubmit = 0x1;
    public const int CommandBufferLevelPrimary = 0;
    public const int PipelineBindPointCompute = 1;
    public const int PipelineBindPointRayTracing = 1000165000;
    public const uint PipelineStageTransfer = 0x1000;
    public const uint PipelineStageRayTracingShader = 0x200000;
    public const uint PipelineStageAccelerationStructureBuild = 0x2000000;
    public const uint AccessShaderRead = 0x20;
    public const uint AccessTransferWrite = 0x1000;
    public const uint AccessHostWrite = 0x4000;
    public const uint AccessAccelerationStructureRead = 0x200000;
    public const uint AccessAccelerationStructureWrite = 0x400000;
    public const uint PipelineStageComputeShader = 0x800;
    public const uint PipelineStageHost = 0x4000;
    public const uint AccessShaderWrite = 0x40;
    public const uint AccessHostRead = 0x2000;

    // Descriptors and shader stages
    public const int DescriptorTypeStorageBuffer = 7;
    public const uint ShaderStageCompute = 0x20;
    public const uint ShaderStageRaygen = 0x100;
    public const uint ShaderStageAnyHit = 0x200;
    public const uint ShaderStageClosestHit = 0x400;
    public const uint ShaderStageMiss = 0x800;
    public const uint ShaderStageIntersection = 0x1000;
    public const int DescriptorTypeAccelerationStructure = 1000150000;

    // Ray tracing: acceleration structures, pipelines
    public const uint ShaderUnused = ~0u;
    public const int AccelerationStructureTypeTopLevel = 0;
    public const int AccelerationStructureTypeBottomLevel = 1;
    public const int AccelerationStructureBuildTypeDevice = 1;
    public const int BuildAccelerationStructureModeBuild = 0;
    public const uint BuildAccelerationStructurePreferFastTrace = 0x4;
    public const uint BuildAccelerationStructurePreferFastBuild = 0x8;
    public const int GeometryTypeTriangles = 0;
    public const int GeometryTypeAabbs = 1;
    public const int GeometryTypeInstances = 2;
    public const uint GeometryOpaque = 0x1;
    public const uint GeometryInstanceTriangleFacingCullDisable = 0x1;
    public const uint GeometryInstanceTriangleFlipFacing = 0x2;
    public const int FormatR32G32B32Sfloat = 106;
    public const int IndexTypeUint32 = 1;
    public const int RayTracingShaderGroupTypeGeneral = 0;
    public const int RayTracingShaderGroupTypeTrianglesHitGroup = 1;
    public const int RayTracingShaderGroupTypeProceduralHitGroup = 2;

    // VkPhysicalDeviceType
    public const int PhysicalDeviceTypeOther = 0;
    public const int PhysicalDeviceTypeIntegratedGpu = 1;
    public const int PhysicalDeviceTypeDiscreteGpu = 2;
    public const int PhysicalDeviceTypeVirtualGpu = 3;
    public const int PhysicalDeviceTypeCpu = 4;

    // VkQueueFlagBits
    public const uint QueueGraphicsBit = 0x1;
    public const uint QueueComputeBit = 0x2;
    public const uint QueueTransferBit = 0x4;

    // VkDebugUtilsMessageSeverityFlagBitsEXT / VkDebugUtilsMessageTypeFlagBitsEXT
    public const uint DebugSeverityVerbose = 0x1;
    public const uint DebugSeverityInfo = 0x10;
    public const uint DebugSeverityWarning = 0x100;
    public const uint DebugSeverityError = 0x1000;
    public const uint DebugTypeGeneral = 0x1;
    public const uint DebugTypeValidation = 0x2;
    public const uint DebugTypePerformance = 0x4;

    // Extensions and layers
    public const string KhrAccelerationStructure = "VK_KHR_acceleration_structure";
    public const string KhrRayTracingPipeline = "VK_KHR_ray_tracing_pipeline";
    public const string KhrDeferredHostOperations = "VK_KHR_deferred_host_operations";
    public const string ExtDebugUtils = "VK_EXT_debug_utils";
    public const string KhronosValidationLayer = "VK_LAYER_KHRONOS_validation";

    /// <summary>Device extensions the ray tracing backend cannot work without (the rest is core in 1.2).</summary>
    public static readonly string[] RequiredDeviceExtensions =
    [
        KhrAccelerationStructure,
        KhrRayTracingPipeline,
        KhrDeferredHostOperations,
    ];

    /// <summary>Throws with the entry point name and the <c>VkResult</c> name when <paramref name="result"/> is an error.</summary>
    public static void Check(int result, string function)
    {
        if (result < 0) throw new InvalidOperationException($"{function} failed: {ResultName(result)} ({result})");
    }

    public static string ResultName(int result) => result switch
    {
        0 => "VK_SUCCESS",
        1 => "VK_NOT_READY",
        2 => "VK_TIMEOUT",
        5 => "VK_INCOMPLETE",
        -1 => "VK_ERROR_OUT_OF_HOST_MEMORY",
        -2 => "VK_ERROR_OUT_OF_DEVICE_MEMORY",
        -3 => "VK_ERROR_INITIALIZATION_FAILED",
        -4 => "VK_ERROR_DEVICE_LOST",
        -5 => "VK_ERROR_MEMORY_MAP_FAILED",
        -6 => "VK_ERROR_LAYER_NOT_PRESENT",
        -7 => "VK_ERROR_EXTENSION_NOT_PRESENT",
        -8 => "VK_ERROR_FEATURE_NOT_PRESENT",
        -9 => "VK_ERROR_INCOMPATIBLE_DRIVER",
        -10 => "VK_ERROR_TOO_MANY_OBJECTS",
        -11 => "VK_ERROR_FORMAT_NOT_SUPPORTED",
        -13 => "VK_ERROR_UNKNOWN",
        _ => "VkResult",
    };

    public static string DeviceTypeName(int type) => type switch
    {
        PhysicalDeviceTypeIntegratedGpu => "integrated GPU",
        PhysicalDeviceTypeDiscreteGpu => "discrete GPU",
        PhysicalDeviceTypeVirtualGpu => "virtual GPU",
        PhysicalDeviceTypeCpu => "CPU",
        _ => "other",
    };

    /// <summary>Reads a NUL-terminated UTF-8 string from a fixed-size native buffer.</summary>
    public static string ReadFixedString(byte* chars, int maxLength)
    {
        int length = 0;
        while (length < maxLength && chars[length] != 0) length++;
        return Encoding.UTF8.GetString(chars, length);
    }

    /// <summary>
    /// A block of NUL-terminated UTF-8 strings in unmanaged memory plus the <c>const char* const*</c> array
    /// pointing at them (for <c>ppEnabledExtensionNames</c> / <c>ppEnabledLayerNames</c>). Free with <see cref="Dispose"/>.
    /// </summary>
    public readonly struct NativeStringArray : IDisposable
    {
        public readonly byte** Pointers;
        public readonly uint Count;

        public NativeStringArray(IReadOnlyList<string> strings)
        {
            Count = (uint)strings.Count;
            Pointers = Count == 0 ? null : (byte**)NativeMemory.AllocZeroed(Count, (nuint)sizeof(byte*));
            for (int i = 0; i < strings.Count; i++) Pointers[i] = (byte*)Marshal.StringToCoTaskMemUTF8(strings[i]);
        }

        public void Dispose()
        {
            if (Pointers == null) return;
            for (int i = 0; i < Count; i++) Marshal.FreeCoTaskMem((nint)Pointers[i]);
            NativeMemory.Free(Pointers);
        }
    }
}
