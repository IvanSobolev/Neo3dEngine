using System.Runtime.InteropServices;

namespace Neo3dEngine.LowLevel;

/// <summary>
/// A compute shader from <see cref="VulkanShaderLibrary"/> with its own descriptor set: <c>storageBufferCount</c>
/// storage buffers at bindings 0..n-1 of set 0, plus <c>pushConstantSize</c> bytes of push constants.
/// Bind buffers with <see cref="SetStorageBuffer"/>, then <see cref="Dispatch"/> inside a command buffer.
/// </summary>
internal sealed unsafe class VulkanComputePipeline : IDisposable
{
    private readonly VulkanDevice _device;
    private readonly uint _pushConstantSize;
    private ulong _setLayout;
    private ulong _layout;
    private ulong _pipeline;
    private ulong _pool;
    private ulong _set;

    public string ShaderName { get; }

    public VulkanComputePipeline(VulkanDevice device, string shaderName, int storageBufferCount, int pushConstantSize)
    {
        _device = device;
        ShaderName = shaderName;
        _pushConstantSize = (uint)pushConstantSize;
        var api = device.Api;
        ulong module = 0;
        byte* entryPoint = (byte*)Marshal.StringToCoTaskMemUTF8("main");
        try
        {
            var bindings = stackalloc Vk.DescriptorSetLayoutBinding[Math.Max(storageBufferCount, 1)];
            for (int i = 0; i < storageBufferCount; i++)
            {
                bindings[i] = new Vk.DescriptorSetLayoutBinding
                {
                    Binding = (uint)i,
                    DescriptorType = Vk.DescriptorTypeStorageBuffer,
                    DescriptorCount = 1,
                    StageFlags = Vk.ShaderStageCompute,
                };
            }
            var setLayoutInfo = new Vk.DescriptorSetLayoutCreateInfo
            {
                SType = Vk.StructureTypeDescriptorSetLayoutCreateInfo,
                BindingCount = (uint)storageBufferCount,
                PBindings = bindings,
            };
            ulong setLayout;
            Vk.Check(api.CreateDescriptorSetLayout(device.Handle, &setLayoutInfo, null, &setLayout), "vkCreateDescriptorSetLayout");
            _setLayout = setLayout;

            var pushRange = new Vk.PushConstantRange { StageFlags = Vk.ShaderStageCompute, Offset = 0, Size = _pushConstantSize };
            var layoutInfo = new Vk.PipelineLayoutCreateInfo
            {
                SType = Vk.StructureTypePipelineLayoutCreateInfo,
                SetLayoutCount = 1,
                PSetLayouts = &setLayout,
                PushConstantRangeCount = _pushConstantSize > 0 ? 1u : 0u,
                PPushConstantRanges = &pushRange,
            };
            ulong layout;
            Vk.Check(api.CreatePipelineLayout(device.Handle, &layoutInfo, null, &layout), "vkCreatePipelineLayout");
            _layout = layout;

            module = device.CreateShaderModule(shaderName);
            var pipelineInfo = new Vk.ComputePipelineCreateInfo
            {
                SType = Vk.StructureTypeComputePipelineCreateInfo,
                Stage = new Vk.PipelineShaderStageCreateInfo
                {
                    SType = Vk.StructureTypePipelineShaderStageCreateInfo,
                    Stage = Vk.ShaderStageCompute,
                    Module = module,
                    PName = entryPoint,
                },
                Layout = layout,
                BasePipelineIndex = -1,
            };
            ulong pipeline;
            Vk.Check(api.CreateComputePipelines(device.Handle, 0, 1, &pipelineInfo, null, &pipeline), $"vkCreateComputePipelines({shaderName})");
            _pipeline = pipeline;

            if (storageBufferCount > 0)
            {
                var poolSize = new Vk.DescriptorPoolSize { Type = Vk.DescriptorTypeStorageBuffer, DescriptorCount = (uint)storageBufferCount };
                var poolInfo = new Vk.DescriptorPoolCreateInfo
                {
                    SType = Vk.StructureTypeDescriptorPoolCreateInfo,
                    MaxSets = 1,
                    PoolSizeCount = 1,
                    PPoolSizes = &poolSize,
                };
                ulong pool;
                Vk.Check(api.CreateDescriptorPool(device.Handle, &poolInfo, null, &pool), "vkCreateDescriptorPool");
                _pool = pool;

                var setInfo = new Vk.DescriptorSetAllocateInfo
                {
                    SType = Vk.StructureTypeDescriptorSetAllocateInfo,
                    DescriptorPool = pool,
                    DescriptorSetCount = 1,
                    PSetLayouts = &setLayout,
                };
                ulong set;
                Vk.Check(api.AllocateDescriptorSets(device.Handle, &setInfo, &set), "vkAllocateDescriptorSets");
                _set = set;
            }
        }
        catch
        {
            Dispose();
            throw;
        }
        finally
        {
            // The pipeline keeps its own copy of the code: the module is only needed during creation.
            device.DestroyShaderModule(module);
            Marshal.FreeCoTaskMem((nint)entryPoint);
        }
    }

    /// <summary>Points binding <paramref name="binding"/> at the whole of <paramref name="buffer"/>. Not while a dispatch is in flight.</summary>
    public void SetStorageBuffer(int binding, VulkanBuffer buffer)
    {
        var bufferInfo = new Vk.DescriptorBufferInfo { Buffer = buffer.Handle, Offset = 0, Range = Vk.WholeSize };
        var write = new Vk.WriteDescriptorSet
        {
            SType = Vk.StructureTypeWriteDescriptorSet,
            DstSet = _set,
            DstBinding = (uint)binding,
            DescriptorCount = 1,
            DescriptorType = Vk.DescriptorTypeStorageBuffer,
            PBufferInfo = &bufferInfo,
        };
        _device.Api.UpdateDescriptorSets(_device.Handle, 1, &write, 0, null);
    }

    /// <summary>Records bind + push constants + <c>vkCmdDispatch(groupsX, groupsY, groupsZ)</c> into <paramref name="commandBuffer"/>.</summary>
    public void Dispatch<TPush>(nint commandBuffer, in TPush pushConstants, uint groupsX, uint groupsY, uint groupsZ = 1)
        where TPush : unmanaged
    {
        if (sizeof(TPush) != _pushConstantSize)
            throw new ArgumentException($"{ShaderName}: push constants are {_pushConstantSize} bytes, {typeof(TPush).Name} is {sizeof(TPush)}");

        var api = _device.Api;
        api.CmdBindPipeline(commandBuffer, Vk.PipelineBindPointCompute, _pipeline);
        if (_set != 0)
        {
            ulong set = _set;
            api.CmdBindDescriptorSets(commandBuffer, Vk.PipelineBindPointCompute, _layout, 0, 1, &set, 0, null);
        }
        if (_pushConstantSize > 0)
            fixed (TPush* data = &pushConstants)
                api.CmdPushConstants(commandBuffer, _layout, Vk.ShaderStageCompute, 0, _pushConstantSize, data);
        api.CmdDispatch(commandBuffer, groupsX, groupsY, groupsZ);
    }

    public void Dispose()
    {
        var api = _device.Api;
        // Destroying the pool frees the set allocated from it.
        if (_pool != 0) api.DestroyDescriptorPool(_device.Handle, _pool, null);
        if (_pipeline != 0) api.DestroyPipeline(_device.Handle, _pipeline, null);
        if (_layout != 0) api.DestroyPipelineLayout(_device.Handle, _layout, null);
        if (_setLayout != 0) api.DestroyDescriptorSetLayout(_device.Handle, _setLayout, null);
        _pool = _pipeline = _layout = _setLayout = _set = 0;
    }
}
