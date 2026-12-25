using System.Runtime.InteropServices;

namespace Neo3dEngine.LowLevel;

/// <summary>
/// CPU backend. Mirrors the stages of a GPU ray tracing pipeline:
/// raygen (<see cref="Render"/>: camera ray per pixel) → traversal (<see cref="TraceClosest"/>: scene BVH,
/// then each mesh's own BVH) → closest-hit (surface shader, then the lighting shader: Ambient once + Direct
/// per light) → miss (background shader). Shaders re-enter the pipeline through the intrinsics
/// (<see cref="SurfaceData.TraceRay"/>, <see cref="SurfaceData.Occluded"/>, <see cref="LightSample.Visibility"/>).
/// All appearance math lives in shaders; this class only moves rays around.
/// </summary>
internal sealed class CpuRayTracer : IRayTracer
{
    /// <summary>Offset of secondary/shadow ray origins from the surface, to avoid self-hits.</summary>
    internal const float SurfaceBias = 0.01f;

    // Per-frame state. Written by Render on the game thread before the parallel loop, then only read.
    private Scene _scene = null!;
    private LightData[] _lights = [];
    private int _lightCount;
    private float _time;
    private int _maxBounces;

    // Scene acceleration structure (TLAS), rebuilt every frame: objects with finite bounds go into the
    // BVH, the rest (custom IDisplays without bounds) are tested against every ray.
    private readonly Bvh _tlas = new();
    private IDisplays[] _bounded = [];
    private IDisplays[] _unbounded = [];
    private int _unboundedCount;
    private Aabb[] _boxes = [];

    public string Name => "CPU";

    public void Render(Scene scene, in RenderView view, ColorF[] target)
    {
        BeginFrame(scene);

        RenderView v = view;
        Camera camera = scene.MainCamera;
        uint frameSeed = FrameSeed(v.FrameIndex);

        Parallel.For(0, v.Height, y =>
        {
            for (int x = 0; x < v.Width; x++)
            {
                int index = y * v.Width + x;
                Ray ray = camera.GetRayForUv(v.GetUV(x, y));
                uint seed = ShaderMath.Hash((uint)index ^ frameSeed);
                target[index] = TraceRadiance(in ray, float.PositiveInfinity, 0, seed).Color;
            }
        });
    }

    /// <summary>
    /// Per-frame setup (game thread): transforms, light snapshot, scene BVH. <see cref="Render"/> calls it; a hybrid
    /// backend that finds primary hits elsewhere calls it before <see cref="ShadePrimary"/> / <see cref="Miss"/>.
    /// </summary>
    internal void BeginFrame(Scene scene)
    {
        _scene = scene;
        _time = scene.Time;
        _maxBounces = scene.MaxBounces;
        scene.SyncTransforms();
        SnapshotLights(scene);
        BuildSceneBvh(scene);
    }

    /// <summary>Per-frame part of the pixel seed: <c>seed = Hash(pixelIndex ^ FrameSeed(frame))</c>.</summary>
    internal static uint FrameSeed(int frameIndex) => ShaderMath.Hash((uint)frameIndex * 0x9E3779B9u + 1u);

    /// <summary>Shades a camera-ray hit found by another traversal (depth 0). Thread-safe after <see cref="BeginFrame"/>.</summary>
    internal ColorF ShadePrimary(in Ray ray, in RayHit hit, uint seed) => Shade(in ray, in hit, 0, seed);

    /// <summary>Background color of a ray that hit nothing.</summary>
    internal ColorF Miss(in Ray ray) => _scene.Background.Evaluate(ray.RayDirection, _time);

    /// <summary>One radiance ray: closest hit → shaders, or background on a miss.</summary>
    internal TraceResult TraceRadiance(in Ray ray, float maxDistance, int depth, uint seed)
    {
        if (depth > _maxBounces) return new TraceResult(false, float.PositiveInfinity, ColorF.Black);

        RayHit hit = RayHit.None(maxDistance);
        if (!TraceClosest(ray, ref hit))
        {
            return new TraceResult(false, float.PositiveInfinity, _scene.Background.Evaluate(ray.RayDirection, _time));
        }

        return new TraceResult(true, hit.Distance, Shade(in ray, in hit, depth, seed));
    }

    /// <summary>Closest-hit stage: surface shader, then lighting shader.</summary>
    private ColorF Shade(in Ray ray, in RayHit hit, int depth, uint seed)
    {
        IDisplays target = hit.Object!;
        SurfaceInput input = target.GetSurface(in ray, in hit).WithFrame(_time, seed);

        var surface = new SurfaceData(in input, this, depth);
        target.Material.Evaluate(in input, ref surface);

        LightingModel lighting = _scene.Lighting;
        ColorF color = lighting.Ambient(in surface);

        // Shadow rays start on the side the surface is seen from (matters for double-sided meshes).
        float side = input.GeometricNormal * ray.RayDirection <= 0f ? 1f : -1f;
        Vector3 shadowOrigin = input.Position + input.GeometricNormal * (SurfaceBias * side);
        for (int i = 0; i < _lightCount; i++)
        {
            ref readonly LightData light = ref _lights[i];

            Vector3 direction;
            float distance;
            if (light.Type == LightType.Directional)
            {
                direction = -light.Direction;
                distance = float.PositiveInfinity;
            }
            else
            {
                Vector3 toLight = light.Position - surface.Position;
                distance = toLight.Length();
                if (distance <= 0f) continue;
                direction = toLight / distance;
            }

            var sample = new LightSample(in light, direction, distance, this, shadowOrigin);
            color += lighting.Direct(in surface, in sample);
        }

        return color;
    }

    public bool TraceClosest(in Ray ray, ref RayHit hit)
    {
        var visitor = new DisplayVisitor(_bounded);
        bool found = _tlas.Traverse(in ray, ref hit, ref visitor, anyHit: false);

        foreach (IDisplays display in _unbounded.AsSpan(0, _unboundedCount))
        {
            found |= display.Intersect(in ray, ref hit);
        }
        return found;
    }

    /// <summary>Any-hit query: stops at the first object closer than <paramref name="maxDistance"/>.</summary>
    public bool Occluded(in Ray ray, float maxDistance)
    {
        RayHit hit = RayHit.None(maxDistance);
        var visitor = new DisplayVisitor(_bounded);
        if (_tlas.Traverse(in ray, ref hit, ref visitor, anyHit: true)) return true;

        foreach (IDisplays display in _unbounded.AsSpan(0, _unboundedCount))
        {
            hit = RayHit.None(maxDistance);
            if (display.Intersect(in ray, ref hit)) return true;
        }
        return false;
    }

    private void BuildSceneBvh(Scene scene)
    {
        Span<IDisplays> displays = CollectionsMarshal.AsSpan(scene.DisplayList);
        if (_bounded.Length < displays.Length)
        {
            _bounded = new IDisplays[displays.Length];
            _unbounded = new IDisplays[displays.Length];
            _boxes = new Aabb[displays.Length];
        }

        int boundedCount = 0;
        _unboundedCount = 0;
        foreach (IDisplays display in displays)
        {
            Aabb box = display.Bounds;
            if (box.IsEmpty) continue;                       // nothing to hit (e.g. a mesh without triangles)
            if (box.IsFinite)
            {
                _boxes[boundedCount] = box;
                _bounded[boundedCount++] = display;
            }
            else
            {
                _unbounded[_unboundedCount++] = display;
            }
        }

        // Stale references past the counts would keep removed objects alive; clear them.
        Array.Clear(_bounded, boundedCount, _bounded.Length - boundedCount);
        Array.Clear(_unbounded, _unboundedCount, _unbounded.Length - _unboundedCount);

        _tlas.Build(_boxes.AsSpan(0, boundedCount));
    }

    private readonly struct DisplayVisitor(IDisplays[] displays) : IBvhVisitor
    {
        public bool Visit(int primitive, in Ray ray, ref RayHit hit) => displays[primitive].Intersect(in ray, ref hit);
    }

    private void SnapshotLights(Scene scene)
    {
        List<Light> lights = scene.LightList;
        if (_lights.Length < lights.Count) _lights = new LightData[lights.Count];
        for (int i = 0; i < lights.Count; i++) _lights[i] = new LightData(lights[i]);
        _lightCount = lights.Count;
    }

    public void Dispose() { }
}
