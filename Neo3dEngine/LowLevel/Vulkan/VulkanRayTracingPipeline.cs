using System.Runtime.InteropServices;

namespace Neo3dEngine.LowLevel;

/// <summary>
/// A ray tracing pipeline from <see cref="VulkanShaderLibrary"/> modules with its shader binding table and one
/// descriptor set: binding 0 = TLAS, bindings 1..n = storage buffers, all visible to every RT stage; push constants
/// are visible to every stage too. Groups: raygen, then the miss shaders (miss index = position), then the hit
/// groups (SBT record offset = position; a group with an intersection shader is procedural, otherwise triangles).
/// Recursion depth: 1 by default (only raygen traces), more for shaders that trace from closest-hit.
/// </summary>
internal sealed unsafe class VulkanRayTracingPipeline : IDisposable
{
    private const uint AllRayTracingStages = Vk.ShaderStageRaygen | Vk.ShaderStageMiss | Vk.ShaderStageClosestHit
                                             | Vk.ShaderStageAnyHit | Vk.ShaderStageIntersection;

    private readonly VulkanDevice _device;
    private readonly uint _pushConstantSize;
    private ulong _setLayout;
    private ulong _layout;
    private ulong _pipeline;
    private ulong _pool;
    private ulong _set;
    private VulkanBuffer? _sbt;
    private Vk.StridedDeviceAddressRegionKhr _raygenRegion, _missRegion, _hitRegion, _callableRegion;

    public string Name { get; }

    /// <param name="hitGroups">(closest-hit, intersection) module names per hit group; null = none.</param>
    /// <param name="generated">SPIR-V of modules built at run time, by name; other names come from <see cref="VulkanShaderLibrary"/>.</param>
    /// <param name="maxRecursionDepth">How deep shaders nest traceRay (1 = only raygen traces).</param>
    public VulkanRayTracingPipeline(VulkanDevice device, string raygen, string[] miss,
        (string? ClosestHit, string? Intersection)[] hitGroups, int storageBufferCount, int pushConstantSize,
        IReadOnlyDictionary<string, byte[]>? generated = null, uint maxRecursionDepth = 1)
    {
        _device = device;
        Name = raygen;
        _pushConstantSize = (uint)pushConstantSize;

        // Stages: one per distinct module, groups refer to them by index.
        var stageNames = new List<(string Name, uint Stage)> { (raygen, Vk.ShaderStageRaygen) };
        foreach (string m in miss) stageNames.Add((m, Vk.ShaderStageMiss));
        foreach (var group in hitGroups)
        {
            if (group.ClosestHit != null && !stageNames.Contains((group.ClosestHit, Vk.ShaderStageClosestHit)))
                stageNames.Add((group.ClosestHit, Vk.ShaderStageClosestHit));
            if (group.Intersection != null && !stageNames.Contains((group.Intersection, Vk.ShaderStageIntersection)))
                stageNames.Add((group.Intersection, Vk.ShaderStageIntersection));
        }

        var modules = new ulong[stageNames.Count];
        byte* entryPoint = (byte*)Marshal.StringToCoTaskMemUTF8("main");
        try
        {
            CreateLayout(storageBufferCount);

            var stages = stackalloc Vk.PipelineShaderStageCreateInfo[stageNames.Count];
            for (int i = 0; i < stageNames.Count; i++)
            {
                modules[i] = generated != null && generated.TryGetValue(stageNames[i].Name, out byte[]? code)
                    ? device.CreateShaderModule(stageNames[i].Name, code)
                    : device.CreateShaderModule(stageNames[i].Name);
                stages[i] = new Vk.PipelineShaderStageCreateInfo
                {
                    SType = Vk.StructureTypePipelineShaderStageCreateInfo,
                    Stage = stageNames[i].Stage,
                    Module = modules[i],
                    PName = entryPoint,
                };
            }

            int groupCount = 1 + miss.Length + hitGroups.Length;
            var groups = stackalloc Vk.RayTracingShaderGroupCreateInfoKhr[groupCount];
            int g = 0;
            groups[g++] = GeneralGroup(0);
            for (int i = 0; i < miss.Length; i++) groups[g++] = GeneralGroup((uint)(1 + i));
            foreach (var group in hitGroups)
            {
                groups[g++] = new Vk.RayTracingShaderGroupCreateInfoKhr
                {
                    SType = Vk.StructureTypeRayTracingShaderGroupCreateInfoKhr,
                    Type = group.Intersection != null ? Vk.RayTracingShaderGroupTypeProceduralHitGroup : Vk.RayTracingShaderGroupTypeTrianglesHitGroup,
                    GeneralShader = Vk.ShaderUnused,
                    ClosestHitShader = StageIndex(stageNames, group.ClosestHit, Vk.ShaderStageClosestHit),
                    AnyHitShader = Vk.ShaderUnused,
                    IntersectionShader = StageIndex(stageNames, group.Intersection, Vk.ShaderStageIntersection),
                };
            }

            var info = new Vk.RayTracingPipelineCreateInfoKhr
            {
                SType = Vk.StructureTypeRayTracingPipelineCreateInfoKhr,
                StageCount = (uint)stageNames.Count,
                PStages = stages,
                GroupCount = (uint)groupCount,
                PGroups = groups,
                MaxPipelineRayRecursionDepth = maxRecursionDepth,
                Layout = _layout,
                BasePipelineIndex = -1,
            };
            ulong pipeline;
            Vk.Check(device.Api.CreateRayTracingPipelines(device.Handle, 0, 0, 1, &info, null, &pipeline), $"vkCreateRayTracingPipelinesKHR({raygen})");
            _pipeline = pipeline;

            CreateShaderBindingTable(1 + miss.Length, hitGroups.Length, miss.Length);
        }
        catch
        {
            Dispose();
            throw;
        }
        finally
        {
            foreach (ulong module in modules) device.DestroyShaderModule(module);
            Marshal.FreeCoTaskMem((nint)entryPoint);
        }
    }

    /// <summary>Points binding 0 at <paramref name="tlas"/>. Not while a trace is in flight.</summary>
    public void SetAccelerationStructure(VulkanAccelerationStructure tlas)
    {
        ulong handle = tlas.Handle;
        var asInfo = new Vk.WriteDescriptorSetAccelerationStructureKhr
        {
            SType = Vk.StructureTypeWriteDescriptorSetAccelerationStructureKhr,
            AccelerationStructureCount = 1,
            PAccelerationStructures = &handle,
        };
        var write = new Vk.WriteDescriptorSet
        {
            SType = Vk.StructureTypeWriteDescriptorSet,
            PNext = &asInfo,
            DstSet = _set,
            DstBinding = 0,
            DescriptorCount = 1,
            DescriptorType = Vk.DescriptorTypeAccelerationStructure,
        };
        _device.Api.UpdateDescriptorSets(_device.Handle, 1, &write, 0, null);
    }

    /// <summary>Points storage buffer <paramref name="index"/> (binding 1 + index) at the whole of <paramref name="buffer"/>.</summary>
    public void SetStorageBuffer(int index, VulkanBuffer buffer)
    {
        var bufferInfo = new Vk.DescriptorBufferInfo { Buffer = buffer.Handle, Offset = 0, Range = Vk.WholeSize };
        var write = new Vk.WriteDescriptorSet
        {
            SType = Vk.StructureTypeWriteDescriptorSet,
            DstSet = _set,
            DstBinding = (uint)(1 + index),
            DescriptorCount = 1,
            DescriptorType = Vk.DescriptorTypeStorageBuffer,
            PBufferInfo = &bufferInfo,
        };
        _device.Api.UpdateDescriptorSets(_device.Handle, 1, &write, 0, null);
    }

    /// <summary>Records bind + push constants + <c>vkCmdTraceRaysKHR(width, height, 1)</c>.</summary>
    public void TraceRays<TPush>(nint commandBuffer, in TPush pushConstants, uint width, uint height) where TPush : unmanaged
    {
        if (sizeof(TPush) != _pushConstantSize)
            throw new ArgumentException($"{Name}: push constants are {_pushConstantSize} bytes, {typeof(TPush).Name} is {sizeof(TPush)}");

        var api = _device.Api;
        api.CmdBindPipeline(commandBuffer, Vk.PipelineBindPointRayTracing, _pipeline);
        ulong set = _set;
        api.CmdBindDescriptorSets(commandBuffer, Vk.PipelineBindPointRayTracing, _layout, 0, 1, &set, 0, null);
        if (_pushConstantSize > 0)
            fixed (TPush* data = &pushConstants)
                api.CmdPushConstants(commandBuffer, _layout, AllRayTracingStages, 0, _pushConstantSize, data);

        fixed (Vk.StridedDeviceAddressRegionKhr* raygen = &_raygenRegion, missRegion = &_missRegion,
               hit = &_hitRegion, callable = &_callableRegion)
        {
            api.CmdTraceRays(commandBuffer, raygen, missRegion, hit, callable, width, height, 1);
        }
    }

    private void CreateLayout(int storageBufferCount)
    {
        var api = _device.Api;
        int bindingCount = 1 + storageBufferCount;
        var bindings = stackalloc Vk.DescriptorSetLayoutBinding[bindingCount];
        bindings[0] = new Vk.DescriptorSetLayoutBinding
        {
            Binding = 0,
            DescriptorType = Vk.DescriptorTypeAccelerationStructure,
            DescriptorCount = 1,
            StageFlags = AllRayTracingStages,
        };
        for (int i = 1; i < bindingCount; i++)
        {
            bindings[i] = new Vk.DescriptorSetLayoutBinding
            {
                Binding = (uint)i,
                DescriptorType = Vk.DescriptorTypeStorageBuffer,
                DescriptorCount = 1,
                StageFlags = AllRayTracingStages,
            };
        }
        var setLayoutInfo = new Vk.DescriptorSetLayoutCreateInfo
        {
            SType = Vk.StructureTypeDescriptorSetLayoutCreateInfo,
            BindingCount = (uint)bindingCount,
            PBindings = bindings,
        };
        ulong setLayout;
        Vk.Check(api.CreateDescriptorSetLayout(_device.Handle, &setLayoutInfo, null, &setLayout), "vkCreateDescriptorSetLayout");
        _setLayout = setLayout;

        var pushRange = new Vk.PushConstantRange { StageFlags = AllRayTracingStages, Offset = 0, Size = _pushConstantSize };
        var layoutInfo = new Vk.PipelineLayoutCreateInfo
        {
            SType = Vk.StructureTypePipelineLayoutCreateInfo,
            SetLayoutCount = 1,
            PSetLayouts = &setLayout,
            PushConstantRangeCount = _pushConstantSize > 0 ? 1u : 0u,
            PPushConstantRanges = &pushRange,
        };
        ulong layout;
        Vk.Check(api.CreatePipelineLayout(_device.Handle, &layoutInfo, null, &layout), "vkCreatePipelineLayout");
        _layout = layout;

        var poolSizes = stackalloc Vk.DescriptorPoolSize[2];
        poolSizes[0] = new Vk.DescriptorPoolSize { Type = Vk.DescriptorTypeAccelerationStructure, DescriptorCount = 1 };
        poolSizes[1] = new Vk.DescriptorPoolSize { Type = Vk.DescriptorTypeStorageBuffer, DescriptorCount = (uint)Math.Max(storageBufferCount, 1) };
        var poolInfo = new Vk.DescriptorPoolCreateInfo
        {
            SType = Vk.StructureTypeDescriptorPoolCreateInfo,
            MaxSets = 1,
            PoolSizeCount = storageBufferCount > 0 ? 2u : 1u,
            PPoolSizes = poolSizes,
        };
        ulong pool;
        Vk.Check(api.CreateDescriptorPool(_device.Handle, &poolInfo, null, &pool), "vkCreateDescriptorPool");
        _pool = pool;

        var setInfo = new Vk.DescriptorSetAllocateInfo
        {
            SType = Vk.StructureTypeDescriptorSetAllocateInfo,
            DescriptorPool = pool,
            DescriptorSetCount = 1,
            PSetLayouts = &setLayout,
        };
        ulong set;
        Vk.Check(api.AllocateDescriptorSets(_device.Handle, &setInfo, &set), "vkAllocateDescriptorSets");
        _set = set;
    }

    /// <summary>
    /// SBT layout: [raygen][miss × n][hit × m], each region starting at a multiple of shaderGroupBaseAlignment,
    /// records spaced by the handle size rounded up to shaderGroupHandleAlignment.
    /// </summary>
    private void CreateShaderBindingTable(int generalCount, int hitCount, int missCount)
    {
        Vk.PhysicalDeviceRayTracingPipelinePropertiesKhr props = _device.Adapter.RayTracingProperties;
        uint handleSize = props.ShaderGroupHandleSize;
        ulong stride = AlignUp(handleSize, Math.Max(props.ShaderGroupHandleAlignment, 1));
        ulong baseAlign = Math.Max(props.ShaderGroupBaseAlignment, 1);

        ulong raygenSize = AlignUp(stride, baseAlign); // raygen: size must equal stride
        ulong missSize = AlignUp((ulong)missCount * stride, baseAlign);
        ulong hitSize = AlignUp((ulong)hitCount * stride, baseAlign);

        int groupCount = generalCount + hitCount;
        var handles = new byte[groupCount * handleSize];
        fixed (byte* h = handles)
            Vk.Check(_device.Api.GetRayTracingShaderGroupHandles(_device.Handle, _pipeline, 0, (uint)groupCount, (nuint)handles.Length, h),
                "vkGetRayTracingShaderGroupHandlesKHR");

        // Extra base alignment: the buffer's own address is only guaranteed 256-byte aligned by most drivers.
        _sbt = new VulkanBuffer(_device, raygenSize + missSize + hitSize + baseAlign, Vk.BufferUsageShaderBindingTable,
            Vk.MemoryPropertyHostVisible | Vk.MemoryPropertyHostCoherent, deviceAddress: true);
        ulong start = AlignUp(_sbt.DeviceAddress, baseAlign);
        byte* basePtr = (byte*)_sbt.Mapped + (start - _sbt.DeviceAddress);

        fixed (byte* h = handles)
        {
            Buffer.MemoryCopy(h, basePtr, handleSize, handleSize);
            for (int i = 0; i < missCount; i++)
                Buffer.MemoryCopy(h + (1 + i) * handleSize, basePtr + raygenSize + (ulong)i * stride, handleSize, handleSize);
            for (int i = 0; i < hitCount; i++)
                Buffer.MemoryCopy(h + (generalCount + i) * handleSize, basePtr + raygenSize + missSize + (ulong)i * stride, handleSize, handleSize);
        }

        _raygenRegion = new Vk.StridedDeviceAddressRegionKhr { DeviceAddress = start, Stride = raygenSize, Size = raygenSize };
        _missRegion = new Vk.StridedDeviceAddressRegionKhr { DeviceAddress = start + raygenSize, Stride = stride, Size = missSize };
        _hitRegion = new Vk.StridedDeviceAddressRegionKhr { DeviceAddress = start + raygenSize + missSize, Stride = stride, Size = hitSize };
        _callableRegion = default;
    }

    private static Vk.RayTracingShaderGroupCreateInfoKhr GeneralGroup(uint stage) => new()
    {
        SType = Vk.StructureTypeRayTracingShaderGroupCreateInfoKhr,
        Type = Vk.RayTracingShaderGroupTypeGeneral,
        GeneralShader = stage,
        ClosestHitShader = Vk.ShaderUnused,
        AnyHitShader = Vk.ShaderUnused,
        IntersectionShader = Vk.ShaderUnused,
    };

    private static uint StageIndex(List<(string Name, uint Stage)> stages, string? name, uint stage)
        => name == null ? Vk.ShaderUnused : (uint)stages.IndexOf((name, stage));

    private static ulong AlignUp(ulong value, ulong alignment) => (value + alignment - 1) / alignment * alignment;

    public void Dispose()
    {
        var api = _device.Api;
        _sbt?.Dispose();
        _sbt = null;
        if (_pool != 0) api.DestroyDescriptorPool(_device.Handle, _pool, null);
        if (_pipeline != 0) api.DestroyPipeline(_device.Handle, _pipeline, null);
        if (_layout != 0) api.DestroyPipelineLayout(_device.Handle, _layout, null);
        if (_setLayout != 0) api.DestroyDescriptorSetLayout(_device.Handle, _setLayout, null);
        _pool = _pipeline = _layout = _setLayout = _set = 0;
    }
}
