using Neo3dEngine.LowLevel;

namespace Neo3dEngine;

/// <summary>
/// Checks whether the Vulkan ray tracing backend can run on this machine: loads the Vulkan loader, lists the GPUs,
/// creates the GPU backend (device with the ray tracing extensions), loads every embedded SPIR-V shader into it and
/// renders a test pattern on the GPU, comparing it with the same math done in C#. Safe to call without Vulkan installed.
/// Environment: <c>NEO3D_VK_DEVICE</c> picks a GPU by name substring, <c>NEO3D_VK_VALIDATION=1</c> enables the
/// Khronos validation layer (Vulkan SDK) whose messages go to the log.
/// </summary>
public static class VulkanProbe
{
    /// <summary>Largest allowed difference between GPU and CPU test pattern values (GPU division is not exact IEEE).</summary>
    private const float PatternTolerance = 1e-4f;

    public static VulkanProbeResult Run()
    {
        try
        {
            using var tracer = new GpuRayTracer();
            tracer.CompileInBackground = false; // compare GPU-shaded frames from the first one
            var context = tracer.Context;
            string[] adapters = context.Adapters.Select(a => a.ToString()).ToArray();

            // Hand every embedded SPIR-V module to the driver: catches stale or broken .spv files early.
            foreach (string shader in VulkanShaderLibrary.Names)
            {
                try { context.Device.DestroyShaderModule(context.Device.CreateShaderModule(shader)); }
                catch (Exception ex)
                {
                    Log.Warning($"Vulkan shader {shader} rejected", ex);
                    return new VulkanProbeResult(false, null, adapters, VulkanShaderLibrary.Names, null, null, null, $"shader {shader}: {ex.Message}");
                }
            }

            (bool patternOk, string patternReport) = CheckTestPattern(tracer);
            (bool sceneOk, string sceneReport) = CheckSceneTracing(tracer);
            var probe = new ProbeScene();
            probe.Start();
            (bool shadingOk, string shadingReport) = CompareFrames(tracer, probe, new RenderView(160, 48, ConsoleScreen.CharacterAspect, 3), "test scene");
            string? error = !patternOk ? "the GPU test pattern does not match the CPU reference"
                          : !sceneOk ? "GPU ray tracing does not match the CPU tracer"
                          : !shadingOk ? "GPU shading does not match the CPU shaders"
                          : null;
            return new VulkanProbeResult(error == null, context.Device.Adapter.Name, adapters, VulkanShaderLibrary.Names,
                patternReport, sceneReport, shadingReport, error);
        }
        catch (Exception ex)
        {
            Log.Warning("Vulkan probe failed", ex);
            return new VulkanProbeResult(false, null, TryListAdapters(), VulkanShaderLibrary.Names, null, null, null, ex.Message);
        }
    }

    /// <summary>
    /// Renders <c>test_pattern.comp</c> at an odd size (exercises partial workgroups) and compares every pixel with the
    /// C# formula: proves dispatch, push constants, readback layout, and that <c>neo_common.glsl</c> matches
    /// <see cref="RenderView.GetUV"/>, <see cref="ShaderMath.Hash"/> and <see cref="ShaderMath.Random01"/>.
    /// </summary>
    private static (bool Ok, string Report) CheckTestPattern(GpuRayTracer tracer)
    {
        var view = new RenderView(97, 31, ConsoleScreen.CharacterAspect, 7);
        var gpu = new ColorF[view.Width * view.Height];
        var watch = System.Diagnostics.Stopwatch.StartNew();
        tracer.RenderTestPattern(in view, gpu);
        double firstMs = watch.Elapsed.TotalMilliseconds;
        // Steady state: buffers and pipeline exist, this is what one frame costs (submit + wait + copy).
        const int Repeats = 20;
        watch.Restart();
        for (int i = 0; i < Repeats; i++) tracer.RenderTestPattern(in view, gpu);
        double steadyMs = watch.Elapsed.TotalMilliseconds / Repeats;

        uint frameSeed = ShaderMath.Hash((uint)view.FrameIndex * 0x9E3779B9u + 1u);
        float maxError = 0f;
        int worst = 0;
        for (int y = 0; y < view.Height; y++)
        {
            for (int x = 0; x < view.Width; x++)
            {
                int index = y * view.Width + x;
                Vector2 uv = view.GetUV(x, y);
                float noise = ShaderMath.Random01(ShaderMath.Hash((uint)index ^ frameSeed), 0);
                var expected = new ColorF(uv.X * 0.5f + 0.5f, uv.Y * 0.5f + 0.5f, noise * 0.25f);

                ColorF actual = gpu[index];
                float error = MathF.Max(MathF.Abs(actual.R - expected.R),
                              MathF.Max(MathF.Abs(actual.G - expected.G), MathF.Abs(actual.B - expected.B)));
                if (!(error <= maxError)) { maxError = error; worst = index; } // NaN counts as the worst
            }
        }

        bool ok = maxError <= PatternTolerance;
        string report = $"test pattern {view.Width}x{view.Height} on GPU vs C#: max error {maxError:G3}" +
                        (ok ? "" : $" at pixel {worst % view.Width},{worst / view.Width}") + $", first frame {firstMs:F1} ms, then {steadyMs:F2} ms/frame";
        if (!ok) Log.Error($"Vulkan probe: {report}");
        return (ok, report);
    }

    /// <summary>Share of pixels whose GPU and CPU closest hits may differ: rays grazing a triangle edge or a silhouette.</summary>
    private const double MaxMismatchShare = 0.005;

    /// <summary>
    /// Traces <see cref="ProbeScene"/> (spheres, a rotated cube, a floor, a back-facing single-sided wall that must stay
    /// invisible, a back-facing double-sided wall that must show) on the GPU and compares the closest hit of every
    /// camera ray with <see cref="CpuRayTracer.TraceClosest"/>: same object, same triangle, same distance. Then renders
    /// the frame both ways (hybrid GPU vs CPU) and compares the colors.
    /// </summary>
    private static (bool Ok, string Report) CheckSceneTracing(GpuRayTracer tracer)
    {
        var scene = new ProbeScene();
        scene.Start();
        var view = new RenderView(160, 48, ConsoleScreen.CharacterAspect, 3);
        int pixels = view.Width * view.Height;

        using var cpu = new CpuRayTracer();
        cpu.BeginFrame(scene);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        GpuRayTracer.HitRecord[] gpuHits = tracer.TraceVisibility(scene, in view);
        double firstMs = watch.Elapsed.TotalMilliseconds;
        const int Repeats = 20;
        watch.Restart();
        for (int i = 0; i < Repeats; i++) gpuHits = tracer.TraceVisibility(scene, in view);
        double steadyMs = watch.Elapsed.TotalMilliseconds / Repeats;
        IDisplays[] displays = tracer.TracedDisplays.ToArray();

        int objectMismatch = 0, primitiveMismatch = 0, hits = 0;
        float maxDistanceError = 0f;
        Camera camera = scene.MainCamera;
        var seen = new HashSet<IDisplays>(ReferenceEqualityComparer.Instance);
        for (int y = 0; y < view.Height; y++)
        {
            for (int x = 0; x < view.Width; x++)
            {
                int index = y * view.Width + x;
                Ray ray = camera.GetRayForUv(view.GetUV(x, y));
                RayHit expected = RayHit.None();
                cpu.TraceClosest(in ray, ref expected);

                GpuRayTracer.HitRecord actual = gpuHits[index];
                IDisplays? actualObject = actual.Instance < (uint)displays.Length ? displays[actual.Instance] : null;
                if (!ReferenceEquals(actualObject, expected.Object)) { objectMismatch++; continue; }
                if (expected.Object == null) continue;

                hits++;
                seen.Add(expected.Object);
                if (expected.Object is Object3d && actual.Primitive != expected.Primitive) primitiveMismatch++;
                float error = MathF.Abs(actual.Distance - expected.Distance) / MathF.Max(1f, expected.Distance);
                if (!(error <= maxDistanceError)) maxDistanceError = error;
            }
        }

        // Full frame both ways: same shaders, so only pixels whose hit differs may differ in color.
        var gpuColors = new ColorF[pixels];
        var cpuColors = new ColorF[pixels];
        tracer.UseGpuShading = false; // the hybrid path: GPU hits, CPU shaders
        tracer.Render(scene, in view, gpuColors);
        tracer.UseGpuShading = true;
        cpu.Render(scene, in view, cpuColors);
        int colorMismatch = 0;
        for (int i = 0; i < pixels; i++)
        {
            ColorF a = gpuColors[i], b = cpuColors[i];
            float d = MathF.Max(MathF.Abs(a.R - b.R), MathF.Max(MathF.Abs(a.G - b.G), MathF.Abs(a.B - b.B)));
            if (!(d <= 1e-3f)) colorMismatch++;
        }

        int allowed = (int)(pixels * MaxMismatchShare);
        bool ok = objectMismatch <= allowed && primitiveMismatch <= allowed && maxDistanceError <= 1e-3f
                  && colorMismatch <= allowed && seen.Count == ProbeScene.VisibleObjects
                  && !seen.Contains(scene.HiddenWall);
        string report = $"scene {view.Width}x{view.Height} traced on GPU vs CPU (hybrid): {hits} hits on {seen.Count} objects, " +
                        $"{objectMismatch} object / {primitiveMismatch} triangle mismatches, max distance error {maxDistanceError:G3}, " +
                        $"{colorMismatch} shaded pixels differ; first frame {firstMs:F1} ms, then {steadyMs:F2} ms/frame";
        if (!ok) Log.Error($"Vulkan probe: {report}" + (seen.Contains(scene.HiddenWall) ? " (back-facing single-sided wall was hit)" : ""));
        return (ok, report);
    }

    /// <summary>Largest per-channel difference a GPU-shaded pixel may have from the CPU one before it counts as different.</summary>
    private const float ShadingTolerance = 0.05f;
    /// <summary>Share of pixels allowed to differ: silhouettes, shadow and refraction edges hit by rays that differ in the last bits.</summary>
    private const double MaxShadingMismatchShare = 0.01;

    /// <summary>
    /// Renders <paramref name="scene"/> (already started) once per variant with the GPU shading path and with the CPU
    /// tracer and compares the colors: one report line per variant. <paramref name="variants"/> switch the scene's
    /// shaders (e.g. <c>scene.Lighting = ...</c>); null = the scene as it is. Returns an empty list when the GPU
    /// backend cannot start (see <see cref="Run"/> for why).
    /// </summary>
    public static IReadOnlyList<string> CompareShading(Scene scene, IEnumerable<(string Name, Action Apply)>? variants = null,
        int width = 160, int height = 48)
    {
        var lines = new List<string>();
        try
        {
            using var tracer = new GpuRayTracer();
            tracer.CompileInBackground = false; // compare GPU-shaded frames from the first one
            var view = new RenderView(width, height, ConsoleScreen.CharacterAspect, 5);
            foreach ((string name, Action apply) in variants ?? [("scene", () => { })])
            {
                apply();
                lines.Add(CompareFrames(tracer, scene, in view, name).Report);
            }
        }
        catch (Exception ex)
        {
            Log.Warning("GPU shading comparison failed", ex);
            lines.Add($"GPU shading comparison failed: {ex.Message}");
        }
        return lines;
    }

    /// <summary>One frame shaded on the GPU (generated shaders) vs the CPU tracer, with timings.</summary>
    private static (bool Ok, string Report) CompareFrames(GpuRayTracer tracer, Scene scene, in RenderView view, string name)
    {
        int pixels = view.Width * view.Height;
        var gpu = new ColorF[pixels];
        var cpu = new ColorF[pixels];

        tracer.UseGpuShading = true;
        var watch = System.Diagnostics.Stopwatch.StartNew();
        tracer.Render(scene, in view, gpu);
        double firstMs = watch.Elapsed.TotalMilliseconds;
        if (!tracer.LastFrameShadedOnGpu)
        {
            string fallback = $"{name}: not shaded on the GPU (the log says why), first frame {firstMs:F1} ms";
            Log.Error($"Vulkan probe: {fallback}");
            return (false, fallback);
        }
        const int Repeats = 10;
        watch.Restart();
        for (int i = 0; i < Repeats; i++) tracer.Render(scene, in view, gpu);
        double gpuMs = watch.Elapsed.TotalMilliseconds / Repeats;

        using var cpuTracer = new CpuRayTracer();
        cpuTracer.Render(scene, in view, cpu); // warm-up (scene BVH, JIT)
        watch.Restart();
        for (int i = 0; i < Repeats; i++) cpuTracer.Render(scene, in view, cpu);
        double cpuMs = watch.Elapsed.TotalMilliseconds / Repeats;

        int different = 0, worst = 0;
        float maxError = 0f;
        double sum = 0;
        for (int i = 0; i < pixels; i++)
        {
            ColorF a = gpu[i], b = cpu[i];
            float d = MathF.Max(MathF.Abs(a.R - b.R), MathF.Max(MathF.Abs(a.G - b.G), MathF.Abs(a.B - b.B)));
            if (!(d <= ShadingTolerance)) different++;
            if (!(d <= maxError)) { maxError = d; worst = i; } // NaN counts as the worst
            sum += float.IsFinite(d) ? d : 1.0;
        }

        bool ok = different <= pixels * MaxShadingMismatchShare;
        string report = $"{name}: GPU shading vs CPU {view.Width}x{view.Height}: {different} of {pixels} pixels differ by > {ShadingTolerance} " +
                        $"(mean {sum / pixels:G2}, max {maxError:G3} at {worst % view.Width},{worst / view.Width}); " +
                        $"GPU first frame {firstMs:F0} ms (pipeline build), then {gpuMs:F2} ms/frame, CPU {cpuMs:F2} ms/frame" +
                        (ok ? "" : " — MISMATCH");
        if (!ok) Log.Error($"Vulkan probe: {report}");
        return (ok, report);
    }

    /// <summary>Test scene for <see cref="CheckSceneTracing"/>; the camera looks along +X.</summary>
    private sealed class ProbeScene : Scene
    {
        /// <summary>Objects the camera must see: two spheres, the cube, the floor, the double-sided wall.</summary>
        public const int VisibleObjects = 5;

        public Object3d HiddenWall { get; } = Primitives.Plane(5f);

        public override void Start()
        {
            SetMainCamera(new Camera(new Vector3(-7, 1, 0), Vector3.Zero));
            AddDisplaysObject(new Sphere(new Vector3(0, 0, -1.8f), new Vector3(0.3f, 0.5f, 0), 1f));
            AddDisplaysObject(new Sphere(new Vector3(3, 0.8f, 2.2f), Vector3.Zero, 1.5f));

            Object3d cube = Primitives.Cube(1.6f);
            cube.Position = new Vector3(0, 0, 1.6f);
            cube.LocalRotate = new Vector3(0.4f, 0.7f, 0.2f);
            AddDisplaysObject(cube);

            Object3d floor = Primitives.Plane(30f);
            floor.Position = new Vector3(0, -1.2f, 0);
            floor.Material = Material.From(new ChessShader { Scale = 1f, ColorB = new ColorF(0.2f, 0.3f, 0.6f) });
            AddDisplaysObject(floor);

            // Walls turned so their front (+Y normal → +X) faces away from the camera: only the double-sided one shows.
            HiddenWall.Position = new Vector3(8, 1.5f, -3.5f);
            HiddenWall.LocalRotate = new Vector3(0, 0, -MathF.PI / 2);
            AddDisplaysObject(HiddenWall);

            Object3d shownWall = Primitives.Plane(5f);
            shownWall.Position = new Vector3(8, 1.5f, 3.5f);
            shownWall.LocalRotate = new Vector3(0, 0, -MathF.PI / 2);
            shownWall.DoubleSided = true;
            AddDisplaysObject(shownWall);

            AddLight(new Light(new Vector3(-3, 6, -2), 30f));
            Background = BackgroundModel.From(new GradientSky());
        }

        public override void Update() { }
    }

    /// <summary>Adapter list for the failure report (the instance may work even when no device is suitable).</summary>
    private static string[] TryListAdapters()
    {
        try
        {
            using var instance = new VulkanInstance("Neo 3D probe");
            return instance.EnumerateAdapters().Select(a => a.ToString()).ToArray();
        }
        catch (Exception ex)
        {
            Log.Debug($"Vulkan adapter listing failed: {ex.Message}");
            return [];
        }
    }
}
