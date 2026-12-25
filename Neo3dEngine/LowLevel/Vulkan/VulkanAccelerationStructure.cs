namespace Neo3dEngine.LowLevel;

/// <summary>
/// One <c>VkAccelerationStructureKHR</c> with its own device-local storage buffer.
/// Bottom level (BLAS): built once from a mesh's triangles or from AABBs (procedural geometry) by
/// <see cref="BuildBottomLevel"/>. Top level (TLAS): created with a capacity by <see cref="CreateTopLevel"/> and
/// rebuilt every frame from an instance buffer by <see cref="RecordBuild"/>.
/// </summary>
internal sealed unsafe class VulkanAccelerationStructure : IDisposable
{
    private readonly VulkanDevice _device;
    private VulkanBuffer? _storage;

    public ulong Handle { get; private set; }
    /// <summary>GPU address, referenced by TLAS instances (<c>accelerationStructureReference</c>).</summary>
    public ulong DeviceAddress { get; }
    public int Type { get; }
    /// <summary>Scratch memory a build needs (sized for the capacity the structure was created with).</summary>
    public ulong BuildScratchSize { get; }

    private VulkanAccelerationStructure(VulkanDevice device, int type, in Vk.AccelerationStructureBuildSizesInfoKhr sizes)
    {
        _device = device;
        Type = type;
        BuildScratchSize = sizes.BuildScratchSize;
        var api = device.Api;
        try
        {
            _storage = new VulkanBuffer(device, sizes.AccelerationStructureSize, Vk.BufferUsageAccelerationStructureStorage,
                Vk.MemoryPropertyDeviceLocal, deviceAddress: true);

            var info = new Vk.AccelerationStructureCreateInfoKhr
            {
                SType = Vk.StructureTypeAccelerationStructureCreateInfoKhr,
                Buffer = _storage.Handle,
                Size = sizes.AccelerationStructureSize,
                Type = type,
            };
            ulong handle;
            Vk.Check(api.CreateAccelerationStructure(device.Handle, &info, null, &handle), "vkCreateAccelerationStructureKHR");
            Handle = handle;

            var addressInfo = new Vk.AccelerationStructureDeviceAddressInfoKhr
            {
                SType = Vk.StructureTypeAccelerationStructureDeviceAddressInfoKhr,
                AccelerationStructure = handle,
            };
            DeviceAddress = api.GetAccelerationStructureDeviceAddress(device.Handle, &addressInfo);
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    /// <summary>
    /// Builds a bottom-level structure from one geometry (triangles or AABBs) and waits for it. The input
    /// buffers the geometry points at may be freed afterwards: the structure keeps its own copy.
    /// </summary>
    public static VulkanAccelerationStructure BuildBottomLevel(VulkanDevice device, VulkanCommands commands,
        in Vk.AccelerationStructureGeometryKhr geometry, uint primitiveCount)
    {
        Vk.AccelerationStructureGeometryKhr geometryCopy = geometry;
        var build = new Vk.AccelerationStructureBuildGeometryInfoKhr
        {
            SType = Vk.StructureTypeAccelerationStructureBuildGeometryInfoKhr,
            Type = Vk.AccelerationStructureTypeBottomLevel,
            Flags = Vk.BuildAccelerationStructurePreferFastTrace,
            Mode = Vk.BuildAccelerationStructureModeBuild,
            GeometryCount = 1,
            PGeometries = &geometryCopy,
        };
        Vk.AccelerationStructureBuildSizesInfoKhr sizes = QuerySizes(device, &build, primitiveCount);

        var structure = new VulkanAccelerationStructure(device, Vk.AccelerationStructureTypeBottomLevel, in sizes);
        try
        {
            using var scratch = CreateScratch(device, sizes.BuildScratchSize);
            build.DstAccelerationStructure = structure.Handle;
            build.ScratchData = scratch.DeviceAddress;

            var range = new Vk.AccelerationStructureBuildRangeInfoKhr { PrimitiveCount = primitiveCount };
            var rangePointer = &range;
            nint cmd = commands.Begin();
            device.Api.CmdBuildAccelerationStructures(cmd, 1, &build, &rangePointer);
            commands.SubmitAndWait();
        }
        catch
        {
            structure.Dispose();
            throw;
        }
        return structure;
    }

    /// <summary>Top-level structure big enough for <paramref name="instanceCapacity"/> instances (built later by <see cref="RecordBuild"/>).</summary>
    public static VulkanAccelerationStructure CreateTopLevel(VulkanDevice device, uint instanceCapacity)
    {
        Vk.AccelerationStructureGeometryKhr geometry = InstancesGeometry(0);
        var build = new Vk.AccelerationStructureBuildGeometryInfoKhr
        {
            SType = Vk.StructureTypeAccelerationStructureBuildGeometryInfoKhr,
            Type = Vk.AccelerationStructureTypeTopLevel,
            Flags = Vk.BuildAccelerationStructurePreferFastBuild,
            Mode = Vk.BuildAccelerationStructureModeBuild,
            GeometryCount = 1,
            PGeometries = &geometry,
        };
        Vk.AccelerationStructureBuildSizesInfoKhr sizes = QuerySizes(device, &build, instanceCapacity);
        return new VulkanAccelerationStructure(device, Vk.AccelerationStructureTypeTopLevel, in sizes);
    }

    /// <summary>
    /// Records a full rebuild of this top-level structure from <paramref name="instanceCount"/>
    /// <c>VkAccelerationStructureInstanceKHR</c> records at <paramref name="instancesAddress"/> (at most the capacity).
    /// </summary>
    public void RecordBuild(nint commandBuffer, ulong instancesAddress, uint instanceCount, VulkanBuffer scratch)
    {
        Vk.AccelerationStructureGeometryKhr geometry = InstancesGeometry(instancesAddress);
        var build = new Vk.AccelerationStructureBuildGeometryInfoKhr
        {
            SType = Vk.StructureTypeAccelerationStructureBuildGeometryInfoKhr,
            Type = Vk.AccelerationStructureTypeTopLevel,
            Flags = Vk.BuildAccelerationStructurePreferFastBuild,
            Mode = Vk.BuildAccelerationStructureModeBuild,
            DstAccelerationStructure = Handle,
            GeometryCount = 1,
            PGeometries = &geometry,
            ScratchData = scratch.DeviceAddress,
        };
        var range = new Vk.AccelerationStructureBuildRangeInfoKhr { PrimitiveCount = instanceCount };
        var rangePointer = &range;
        _device.Api.CmdBuildAccelerationStructures(commandBuffer, 1, &build, &rangePointer);
    }

    /// <summary>Device-local scratch buffer for builds.</summary>
    public static VulkanBuffer CreateScratch(VulkanDevice device, ulong size)
        => new(device, Math.Max(size, 256UL), Vk.BufferUsageStorageBuffer, Vk.MemoryPropertyDeviceLocal, deviceAddress: true);

    private static Vk.AccelerationStructureGeometryKhr InstancesGeometry(ulong instancesAddress) => new()
    {
        SType = Vk.StructureTypeAccelerationStructureGeometryKhr,
        GeometryType = Vk.GeometryTypeInstances,
        Instances = new Vk.AccelerationStructureGeometryInstancesDataKhr
        {
            SType = Vk.StructureTypeAccelerationStructureGeometryInstancesDataKhr,
            ArrayOfPointers = 0,
            Data = instancesAddress,
        },
        Flags = Vk.GeometryOpaque,
    };

    private static Vk.AccelerationStructureBuildSizesInfoKhr QuerySizes(VulkanDevice device,
        Vk.AccelerationStructureBuildGeometryInfoKhr* build, uint maxPrimitiveCount)
    {
        var sizes = new Vk.AccelerationStructureBuildSizesInfoKhr { SType = Vk.StructureTypeAccelerationStructureBuildSizesInfoKhr };
        device.Api.GetAccelerationStructureBuildSizes(device.Handle, Vk.AccelerationStructureBuildTypeDevice, build, &maxPrimitiveCount, &sizes);
        return sizes;
    }

    public void Dispose()
    {
        if (Handle != 0) _device.Api.DestroyAccelerationStructure(_device.Handle, Handle, null);
        Handle = 0;
        _storage?.Dispose();
        _storage = null;
    }
}
