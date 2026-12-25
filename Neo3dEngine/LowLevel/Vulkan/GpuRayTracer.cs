using System.Runtime.InteropServices;

namespace Neo3dEngine.LowLevel;

/// <summary>
/// Vulkan backend for <see cref="IRayTracer"/> (see docs/gpu-backend.md).
/// <para>
/// Full GPU path: the scene's C# shaders are translated to SPIR-V at run time (<see cref="ShaderModuleCompiler"/>), and
/// one ray tracing pipeline (<c>shade.rgen</c> + generated closest-hit/miss shaders per shader combination) traces and
/// shades everything on the GPU, secondary rays included; the CPU only writes the scene buffers
/// (<see cref="GpuSceneData"/>) and reads back the colors.
/// </para>
/// <para>
/// Fallback, hybrid: when a shader cannot be translated (or <see cref="UseGpuShading"/> is off) the GPU traces only
/// the camera rays (<c>visibility.*</c>) and the CPU shades the hits, secondary rays on the CPU BVH.
/// </para>
/// Scenes with displays the GPU cannot trace (custom <see cref="IDisplays"/>) are rendered fully on the CPU.
/// Creating it throws when Vulkan or a ray tracing capable GPU is missing; use <see cref="VulkanProbe"/> to check first.
/// </summary>
internal sealed unsafe class GpuRayTracer : IRayTracer
{
    /// <summary>Push constants of <c>test_pattern.comp</c>: mirrors <see cref="RenderView"/>.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct ViewConstants
    {
        public int Width;
        public int Height;
        public float PixelAspect;
        public int FrameIndex;
    }

    /// <summary>Push constants of <c>visibility.rgen</c> (64 bytes, scalar layout).</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct VisibilityConstants
    {
        public Vector3 BasisRow0;
        public Vector3 BasisRow1;
        public Vector3 BasisRow2;
        public Vector3 Origin;
        public int Width;
        public int Height;
        public float PixelAspect;
        public int FrameIndex;
    }

    /// <summary>Closest hit of one camera ray, as written by the visibility shaders (<c>neo_visibility.glsl</c>, 20 bytes).</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct HitRecord
    {
        public const uint NoHit = 0xFFFFFFFFu;

        public float Distance;
        /// <summary>Index into <see cref="GpuSceneGeometry.Displays"/>, or <see cref="NoHit"/>.</summary>
        public uint Instance;
        public uint Primitive;
        public Vector2 Barycentric;
    }

    private const int WorkgroupSize = 8; // local_size_x/y in test_pattern.comp

    private readonly VulkanContext _context;
    private readonly VulkanCommands _commands;
    private readonly VulkanComputePipeline _testPattern;
    private readonly VulkanRayTracingPipeline _visibility;
    private readonly GpuSceneGeometry _geometry;
    private readonly CpuRayTracer _cpu = new();
    private VulkanBuffer? _output;
    private VulkanBuffer? _hits;
    private HitRecord[] _hitCopy = [];
    private bool _warnedFallback;
    private readonly GpuSceneData _sceneData;
    private readonly Dictionary<Type, int> _slots = [];
    private readonly List<Type> _slotTypes = [];
    private readonly HashSet<string> _failedPipelines = [];
    private VulkanRayTracingPipeline? _shading;
    private string? _shadingKey;
    private Task<(VulkanRayTracingPipeline? Pipeline, string? Error)>? _building;
    private string? _buildingKey;
    private bool _warnedBounces;

    /// <summary>Shade on the GPU (generated shaders); false = hybrid (GPU visibility, CPU shading). On by default.</summary>
    internal bool UseGpuShading { get; set; } = Environment.GetEnvironmentVariable("NEO3D_GPU_SHADING") != "0";
    /// <summary>Build new shading pipelines on a worker thread (hybrid frames meanwhile); off = block until built.</summary>
    internal bool CompileInBackground { get; set; } = true;
    /// <summary>Whether the last <see cref="Render"/> was shaded on the GPU.</summary>
    internal bool LastFrameShadedOnGpu { get; private set; }

    public string Name => "GPU";

    internal VulkanContext Context => _context;
    /// <summary>Displays of the last traced frame, indexed by <see cref="HitRecord.Instance"/>.</summary>
    internal ReadOnlySpan<IDisplays> TracedDisplays => _geometry.Displays;

    public GpuRayTracer()
    {
        _context = VulkanContext.Create();
        try
        {
            VulkanDevice device = _context.Device;
            _commands = new VulkanCommands(device);
            _testPattern = new VulkanComputePipeline(device, "test_pattern.comp", storageBufferCount: 1, sizeof(ViewConstants));
            _visibility = new VulkanRayTracingPipeline(device, "visibility.rgen", ["visibility.rmiss"],
                [("mesh.rchit", null), ("sphere.rchit", "sphere.rint")], // order = GpuSceneGeometry.MeshHitGroup, SphereHitGroup
                storageBufferCount: 1, sizeof(VisibilityConstants));
            _geometry = new GpuSceneGeometry(device);
            _sceneData = new GpuSceneData(device);
        }
        catch
        {
            _geometry?.Dispose();
            _visibility?.Dispose();
            _testPattern?.Dispose();
            _commands?.Dispose();
            _context.Dispose();
            throw;
        }
        Log.Info($"GpuRayTracer ready on {_context.Device.Adapter.Name}");
    }

    public void Render(Scene scene, in RenderView view, ColorF[] target)
    {
        int pixels = view.Width * view.Height;
        if (pixels <= 0) return;
        if (target.Length < pixels) throw new ArgumentException($"target holds {target.Length} colors, the view needs {pixels}", nameof(target));

        LastFrameShadedOnGpu = false;
        if (!CanTrace(scene))
        {
            _cpu.Render(scene, in view, target);
            return;
        }

        if (UseGpuShading)
        {
            scene.SyncTransforms();
            if (RenderShaded(scene, in view, target))
            {
                LastFrameShadedOnGpu = true;
                return;
            }
        }

        _cpu.BeginFrame(scene); // syncs transforms; the CPU BVH serves the shaders' secondary rays
        HitRecord[] hits = TraceVisibility(scene, in view);

        RenderView v = view;
        Camera camera = scene.MainCamera;
        IDisplays[] displays = _geometry.Displays.ToArray();
        uint frameSeed = CpuRayTracer.FrameSeed(v.FrameIndex);
        CpuRayTracer cpu = _cpu;

        Parallel.For(0, v.Height, y =>
        {
            for (int x = 0; x < v.Width; x++)
            {
                int index = y * v.Width + x;
                Ray ray = camera.GetRayForUv(v.GetUV(x, y));
                ref readonly HitRecord record = ref hits[index];
                if (record.Instance == HitRecord.NoHit || record.Instance >= (uint)displays.Length)
                {
                    target[index] = cpu.Miss(in ray);
                    continue;
                }

                var hit = new RayHit
                {
                    Distance = record.Distance,
                    Object = displays[record.Instance],
                    Primitive = (int)record.Primitive,
                    Barycentric = record.Barycentric,
                };
                target[index] = cpu.ShadePrimary(in ray, in hit, ShaderMath.Hash((uint)index ^ frameSeed));
            }
        });
    }

    /// <summary>Full GPU path; false when the scene's shaders have no GPU pipeline (then nothing was drawn).</summary>
    private bool RenderShaded(Scene scene, in RenderView view, ColorF[] target)
    {
        int deviceMax = (int)_context.Device.Adapter.RayTracingProperties.MaxRayRecursionDepth;
        int maxBounces = Math.Clamp(scene.MaxBounces, 0, Math.Max(deviceMax - 2, 0));
        if (maxBounces < scene.MaxBounces && !_warnedBounces)
        {
            _warnedBounces = true;
            Log.Warning($"GpuRayTracer: the GPU nests at most {deviceMax} rays, MaxBounces {scene.MaxBounces} is limited to {maxBounces}");
        }

        VulkanRayTracingPipeline? pipeline = EnsureShadingPipeline(scene, (uint)(maxBounces + 2));
        if (pipeline == null) return false;

        int pixels = view.Width * view.Height;
        _geometry.Update(scene, _commands, display => _slots[display.Material.ShaderType]);
        _sceneData.Update(scene, _geometry.Displays, maxBounces);
        VulkanBuffer output = EnsureOutput(pixels);

        pipeline.SetAccelerationStructure(_geometry.TopLevel);
        pipeline.SetStorageBuffer(0, output);
        pipeline.SetStorageBuffer(1, _sceneData.SceneBuffer!);
        pipeline.SetStorageBuffer(2, _sceneData.GeometryBuffer!);

        VisibilityConstants constants = CameraConstants(scene, in view);
        nint cmd = _commands.Begin();
        _geometry.RecordTopLevelBuild(cmd);
        pipeline.TraceRays(cmd, in constants, (uint)view.Width, (uint)view.Height);
        HostReadBarrier(cmd, Vk.PipelineStageRayTracingShader);
        _commands.SubmitAndWait();

        output.InvalidateForHostRead();
        new ReadOnlySpan<ColorF>(output.Mapped, pixels).CopyTo(target);
        return true;
    }

    /// <summary>
    /// The pipeline for the scene's shader combination: one hit group pair (mesh, sphere) per surface shader type,
    /// the background as radiance miss, the shadow miss. When the combination changes it is translated and compiled on
    /// a worker thread (the driver can take seconds the first time) and null is returned until it is ready, so the
    /// frame falls back to the hybrid path instead of freezing; with <see cref="CompileInBackground"/> off it is built
    /// right away. Null for good (after a one-time warning per combination) when a shader cannot be translated.
    /// </summary>
    private VulkanRayTracingPipeline? EnsureShadingPipeline(Scene scene, uint recursion)
    {
        _slots.Clear();
        _slotTypes.Clear();
        foreach (IDisplays display in scene.Displays)
        {
            Type type = display.Material.ShaderType;
            if (GpuSceneGeometry.Supports(display) && _slots.TryAdd(type, _slotTypes.Count)) _slotTypes.Add(type);
        }
        Type lighting = scene.Lighting.ShaderType, background = scene.Background.ShaderType;
        string key = $"{lighting.FullName}|{background.FullName}|{recursion}|{string.Join(",", _slotTypes.Select(t => t.FullName))}";

        if (_building is { IsCompleted: true } done)
        {
            (VulkanRayTracingPipeline? built, string? error) = done.Result;
            string builtKey = _buildingKey!;
            _building = null;
            _buildingKey = null;
            if (error != null)
            {
                _failedPipelines.Add(builtKey);
                Log.Warning($"GpuRayTracer: shaders of this scene cannot run on the GPU, shading on the CPU instead: {error}");
            }
            else
            {
                _shading?.Dispose(); // rendering is synchronous: nothing in flight uses it
                _shading = built;
                _shadingKey = builtKey;
            }
        }

        if (key == _shadingKey && _shading != null) return _shading;
        if (_failedPipelines.Contains(key) || _building != null) return null; // a build for another combination: wait for it first

        Type[] slots = _slotTypes.ToArray();
        VulkanDevice device = _context.Device;
        _buildingKey = key;
        _building = CompileInBackground
            ? Task.Run(() => BuildShadingPipeline(device, slots, lighting, background, recursion))
            : Task.FromResult(BuildShadingPipeline(device, slots, lighting, background, recursion));
        return CompileInBackground ? null : EnsureShadingPipeline(scene, recursion);
    }

    /// <summary>Translates the shaders and creates the pipeline; any thread. Returns the error message on failure.</summary>
    private static (VulkanRayTracingPipeline? Pipeline, string? Error) BuildShadingPipeline(VulkanDevice device, Type[] slots,
        Type lighting, Type background, uint recursion)
    {
        try
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var modules = new Dictionary<string, byte[]> { ["gen.miss"] = ShaderModuleCompiler.Miss(background) };
            var groups = new List<(string?, string?)>();
            for (int i = 0; i < slots.Length; i++)
            {
                modules[$"gen.mesh{i}"] = ShaderModuleCompiler.ClosestHit(sphere: false, slots[i], lighting);
                modules[$"gen.sphere{i}"] = ShaderModuleCompiler.ClosestHit(sphere: true, slots[i], lighting);
                groups.Add(($"gen.mesh{i}", null));                 // SBT offset 2 × slot     = GpuSceneGeometry.MeshHitGroup
                groups.Add(($"gen.sphere{i}", "sphere.rint"));      // SBT offset 2 × slot + 1 = SphereHitGroup
            }
            if (groups.Count == 0) groups.Add((null, null));
            double translateMs = watch.Elapsed.TotalMilliseconds;

            var pipeline = new VulkanRayTracingPipeline(device, "shade.rgen", ["gen.miss", "shadow.rmiss"], groups.ToArray(),
                storageBufferCount: 3, sizeof(VisibilityConstants), modules, recursion);
            Log.Info($"GPU shading pipeline: {slots.Length} surface shaders, {lighting.Name}, {background.Name}, recursion {recursion}: " +
                     $"translated in {translateMs:F0} ms, driver compile {watch.Elapsed.TotalMilliseconds - translateMs:F0} ms");
            return (pipeline, null);
        }
        catch (Exception e) when (e is NotSupportedException or InvalidOperationException or ArgumentException)
        {
            if (Log.IsEnabled(LogLevel.Debug)) Log.Debug(e.ToString());
            return (null, e.Message);
        }
    }

    private static VisibilityConstants CameraConstants(Scene scene, in RenderView view)
    {
        Camera camera = scene.MainCamera;
        Matrix3 basis = camera.Basis;
        return new VisibilityConstants
        {
            BasisRow0 = new Vector3(basis.M11, basis.M12, basis.M13),
            BasisRow1 = new Vector3(basis.M21, basis.M22, basis.M23),
            BasisRow2 = new Vector3(basis.M31, basis.M32, basis.M33),
            Origin = camera.Origin,
            Width = view.Width,
            Height = view.Height,
            PixelAspect = view.PixelAspect,
            FrameIndex = view.FrameIndex,
        };
    }

    /// <summary>
    /// GPU pass only: closest hit of every camera ray of <paramref name="view"/> (row-major, Width × Height valid entries).
    /// Call after <see cref="Scene.SyncTransforms"/>. The array is reused by the next call.
    /// </summary>
    internal HitRecord[] TraceVisibility(Scene scene, in RenderView view)
    {
        int pixels = view.Width * view.Height;
        _geometry.Update(scene, _commands);
        VulkanBuffer hitBuffer = EnsureHits(pixels);
        _visibility.SetAccelerationStructure(_geometry.TopLevel);

        VisibilityConstants constants = CameraConstants(scene, in view);

        nint cmd = _commands.Begin();
        _geometry.RecordTopLevelBuild(cmd);
        _visibility.TraceRays(cmd, in constants, (uint)view.Width, (uint)view.Height);
        HostReadBarrier(cmd, Vk.PipelineStageRayTracingShader);
        _commands.SubmitAndWait();

        hitBuffer.InvalidateForHostRead();
        if (_hitCopy.Length < pixels) _hitCopy = new HitRecord[pixels];
        new ReadOnlySpan<HitRecord>(hitBuffer.Mapped, pixels).CopyTo(_hitCopy);
        return _hitCopy;
    }

    /// <summary>Runs <c>test_pattern.comp</c> for <paramref name="view"/> and copies the result into <paramref name="target"/>.</summary>
    internal void RenderTestPattern(in RenderView view, ColorF[] target)
    {
        int pixels = view.Width * view.Height;
        if (pixels <= 0) return;
        if (target.Length < pixels) throw new ArgumentException($"target holds {target.Length} colors, the view needs {pixels}", nameof(target));

        VulkanBuffer output = EnsureOutput(pixels);
        _testPattern.SetStorageBuffer(0, output);
        var constants = new ViewConstants
        {
            Width = view.Width,
            Height = view.Height,
            PixelAspect = view.PixelAspect,
            FrameIndex = view.FrameIndex,
        };

        nint cmd = _commands.Begin();
        _testPattern.Dispatch(cmd, in constants,
            (uint)((view.Width + WorkgroupSize - 1) / WorkgroupSize),
            (uint)((view.Height + WorkgroupSize - 1) / WorkgroupSize));
        HostReadBarrier(cmd, Vk.PipelineStageComputeShader);
        _commands.SubmitAndWait();

        output.InvalidateForHostRead();
        // The shader writes 3 floats per pixel (scalar layout) = the memory layout of ColorF: a straight copy.
        new ReadOnlySpan<ColorF>(output.Mapped, pixels).CopyTo(target);
    }

    /// <summary>False (and a one-time warning) when the scene has displays only the CPU can trace.</summary>
    private bool CanTrace(Scene scene)
    {
        foreach (IDisplays display in scene.Displays)
        {
            if (GpuSceneGeometry.Supports(display) || display.Bounds.IsEmpty) continue;
            if (!_warnedFallback)
            {
                _warnedFallback = true;
                Log.Warning($"GpuRayTracer: {display.GetType().Name} has no GPU form, rendering this scene on the CPU");
            }
            return false;
        }
        return true;
    }

    /// <summary>Shader writes must be made available to the host before the fence wait makes them visible.</summary>
    private void HostReadBarrier(nint cmd, uint srcStage)
    {
        var barrier = new Vk.MemoryBarrier
        {
            SType = Vk.StructureTypeMemoryBarrier,
            SrcAccessMask = Vk.AccessShaderWrite,
            DstAccessMask = Vk.AccessHostRead,
        };
        _context.Device.Api.CmdPipelineBarrier(cmd, srcStage, Vk.PipelineStageHost, 0, 1, &barrier, 0, null, 0, null);
    }

    /// <summary>Host-visible hit buffer big enough for <paramref name="pixels"/>; grows (never shrinks) on resize.</summary>
    private VulkanBuffer EnsureHits(int pixels)
    {
        ulong needed = (ulong)pixels * (ulong)sizeof(HitRecord);
        if (_hits != null && _hits.Size >= needed) return _hits;

        _hits?.Dispose();
        _hits = null;
        var buffer = new VulkanBuffer(_context.Device, needed, Vk.BufferUsageStorageBuffer,
            Vk.MemoryPropertyHostVisible, Vk.MemoryPropertyHostCached | Vk.MemoryPropertyHostCoherent);
        _hits = buffer;
        _visibility.SetStorageBuffer(0, buffer);
        Log.Debug($"GPU hit buffer: {needed} bytes ({pixels} pixels), coherent={buffer.IsCoherent}");
        return buffer;
    }

    /// <summary>Host-visible output buffer big enough for <paramref name="pixels"/>; grows (never shrinks) on resize.</summary>
    private VulkanBuffer EnsureOutput(int pixels)
    {
        ulong needed = (ulong)pixels * (ulong)sizeof(ColorF);
        if (_output != null && _output.Size >= needed) return _output;

        _output?.Dispose();
        _output = null;
        // Host-cached memory makes the CPU read fast; coherent saves the invalidate call.
        var buffer = new VulkanBuffer(_context.Device, needed, Vk.BufferUsageStorageBuffer,
            Vk.MemoryPropertyHostVisible, Vk.MemoryPropertyHostCached | Vk.MemoryPropertyHostCoherent);
        _output = buffer;
        Log.Debug($"GPU output buffer: {needed} bytes ({pixels} pixels), coherent={buffer.IsCoherent}");
        return buffer;
    }

    public void Dispose()
    {
        if (_context.Device.Handle != 0) _context.Device.WaitIdle();
        if (_building != null)
        {
            try { _building.Wait(); _building.Result.Pipeline?.Dispose(); }
            catch (AggregateException e) { Log.Warning("GPU shading pipeline build failed during shutdown", e); }
            _building = null;
        }
        _shading?.Dispose();
        _shading = null;
        _sceneData.Dispose();
        _geometry.Dispose();
        _hits?.Dispose();
        _hits = null;
        _output?.Dispose();
        _output = null;
        _visibility.Dispose();
        _testPattern.Dispose();
        _commands.Dispose();
        _cpu.Dispose();
        _context.Dispose();
    }
}
