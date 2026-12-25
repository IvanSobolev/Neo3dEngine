namespace Neo3dEngine.LowLevel;

/// <summary>
/// A <c>VkBuffer</c> with its own dedicated memory allocation. Host-visible buffers stay mapped for their whole life
/// (<see cref="Mapped"/>). Fine for the handful of buffers a console-sized frame needs; a sub-allocator can replace
/// the one-allocation-per-buffer scheme when scenes upload many meshes.
/// </summary>
internal sealed unsafe class VulkanBuffer : IDisposable
{
    private readonly VulkanDevice _device;

    public ulong Handle { get; private set; }
    public ulong Memory { get; private set; }
    public ulong Size { get; }
    /// <summary>CPU pointer to the start of the buffer; null for device-only memory.</summary>
    public void* Mapped { get; private set; }
    /// <summary>False when the CPU must call <see cref="InvalidateForHostRead"/> before reading GPU writes.</summary>
    public bool IsCoherent { get; }
    /// <summary>Lives in GPU memory (fast for shaders; host-visible too only with resizable BAR or the small BAR heap).</summary>
    public bool IsDeviceLocal { get; }
    /// <summary>GPU address of the buffer (for acceleration structure inputs, the shader binding table, …); 0 unless requested.</summary>
    public ulong DeviceAddress { get; }

    /// <param name="usage"><c>VkBufferUsageFlags</c> (<see cref="Vk.BufferUsageStorageBuffer"/>, …).</param>
    /// <param name="required">Memory flags that must be present (e.g. <see cref="Vk.MemoryPropertyHostVisible"/>).</param>
    /// <param name="preferred">Memory flags taken when available (e.g. host cached for fast CPU reads).</param>
    /// <param name="deviceAddress">Also make the buffer addressable from the GPU (<see cref="DeviceAddress"/>).</param>
    public VulkanBuffer(VulkanDevice device, ulong size, uint usage, uint required, uint preferred = 0, bool deviceAddress = false)
    {
        if (size == 0) throw new ArgumentOutOfRangeException(nameof(size), "a Vulkan buffer cannot be empty");
        _device = device;
        Size = size;
        var api = device.Api;

        var info = new Vk.BufferCreateInfo
        {
            SType = Vk.StructureTypeBufferCreateInfo,
            Size = size,
            Usage = deviceAddress ? usage | Vk.BufferUsageShaderDeviceAddress : usage,
            SharingMode = 0, // VK_SHARING_MODE_EXCLUSIVE: one queue family uses it
        };
        ulong buffer;
        Vk.Check(api.CreateBuffer(device.Handle, &info, null, &buffer), "vkCreateBuffer");
        Handle = buffer;

        try
        {
            Vk.MemoryRequirements requirements;
            api.GetBufferMemoryRequirements(device.Handle, buffer, &requirements);

            int type = device.FindMemoryType(requirements.MemoryTypeBits, required, required | preferred);
            if (type < 0) throw new InvalidOperationException($"no Vulkan memory type with flags 0x{required:X} for a {size}-byte buffer");
            uint flags = device.MemoryTypeFlags(type);
            IsCoherent = (flags & Vk.MemoryPropertyHostCoherent) != 0;
            IsDeviceLocal = (flags & Vk.MemoryPropertyDeviceLocal) != 0;

            var allocFlags = new Vk.MemoryAllocateFlagsInfo
            {
                SType = Vk.StructureTypeMemoryAllocateFlagsInfo,
                Flags = Vk.MemoryAllocateDeviceAddress,
            };
            var alloc = new Vk.MemoryAllocateInfo
            {
                SType = Vk.StructureTypeMemoryAllocateInfo,
                PNext = deviceAddress ? &allocFlags : null,
                AllocationSize = requirements.Size,
                MemoryTypeIndex = (uint)type,
            };
            ulong memory;
            Vk.Check(api.AllocateMemory(device.Handle, &alloc, null, &memory), "vkAllocateMemory");
            Memory = memory;
            Vk.Check(api.BindBufferMemory(device.Handle, buffer, memory, 0), "vkBindBufferMemory");

            if (deviceAddress)
            {
                var addressInfo = new Vk.BufferDeviceAddressInfo { SType = Vk.StructureTypeBufferDeviceAddressInfo, Buffer = buffer };
                DeviceAddress = api.GetBufferDeviceAddress(device.Handle, &addressInfo);
            }

            if ((flags & Vk.MemoryPropertyHostVisible) != 0)
            {
                void* mapped;
                Vk.Check(api.MapMemory(device.Handle, memory, 0, Vk.WholeSize, 0, &mapped), "vkMapMemory");
                Mapped = mapped;
            }
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    /// <summary>Makes GPU writes visible to <see cref="Mapped"/> on non-coherent memory (no-op when coherent).</summary>
    public void InvalidateForHostRead()
    {
        if (IsCoherent || Mapped == null) return;
        var range = new Vk.MappedMemoryRange
        {
            SType = Vk.StructureTypeMappedMemoryRange,
            Memory = Memory,
            Offset = 0,
            Size = Vk.WholeSize,
        };
        Vk.Check(_device.Api.InvalidateMappedMemoryRanges(_device.Handle, 1, &range), "vkInvalidateMappedMemoryRanges");
    }

    public void Dispose()
    {
        var api = _device.Api;
        if (Mapped != null) api.UnmapMemory(_device.Handle, Memory);
        Mapped = null;
        if (Handle != 0) api.DestroyBuffer(_device.Handle, Handle, null);
        Handle = 0;
        if (Memory != 0) api.FreeMemory(_device.Handle, Memory, null);
        Memory = 0;
    }
}
