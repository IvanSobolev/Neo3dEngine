namespace Neo3dEngine.LowLevel;

/// <summary>
/// One reusable primary command buffer plus a fence: <see cref="Begin"/> → record → <see cref="SubmitAndWait"/>.
/// The renderer works one frame at a time (the screen needs the colors before it can print), so a single
/// synchronous submission per frame is all it needs. Game thread only.
/// </summary>
internal sealed unsafe class VulkanCommands : IDisposable
{
    private readonly VulkanDevice _device;
    private ulong _pool;
    private ulong _fence;
    private bool _recording;

    /// <summary>The <c>VkCommandBuffer</c> being recorded (valid between <see cref="Begin"/> and <see cref="SubmitAndWait"/>).</summary>
    public nint Buffer { get; }

    public VulkanCommands(VulkanDevice device)
    {
        _device = device;
        var api = device.Api;
        try
        {
            var poolInfo = new Vk.CommandPoolCreateInfo
            {
                SType = Vk.StructureTypeCommandPoolCreateInfo,
                Flags = Vk.CommandPoolCreateResetCommandBuffer,
                QueueFamilyIndex = device.QueueFamily,
            };
            ulong pool;
            Vk.Check(api.CreateCommandPool(device.Handle, &poolInfo, null, &pool), "vkCreateCommandPool");
            _pool = pool;

            var allocInfo = new Vk.CommandBufferAllocateInfo
            {
                SType = Vk.StructureTypeCommandBufferAllocateInfo,
                CommandPool = pool,
                Level = Vk.CommandBufferLevelPrimary,
                CommandBufferCount = 1,
            };
            nint buffer;
            Vk.Check(api.AllocateCommandBuffers(device.Handle, &allocInfo, &buffer), "vkAllocateCommandBuffers");
            Buffer = buffer;

            var fenceInfo = new Vk.FenceCreateInfo { SType = Vk.StructureTypeFenceCreateInfo };
            ulong fence;
            Vk.Check(api.CreateFence(device.Handle, &fenceInfo, null, &fence), "vkCreateFence");
            _fence = fence;
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    /// <summary>Resets the command buffer and starts recording a one-time submission.</summary>
    public nint Begin()
    {
        if (_recording) throw new InvalidOperationException("VulkanCommands.Begin called twice without SubmitAndWait");
        var api = _device.Api;
        Vk.Check(api.ResetCommandBuffer(Buffer, 0), "vkResetCommandBuffer");
        var begin = new Vk.CommandBufferBeginInfo
        {
            SType = Vk.StructureTypeCommandBufferBeginInfo,
            Flags = Vk.CommandBufferUsageOneTimeSubmit,
        };
        Vk.Check(api.BeginCommandBuffer(Buffer, &begin), "vkBeginCommandBuffer");
        _recording = true;
        return Buffer;
    }

    /// <summary>Ends recording, submits to the device queue and blocks until the GPU has finished.</summary>
    public void SubmitAndWait()
    {
        if (!_recording) throw new InvalidOperationException("VulkanCommands.SubmitAndWait called without Begin");
        _recording = false;
        var api = _device.Api;
        Vk.Check(api.EndCommandBuffer(Buffer), "vkEndCommandBuffer");

        nint buffer = Buffer;
        var submit = new Vk.SubmitInfo
        {
            SType = Vk.StructureTypeSubmitInfo,
            CommandBufferCount = 1,
            PCommandBuffers = &buffer,
        };
        ulong fence = _fence;
        Vk.Check(api.ResetFences(_device.Handle, 1, &fence), "vkResetFences");
        Vk.Check(api.QueueSubmit(_device.Queue, 1, &submit, fence), "vkQueueSubmit");
        Vk.Check(api.WaitForFences(_device.Handle, 1, &fence, Vk.True, Vk.NoTimeout), "vkWaitForFences");
    }

    public void Dispose()
    {
        var api = _device.Api;
        if (_fence != 0) api.DestroyFence(_device.Handle, _fence, null);
        _fence = 0;
        // Destroying the pool frees its command buffers.
        if (_pool != 0) api.DestroyCommandPool(_device.Handle, _pool, null);
        _pool = 0;
    }
}
