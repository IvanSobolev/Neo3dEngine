using System.Runtime.CompilerServices;

namespace Neo3dEngine.LowLevel;

/// <summary>
/// The scene's geometry on the GPU (docs/gpu-backend.md, section 3):
/// one BLAS per <see cref="Object3d"/> (local-space triangles, built the first time the mesh is seen, dropped when it
/// leaves the scene), one shared BLAS for every <see cref="Sphere"/> (a unit-sphere AABB for <c>sphere.rint</c>;
/// the instance transform scales it by <see cref="Sphere.R"/>), and a TLAS rebuilt every frame from the instances.
/// Instance custom index = index into <see cref="Displays"/>; SBT record offset 0 = mesh hit group, 1 = sphere.
/// Game thread only.
/// </summary>
internal sealed unsafe class GpuSceneGeometry : IDisposable
{
    /// <summary>Hit group (SBT record) index per geometry kind, as laid out by <see cref="GpuRayTracer"/>.</summary>
    public const uint MeshHitGroup = 0, SphereHitGroup = 1;

    private readonly VulkanDevice _device;
    private readonly Dictionary<Object3d, VulkanAccelerationStructure> _meshes = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<Object3d> _seen = new(ReferenceEqualityComparer.Instance);
    private readonly List<Object3d> _stale = [];
    private VulkanAccelerationStructure? _unitSphere;

    private VulkanBuffer? _instances;
    private VulkanAccelerationStructure? _tlas;
    private VulkanBuffer? _tlasScratch;
    private uint _capacity;

    private IDisplays[] _displays = [];

    /// <summary>The displays of the last <see cref="Update"/>, indexed by instance custom index.</summary>
    public ReadOnlySpan<IDisplays> Displays => _displays.AsSpan(0, InstanceCount);
    public int InstanceCount { get; private set; }
    /// <summary>The TLAS; recreated when the instance count outgrows it, so rebind it every frame.</summary>
    public VulkanAccelerationStructure TopLevel => _tlas ?? throw new InvalidOperationException("GpuSceneGeometry.Update has not run");

    public GpuSceneGeometry(VulkanDevice device) => _device = device;

    /// <summary>True for the displays the GPU can trace; any other kind needs the CPU tracer.</summary>
    public static bool Supports(IDisplays display) => display is Object3d or Sphere;

    /// <summary>
    /// Builds missing BLASes (synchronously, through <paramref name="commands"/>), frees those of meshes that left the
    /// scene and writes this frame's instances. Call after <see cref="Scene.SyncTransforms"/>; unsupported displays are skipped.
    /// Then record <see cref="RecordTopLevelBuild"/> in the frame's command buffer.
    /// </summary>
    /// <param name="materialSlot">Per display: its hit group pair (SBT record offset = 2 × slot + geometry kind); null = slot 0.</param>
    public void Update(Scene scene, VulkanCommands commands, Func<IDisplays, int>? materialSlot = null)
    {
        IReadOnlyList<IDisplays> displays = scene.Displays;
        if (_displays.Length < displays.Count) _displays = new IDisplays[displays.Count];

        _seen.Clear();
        int count = 0;
        foreach (IDisplays display in displays)
        {
            switch (display)
            {
                case Object3d mesh when mesh.TriangleCount > 0:
                    _seen.Add(mesh);
                    if (!_meshes.ContainsKey(mesh)) _meshes[mesh] = BuildMesh(mesh, commands);
                    _displays[count++] = display;
                    break;
                case Sphere sphere when sphere.R > 0f:
                    _unitSphere ??= BuildUnitSphere(commands);
                    _displays[count++] = display;
                    break;
            }
        }
        Array.Clear(_displays, count, _displays.Length - count);
        InstanceCount = count;
        DropStaleMeshes();

        EnsureCapacity((uint)count);
        var instances = (Vk.AccelerationStructureInstanceKhr*)_instances!.Mapped;
        for (int i = 0; i < count; i++) instances[i] = MakeInstance(_displays[i], (uint)i, (uint)(materialSlot?.Invoke(_displays[i]) ?? 0));
    }

    /// <summary>Records the TLAS rebuild and the barrier that makes it visible to the ray tracing shaders.</summary>
    public void RecordTopLevelBuild(nint commandBuffer)
    {
        // The instance buffer is host-coherent; host writes before vkQueueSubmit are visible to the device.
        _tlas!.RecordBuild(commandBuffer, _instances!.DeviceAddress, (uint)InstanceCount, _tlasScratch!);

        var barrier = new Vk.MemoryBarrier
        {
            SType = Vk.StructureTypeMemoryBarrier,
            SrcAccessMask = Vk.AccessAccelerationStructureWrite,
            DstAccessMask = Vk.AccessAccelerationStructureRead,
        };
        _device.Api.CmdPipelineBarrier(commandBuffer, Vk.PipelineStageAccelerationStructureBuild, Vk.PipelineStageRayTracingShader,
            0, 1, &barrier, 0, null, 0, null);
    }

    private Vk.AccelerationStructureInstanceKhr MakeInstance(IDisplays display, uint index, uint slot)
    {
        var instance = new Vk.AccelerationStructureInstanceKhr();
        Matrix3 m;
        Vector3 p;
        uint hitGroup, flags = 0;
        if (display is Object3d mesh)
        {
            m = mesh.Rotation;
            p = mesh.Position;
            hitGroup = MeshHitGroup;
            if (mesh.DoubleSided) flags |= Vk.GeometryInstanceTriangleFacingCullDisable;
        }
        else
        {
            var sphere = (Sphere)display;
            float r = sphere.R;
            m = new Matrix3(r, 0, 0, 0, r, 0, 0, 0, r);
            p = sphere.Position;
            hitGroup = SphereHitGroup;
        }

        float* t = instance.Transform;
        t[0] = m.M11; t[1] = m.M12; t[2] = m.M13; t[3] = p.X;
        t[4] = m.M21; t[5] = m.M22; t[6] = m.M23; t[7] = p.Y;
        t[8] = m.M31; t[9] = m.M32; t[10] = m.M33; t[11] = p.Z;
        instance.InstanceCustomIndexAndMask = (index & 0xFFFFFF) | (0xFFu << 24);
        instance.SbtRecordOffsetAndFlags = ((slot * 2 + hitGroup) & 0xFFFFFF) | (flags << 24);
        instance.AccelerationStructureReference = BlasAddress(display);
        return instance;
    }

    private void EnsureCapacity(uint count)
    {
        if (_tlas == null || count > _capacity)
        {
            uint capacity = Math.Max(16u, _capacity);
            while (capacity < count) capacity *= 2;

            _tlas?.Dispose();
            _tlasScratch?.Dispose();
            _instances?.Dispose();
            _tlas = null;
            _tlasScratch = null;
            _instances = null;

            _instances = new VulkanBuffer(_device, (ulong)(capacity * sizeof(Vk.AccelerationStructureInstanceKhr)),
                Vk.BufferUsageAccelerationStructureBuildInput,
                Vk.MemoryPropertyHostVisible | Vk.MemoryPropertyHostCoherent, deviceAddress: true);
            _tlas = VulkanAccelerationStructure.CreateTopLevel(_device, capacity);
            _tlasScratch = VulkanAccelerationStructure.CreateScratch(_device, _tlas.BuildScratchSize);
            _capacity = capacity;
            Log.Debug($"GPU TLAS capacity: {capacity} instances");
        }
    }

    /// <summary>BLAS device address of <paramref name="display"/> (must be one written by the last <see cref="Update"/>).</summary>
    private ulong BlasAddress(IDisplays display)
        => display is Object3d mesh ? _meshes[mesh].DeviceAddress : _unitSphere!.DeviceAddress;

    private VulkanAccelerationStructure BuildMesh(Object3d mesh, VulkanCommands commands)
    {
        ReadOnlySpan<Vector3> vertices = mesh.LocalVertices;
        ReadOnlySpan<int> indices = mesh.TriangleIndices;
        ulong vertexBytes = (ulong)(vertices.Length * Unsafe.SizeOf<Vector3>());
        ulong indexBytes = (ulong)(indices.Length * sizeof(int));

        // Build inputs only live until the build finishes: host-visible memory is enough.
        using var vertexBuffer = new VulkanBuffer(_device, vertexBytes, Vk.BufferUsageAccelerationStructureBuildInput,
            Vk.MemoryPropertyHostVisible | Vk.MemoryPropertyHostCoherent, deviceAddress: true);
        using var indexBuffer = new VulkanBuffer(_device, indexBytes, Vk.BufferUsageAccelerationStructureBuildInput,
            Vk.MemoryPropertyHostVisible | Vk.MemoryPropertyHostCoherent, deviceAddress: true);
        vertices.CopyTo(new Span<Vector3>(vertexBuffer.Mapped, vertices.Length));
        indices.CopyTo(new Span<int>(indexBuffer.Mapped, indices.Length));

        var geometry = new Vk.AccelerationStructureGeometryKhr
        {
            SType = Vk.StructureTypeAccelerationStructureGeometryKhr,
            GeometryType = Vk.GeometryTypeTriangles,
            Triangles = new Vk.AccelerationStructureGeometryTrianglesDataKhr
            {
                SType = Vk.StructureTypeAccelerationStructureGeometryTrianglesDataKhr,
                VertexFormat = Vk.FormatR32G32B32Sfloat,
                VertexData = vertexBuffer.DeviceAddress,
                VertexStride = (ulong)Unsafe.SizeOf<Vector3>(),
                MaxVertex = (uint)Math.Max(vertices.Length - 1, 0),
                IndexType = Vk.IndexTypeUint32,
                IndexData = indexBuffer.DeviceAddress,
            },
            Flags = Vk.GeometryOpaque,
        };
        var blas = VulkanAccelerationStructure.BuildBottomLevel(_device, commands, in geometry, (uint)mesh.TriangleCount);
        Log.Debug($"GPU BLAS: mesh with {mesh.TriangleCount} triangles");
        return blas;
    }

    private VulkanAccelerationStructure BuildUnitSphere(VulkanCommands commands)
    {
        using var aabbBuffer = new VulkanBuffer(_device, 6 * sizeof(float), Vk.BufferUsageAccelerationStructureBuildInput,
            Vk.MemoryPropertyHostVisible | Vk.MemoryPropertyHostCoherent, deviceAddress: true);
        var box = (float*)aabbBuffer.Mapped;
        box[0] = box[1] = box[2] = -1f;
        box[3] = box[4] = box[5] = 1f;

        var geometry = new Vk.AccelerationStructureGeometryKhr
        {
            SType = Vk.StructureTypeAccelerationStructureGeometryKhr,
            GeometryType = Vk.GeometryTypeAabbs,
            Aabbs = new Vk.AccelerationStructureGeometryAabbsDataKhr
            {
                SType = Vk.StructureTypeAccelerationStructureGeometryAabbsDataKhr,
                Data = aabbBuffer.DeviceAddress,
                Stride = 6 * sizeof(float),
            },
            Flags = Vk.GeometryOpaque,
        };
        return VulkanAccelerationStructure.BuildBottomLevel(_device, commands, in geometry, 1);
    }

    private void DropStaleMeshes()
    {
        if (_meshes.Count == _seen.Count) return;
        _stale.Clear();
        foreach (Object3d mesh in _meshes.Keys)
            if (!_seen.Contains(mesh)) _stale.Add(mesh);
        // Rendering is synchronous (SubmitAndWait), so nothing in flight still uses them.
        foreach (Object3d mesh in _stale)
        {
            _meshes[mesh].Dispose();
            _meshes.Remove(mesh);
        }
        _stale.Clear();
    }

    public void Dispose()
    {
        foreach (VulkanAccelerationStructure blas in _meshes.Values) blas.Dispose();
        _meshes.Clear();
        _unitSphere?.Dispose();
        _unitSphere = null;
        _tlas?.Dispose();
        _tlasScratch?.Dispose();
        _instances?.Dispose();
        _tlas = null;
        _tlasScratch = null;
        _instances = null;
        _displays = [];
        InstanceCount = 0;
    }
}
