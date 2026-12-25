namespace Neo3dEngine.LowLevel;

/// <summary>
/// Logical <c>VkDevice</c> with the ray tracing extensions and features enabled, its compute queue, the device-level
/// entry points (<see cref="Api"/>) and the memory types used to place buffers.
/// </summary>
internal sealed unsafe class VulkanDevice : IDisposable
{
    public nint Handle { get; private set; }
    public VulkanAdapter Adapter { get; }
    public VkDeviceApi Api { get; }
    public nint Queue { get; }
    public uint QueueFamily { get; }

    private readonly Vk.PhysicalDeviceMemoryProperties _memory;

    public VulkanDevice(VulkanInstance instance, VulkanAdapter adapter)
    {
        if (!adapter.IsSuitable) throw new InvalidOperationException($"{adapter.Name} cannot run the ray tracing backend: {string.Join("; ", adapter.Missing)}");
        Adapter = adapter;
        QueueFamily = (uint)adapter.ComputeQueueFamily;
        _memory = instance.GetMemoryProperties(adapter.Handle);

        float priority = 1f;
        var queueInfo = new Vk.DeviceQueueCreateInfo
        {
            SType = Vk.StructureTypeDeviceQueueCreateInfo,
            QueueFamilyIndex = QueueFamily,
            QueueCount = 1,
            PQueuePriorities = &priority,
        };

        // pNext chain: Features2 → Vulkan12 → AccelerationStructure → RayTracingPipeline.
        var features = VulkanDeviceFeatures.Required();
        var rt = features.RayTracingPipeline;
        var accel = features.AccelerationStructure;
        var v12 = features.Vulkan12;
        accel.PNext = &rt;
        v12.PNext = &accel;
        var features2 = new Vk.PhysicalDeviceFeatures2 { SType = Vk.StructureTypePhysicalDeviceFeatures2, PNext = &v12 };

        using var extensionNames = new Vk.NativeStringArray(Vk.RequiredDeviceExtensions);
        var createInfo = new Vk.DeviceCreateInfo
        {
            SType = Vk.StructureTypeDeviceCreateInfo,
            PNext = &features2,
            QueueCreateInfoCount = 1,
            PQueueCreateInfos = &queueInfo,
            EnabledExtensionCount = extensionNames.Count,
            PpEnabledExtensionNames = extensionNames.Pointers,
        };

        nint device;
        Vk.Check(instance.CreateDevice(adapter.Handle, &createInfo, null, &device), "vkCreateDevice");
        Handle = device;

        try
        {
            Api = new VkDeviceApi(instance.GetDeviceProcAddr, device);
        }
        catch
        {
            // Without the table there is no vkDestroyDevice either: look it up directly.
            var destroy = (delegate* unmanaged<nint, void*, void>)VulkanLibrary.GetProcAddress(instance.Handle, "vkDestroyDevice");
            if (destroy != null) destroy(device, null);
            Handle = 0;
            throw;
        }

        nint queue;
        Api.GetDeviceQueue(Handle, QueueFamily, 0, &queue);
        Queue = queue;

        var rtProps = adapter.RayTracingProperties;
        Log.Info($"Vulkan device created: {adapter.Name} ({adapter.TypeName}, Vulkan {Vk.FormatVersion(adapter.ApiVersion)}), " +
                 $"queue family {QueueFamily}, max ray recursion {rtProps.MaxRayRecursionDepth}, " +
                 $"shader group handle {rtProps.ShaderGroupHandleSize} B / base alignment {rtProps.ShaderGroupBaseAlignment} B");
    }

    /// <summary>
    /// Index of a memory type allowed by <paramref name="typeBits"/> that has all <paramref name="required"/> flags,
    /// preferring one that also has the <paramref name="preferred"/> flags; -1 if none.
    /// </summary>
    public int FindMemoryType(uint typeBits, uint required, uint preferred = 0)
    {
        int fallback = -1;
        for (int i = 0; i < _memory.MemoryTypeCount; i++)
        {
            if ((typeBits & (1u << i)) == 0) continue;
            uint flags = _memory.TypeFlags(i);
            if ((flags & required) != required) continue;
            if ((flags & preferred) == preferred) return i;
            if (fallback < 0) fallback = i;
        }
        return fallback;
    }

    public uint MemoryTypeFlags(int index) => _memory.TypeFlags(index);

    /// <summary>Creates a <c>VkShaderModule</c> from an embedded shader (<see cref="VulkanShaderLibrary"/>). Destroy with <see cref="DestroyShaderModule"/>.</summary>
    public ulong CreateShaderModule(string shaderName) => CreateShaderModule(shaderName, VulkanShaderLibrary.Load(shaderName));

    /// <summary>Module from SPIR-V words (<paramref name="shaderName"/> names it in errors).</summary>
    public ulong CreateShaderModule(string shaderName, byte[] code)
    {
        fixed (byte* p = code)
        {
            var info = new Vk.ShaderModuleCreateInfo
            {
                SType = Vk.StructureTypeShaderModuleCreateInfo,
                CodeSize = (nuint)code.Length,
                PCode = (uint*)p,
            };
            ulong module;
            Vk.Check(Api.CreateShaderModule(Handle, &info, null, &module), $"vkCreateShaderModule({shaderName})");
            return module;
        }
    }

    public void DestroyShaderModule(ulong module)
    {
        if (module != 0 && Handle != 0) Api.DestroyShaderModule(Handle, module, null);
    }

    public void WaitIdle()
    {
        if (Handle != 0) Vk.Check(Api.DeviceWaitIdle(Handle), "vkDeviceWaitIdle");
    }

    public void Dispose()
    {
        if (Handle == 0) return;
        int result = Api.DeviceWaitIdle(Handle);
        if (result < 0) Log.Warning($"vkDeviceWaitIdle before destroy: {Vk.ResultName(result)}");
        Api.DestroyDevice(Handle, null);
        Handle = 0;
    }
}
