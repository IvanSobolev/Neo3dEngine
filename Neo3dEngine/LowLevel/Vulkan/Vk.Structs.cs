using System.Runtime.InteropServices;

namespace Neo3dEngine.LowLevel;

// Native Vulkan structs. Field order and types mirror vulkan_core.h exactly: the default sequential
// layout with natural alignment is the C layout. VkBool32 = uint, enums = int, flags = uint.
internal static unsafe partial class Vk
{
    [StructLayout(LayoutKind.Sequential)]
    public struct ApplicationInfo
    {
        public int SType;
        public void* PNext;
        public byte* PApplicationName;
        public uint ApplicationVersion;
        public byte* PEngineName;
        public uint EngineVersion;
        public uint ApiVersion;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct InstanceCreateInfo
    {
        public int SType;
        public void* PNext;
        public uint Flags;
        public ApplicationInfo* PApplicationInfo;
        public uint EnabledLayerCount;
        public byte** PpEnabledLayerNames;
        public uint EnabledExtensionCount;
        public byte** PpEnabledExtensionNames;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct ExtensionProperties
    {
        public fixed byte ExtensionName[MaxExtensionNameSize];
        public uint SpecVersion;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct LayerProperties
    {
        public fixed byte LayerName[MaxExtensionNameSize];
        public uint SpecVersion;
        public uint ImplementationVersion;
        public fixed byte Description[MaxDescriptionSize];
    }

    /// <summary>
    /// The leading fields of <c>VkPhysicalDeviceProperties</c>. The full struct (with <c>VkPhysicalDeviceLimits</c>)
    /// is ~830 bytes; we let the driver write it into <see cref="PhysicalDeviceProperties2"/> and read only this head.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct PhysicalDevicePropertiesHead
    {
        public uint ApiVersion;
        public uint DriverVersion;
        public uint VendorId;
        public uint DeviceId;
        public int DeviceType;
        public fixed byte DeviceName[MaxPhysicalDeviceNameSize];
    }

    /// <summary><c>VkPhysicalDeviceProperties2</c> with room for the whole <c>VkPhysicalDeviceProperties</c>.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct PhysicalDeviceProperties2
    {
        public const int PropertiesStorageSize = 1024; // sizeof(VkPhysicalDeviceProperties) is 824 on 64-bit

        public int SType;
        public void* PNext;
        public fixed byte Properties[PropertiesStorageSize];

        public readonly PhysicalDevicePropertiesHead Head
        {
            get { fixed (byte* p = Properties) return *(PhysicalDevicePropertiesHead*)p; }
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct PhysicalDeviceRayTracingPipelinePropertiesKhr
    {
        public int SType;
        public void* PNext;
        public uint ShaderGroupHandleSize;
        public uint MaxRayRecursionDepth;
        public uint MaxShaderGroupStride;
        public uint ShaderGroupBaseAlignment;
        public uint ShaderGroupHandleCaptureReplaySize;
        public uint MaxRayDispatchInvocationCount;
        public uint ShaderGroupHandleAlignment;
        public uint MaxRayHitAttributeSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct QueueFamilyProperties
    {
        public uint QueueFlags;
        public uint QueueCount;
        public uint TimestampValidBits;
        public uint MinImageTransferGranularityWidth;
        public uint MinImageTransferGranularityHeight;
        public uint MinImageTransferGranularityDepth;
    }

    /// <summary><c>VkPhysicalDeviceFeatures2</c>; the 55 Vulkan 1.0 feature flags are kept opaque (none are needed yet).</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct PhysicalDeviceFeatures2
    {
        public const int FeatureCount = 55;

        public int SType;
        public void* PNext;
        public fixed uint Features[FeatureCount];
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct PhysicalDeviceVulkan12Features
    {
        public int SType;
        public void* PNext;
        public uint SamplerMirrorClampToEdge;
        public uint DrawIndirectCount;
        public uint StorageBuffer8BitAccess;
        public uint UniformAndStorageBuffer8BitAccess;
        public uint StoragePushConstant8;
        public uint ShaderBufferInt64Atomics;
        public uint ShaderSharedInt64Atomics;
        public uint ShaderFloat16;
        public uint ShaderInt8;
        public uint DescriptorIndexing;
        public uint ShaderInputAttachmentArrayDynamicIndexing;
        public uint ShaderUniformTexelBufferArrayDynamicIndexing;
        public uint ShaderStorageTexelBufferArrayDynamicIndexing;
        public uint ShaderUniformBufferArrayNonUniformIndexing;
        public uint ShaderSampledImageArrayNonUniformIndexing;
        public uint ShaderStorageBufferArrayNonUniformIndexing;
        public uint ShaderStorageImageArrayNonUniformIndexing;
        public uint ShaderInputAttachmentArrayNonUniformIndexing;
        public uint ShaderUniformTexelBufferArrayNonUniformIndexing;
        public uint ShaderStorageTexelBufferArrayNonUniformIndexing;
        public uint DescriptorBindingUniformBufferUpdateAfterBind;
        public uint DescriptorBindingSampledImageUpdateAfterBind;
        public uint DescriptorBindingStorageImageUpdateAfterBind;
        public uint DescriptorBindingStorageBufferUpdateAfterBind;
        public uint DescriptorBindingUniformTexelBufferUpdateAfterBind;
        public uint DescriptorBindingStorageTexelBufferUpdateAfterBind;
        public uint DescriptorBindingUpdateUnusedWhilePending;
        public uint DescriptorBindingPartiallyBound;
        public uint DescriptorBindingVariableDescriptorCount;
        public uint RuntimeDescriptorArray;
        public uint SamplerFilterMinmax;
        public uint ScalarBlockLayout;
        public uint ImagelessFramebuffer;
        public uint UniformBufferStandardLayout;
        public uint ShaderSubgroupExtendedTypes;
        public uint SeparateDepthStencilLayouts;
        public uint HostQueryReset;
        public uint TimelineSemaphore;
        public uint BufferDeviceAddress;
        public uint BufferDeviceAddressCaptureReplay;
        public uint BufferDeviceAddressMultiDevice;
        public uint VulkanMemoryModel;
        public uint VulkanMemoryModelDeviceScope;
        public uint VulkanMemoryModelAvailabilityVisibilityChains;
        public uint ShaderOutputViewportIndex;
        public uint ShaderOutputLayer;
        public uint SubgroupBroadcastDynamicId;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct PhysicalDeviceAccelerationStructureFeaturesKhr
    {
        public int SType;
        public void* PNext;
        public uint AccelerationStructure;
        public uint AccelerationStructureCaptureReplay;
        public uint AccelerationStructureIndirectBuild;
        public uint AccelerationStructureHostCommands;
        public uint DescriptorBindingAccelerationStructureUpdateAfterBind;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct PhysicalDeviceRayTracingPipelineFeaturesKhr
    {
        public int SType;
        public void* PNext;
        public uint RayTracingPipeline;
        public uint RayTracingPipelineShaderGroupHandleCaptureReplay;
        public uint RayTracingPipelineShaderGroupHandleCaptureReplayMixed;
        public uint RayTracingPipelineTraceRaysIndirect;
        public uint RayTraversalPrimitiveCulling;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct DeviceQueueCreateInfo
    {
        public int SType;
        public void* PNext;
        public uint Flags;
        public uint QueueFamilyIndex;
        public uint QueueCount;
        public float* PQueuePriorities;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct DeviceCreateInfo
    {
        public int SType;
        public void* PNext;
        public uint Flags;
        public uint QueueCreateInfoCount;
        public DeviceQueueCreateInfo* PQueueCreateInfos;
        public uint EnabledLayerCount;
        public byte** PpEnabledLayerNames;
        public uint EnabledExtensionCount;
        public byte** PpEnabledExtensionNames;
        public void* PEnabledFeatures;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct ShaderModuleCreateInfo
    {
        public int SType;
        public void* PNext;
        public uint Flags;
        public nuint CodeSize;
        public uint* PCode;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct DebugUtilsMessengerCreateInfoExt
    {
        public int SType;
        public void* PNext;
        public uint Flags;
        public uint MessageSeverity;
        public uint MessageType;
        public delegate* unmanaged<uint, uint, DebugUtilsMessengerCallbackDataExt*, void*, uint> PfnUserCallback;
        public void* PUserData;
    }

    /// <summary>Leading fields of <c>VkDebugUtilsMessengerCallbackDataEXT</c> (the driver owns the struct, we only read).</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct DebugUtilsMessengerCallbackDataExt
    {
        public int SType;
        public void* PNext;
        public uint Flags;
        public byte* PMessageIdName;
        public int MessageIdNumber;
        public byte* PMessage;
    }

    // ---- Memory and buffers ----

    /// <summary>
    /// <c>VkPhysicalDeviceMemoryProperties</c>: 32 × <c>VkMemoryType</c> {propertyFlags, heapIndex} packed as uint pairs,
    /// then 16 × <c>VkMemoryHeap</c> {size, flags + padding} packed as ulong pairs.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct PhysicalDeviceMemoryProperties
    {
        public uint MemoryTypeCount;
        public fixed uint MemoryTypes[64];
        public uint MemoryHeapCount;
        public fixed ulong MemoryHeaps[32];

        public readonly uint TypeFlags(int index) => MemoryTypes[index * 2];
        public readonly uint TypeHeap(int index) => MemoryTypes[index * 2 + 1];
        public readonly ulong HeapSize(int index) => MemoryHeaps[index * 2];
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct BufferCreateInfo
    {
        public int SType;
        public void* PNext;
        public uint Flags;
        public ulong Size;
        public uint Usage;
        public int SharingMode;
        public uint QueueFamilyIndexCount;
        public uint* PQueueFamilyIndices;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct MemoryRequirements
    {
        public ulong Size;
        public ulong Alignment;
        public uint MemoryTypeBits;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct MemoryAllocateInfo
    {
        public int SType;
        public void* PNext;
        public ulong AllocationSize;
        public uint MemoryTypeIndex;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct MappedMemoryRange
    {
        public int SType;
        public void* PNext;
        public ulong Memory;
        public ulong Offset;
        public ulong Size;
    }

    // ---- Commands and synchronization ----

    [StructLayout(LayoutKind.Sequential)]
    public struct CommandPoolCreateInfo
    {
        public int SType;
        public void* PNext;
        public uint Flags;
        public uint QueueFamilyIndex;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct CommandBufferAllocateInfo
    {
        public int SType;
        public void* PNext;
        public ulong CommandPool;
        public int Level;
        public uint CommandBufferCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct CommandBufferBeginInfo
    {
        public int SType;
        public void* PNext;
        public uint Flags;
        public void* PInheritanceInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct SubmitInfo
    {
        public int SType;
        public void* PNext;
        public uint WaitSemaphoreCount;
        public ulong* PWaitSemaphores;
        public uint* PWaitDstStageMask;
        public uint CommandBufferCount;
        public nint* PCommandBuffers;
        public uint SignalSemaphoreCount;
        public ulong* PSignalSemaphores;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct FenceCreateInfo
    {
        public int SType;
        public void* PNext;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct MemoryBarrier
    {
        public int SType;
        public void* PNext;
        public uint SrcAccessMask;
        public uint DstAccessMask;
    }

    // ---- Descriptors and pipelines ----

    [StructLayout(LayoutKind.Sequential)]
    public struct DescriptorSetLayoutBinding
    {
        public uint Binding;
        public int DescriptorType;
        public uint DescriptorCount;
        public uint StageFlags;
        public ulong* PImmutableSamplers;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct DescriptorSetLayoutCreateInfo
    {
        public int SType;
        public void* PNext;
        public uint Flags;
        public uint BindingCount;
        public DescriptorSetLayoutBinding* PBindings;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct PushConstantRange
    {
        public uint StageFlags;
        public uint Offset;
        public uint Size;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct PipelineLayoutCreateInfo
    {
        public int SType;
        public void* PNext;
        public uint Flags;
        public uint SetLayoutCount;
        public ulong* PSetLayouts;
        public uint PushConstantRangeCount;
        public PushConstantRange* PPushConstantRanges;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct PipelineShaderStageCreateInfo
    {
        public int SType;
        public void* PNext;
        public uint Flags;
        public uint Stage;
        public ulong Module;
        public byte* PName;
        public void* PSpecializationInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct ComputePipelineCreateInfo
    {
        public int SType;
        public void* PNext;
        public uint Flags;
        public PipelineShaderStageCreateInfo Stage;
        public ulong Layout;
        public ulong BasePipelineHandle;
        public int BasePipelineIndex;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct DescriptorPoolSize
    {
        public int Type;
        public uint DescriptorCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct DescriptorPoolCreateInfo
    {
        public int SType;
        public void* PNext;
        public uint Flags;
        public uint MaxSets;
        public uint PoolSizeCount;
        public DescriptorPoolSize* PPoolSizes;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct DescriptorSetAllocateInfo
    {
        public int SType;
        public void* PNext;
        public ulong DescriptorPool;
        public uint DescriptorSetCount;
        public ulong* PSetLayouts;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct DescriptorBufferInfo
    {
        public ulong Buffer;
        public ulong Offset;
        public ulong Range;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct WriteDescriptorSet
    {
        public int SType;
        public void* PNext;
        public ulong DstSet;
        public uint DstBinding;
        public uint DstArrayElement;
        public uint DescriptorCount;
        public int DescriptorType;
        public void* PImageInfo;
        public DescriptorBufferInfo* PBufferInfo;
        public ulong* PTexelBufferView;
    }

    // ---- Buffer device address ----

    [StructLayout(LayoutKind.Sequential)]
    public struct MemoryAllocateFlagsInfo
    {
        public int SType;
        public void* PNext;
        public uint Flags;
        public uint DeviceMask;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct BufferDeviceAddressInfo
    {
        public int SType;
        public void* PNext;
        public ulong Buffer;
    }

    // ---- Acceleration structures (VK_KHR_acceleration_structure) ----

    [StructLayout(LayoutKind.Sequential)]
    public struct AccelerationStructureCreateInfoKhr
    {
        public int SType;
        public void* PNext;
        public uint CreateFlags;
        public ulong Buffer;
        public ulong Offset;
        public ulong Size;
        public int Type;
        public ulong DeviceAddress;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct AccelerationStructureDeviceAddressInfoKhr
    {
        public int SType;
        public void* PNext;
        public ulong AccelerationStructure;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct AccelerationStructureBuildSizesInfoKhr
    {
        public int SType;
        public void* PNext;
        public ulong AccelerationStructureSize;
        public ulong UpdateScratchSize;
        public ulong BuildScratchSize;
    }

    /// <summary><c>VkAccelerationStructureGeometryTrianglesDataKHR</c> (64 bytes, the largest member of the geometry union).</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct AccelerationStructureGeometryTrianglesDataKhr
    {
        public int SType;
        public void* PNext;
        public int VertexFormat;
        public ulong VertexData;   // VkDeviceOrHostAddressConstKHR: device address
        public ulong VertexStride;
        public uint MaxVertex;
        public int IndexType;
        public ulong IndexData;
        public ulong TransformData;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct AccelerationStructureGeometryAabbsDataKhr
    {
        public int SType;
        public void* PNext;
        public ulong Data;
        public ulong Stride;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct AccelerationStructureGeometryInstancesDataKhr
    {
        public int SType;
        public void* PNext;
        public uint ArrayOfPointers;
        public ulong Data;
    }

    /// <summary><c>VkAccelerationStructureGeometryKHR</c>: the geometry data is a C union at offset 24 (64 bytes).</summary>
    [StructLayout(LayoutKind.Explicit, Size = 96)]
    public struct AccelerationStructureGeometryKhr
    {
        [FieldOffset(0)] public int SType;
        [FieldOffset(8)] public void* PNext;
        [FieldOffset(16)] public int GeometryType;
        [FieldOffset(24)] public AccelerationStructureGeometryTrianglesDataKhr Triangles;
        [FieldOffset(24)] public AccelerationStructureGeometryAabbsDataKhr Aabbs;
        [FieldOffset(24)] public AccelerationStructureGeometryInstancesDataKhr Instances;
        [FieldOffset(88)] public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct AccelerationStructureBuildGeometryInfoKhr
    {
        public int SType;
        public void* PNext;
        public int Type;
        public uint Flags;
        public int Mode;
        public ulong SrcAccelerationStructure;
        public ulong DstAccelerationStructure;
        public uint GeometryCount;
        public AccelerationStructureGeometryKhr* PGeometries;
        public AccelerationStructureGeometryKhr** PpGeometries;
        public ulong ScratchData;  // VkDeviceOrHostAddressKHR: device address
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct AccelerationStructureBuildRangeInfoKhr
    {
        public uint PrimitiveCount;
        public uint PrimitiveOffset;
        public uint FirstVertex;
        public uint TransformOffset;
    }

    /// <summary>
    /// <c>VkAccelerationStructureInstanceKHR</c> (64 bytes): 3×4 row-major object → world transform,
    /// then two packed words (24-bit custom index | 8-bit mask, 24-bit SBT record offset | 8-bit flags) and the BLAS address.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct AccelerationStructureInstanceKhr
    {
        public fixed float Transform[12];
        public uint InstanceCustomIndexAndMask;
        public uint SbtRecordOffsetAndFlags;
        public ulong AccelerationStructureReference;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct WriteDescriptorSetAccelerationStructureKhr
    {
        public int SType;
        public void* PNext;
        public uint AccelerationStructureCount;
        public ulong* PAccelerationStructures;
    }

    // ---- Ray tracing pipeline (VK_KHR_ray_tracing_pipeline) ----

    [StructLayout(LayoutKind.Sequential)]
    public struct RayTracingShaderGroupCreateInfoKhr
    {
        public int SType;
        public void* PNext;
        public int Type;
        public uint GeneralShader;
        public uint ClosestHitShader;
        public uint AnyHitShader;
        public uint IntersectionShader;
        public void* PShaderGroupCaptureReplayHandle;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct RayTracingPipelineCreateInfoKhr
    {
        public int SType;
        public void* PNext;
        public uint Flags;
        public uint StageCount;
        public PipelineShaderStageCreateInfo* PStages;
        public uint GroupCount;
        public RayTracingShaderGroupCreateInfoKhr* PGroups;
        public uint MaxPipelineRayRecursionDepth;
        public void* PLibraryInfo;
        public void* PLibraryInterface;
        public void* PDynamicState;
        public ulong Layout;
        public ulong BasePipelineHandle;
        public int BasePipelineIndex;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct StridedDeviceAddressRegionKhr
    {
        public ulong DeviceAddress;
        public ulong Stride;
        public ulong Size;
    }
}
