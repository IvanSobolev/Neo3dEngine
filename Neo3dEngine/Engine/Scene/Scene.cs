namespace Neo3dEngine;

public abstract class Scene
{
    private readonly List<IDisplays> _allDisplays = new List<IDisplays>();
    private readonly List<Light> _allLight = new List<Light>();
    private Camera _renderCamera = new Camera(Vector3.Zero, Vector3.Zero);

    // Mutable lists for the CPU tracer's hot loops (spans over the backing arrays).
    internal List<IDisplays> DisplayList => _allDisplays;
    internal List<Light> LightList => _allLight;

    /// <summary>Everything that can be hit by rays. Read-only view, e.g. for GPU upload.</summary>
    public IReadOnlyList<IDisplays> Displays => _allDisplays;
    public IReadOnlyList<Light> Lights => _allLight;
    public Camera MainCamera => _renderCamera;

    public readonly UIManager UI = new UIManager();

    /// <summary>Lighting shader used for every surface in the scene.</summary>
    public LightingModel Lighting { get; set; } = LightingModel.From(new LambertLighting());

    /// <summary>Background (miss) shader: what rays that hit nothing see.</summary>
    public BackgroundModel Background { get; set; } = BackgroundModel.From(new SolidBackground(ColorF.Black));

    /// <summary>
    /// Limit for secondary rays (<see cref="SurfaceData.TraceRay"/>): a ray deeper than this returns black.
    /// Higher = deeper mirror-in-mirror and glass, but cost can grow exponentially.
    /// </summary>
    public int MaxBounces { get; set; } = 4;

    /// <summary>Shader time in seconds (<see cref="SurfaceInput.Time"/>). Advanced by the frame loop × <see cref="TimeScale"/>.</summary>
    public float Time { get; set; }

    /// <summary>Speed of <see cref="Time"/>: 0 pauses shader animation, 1 = real time.</summary>
    public float TimeScale { get; set; } = 1f;

    /// <summary>Set by <see cref="SwitchTo"/>; the frame loop swaps scenes after this frame's Update.</summary>
    internal Scene? RequestedScene { get; private set; }

    /// <summary>Set by <see cref="Quit"/>; the frame loop stops after this frame's Update.</summary>
    internal bool QuitRequested { get; private set; }

    /// <summary>Replaces this scene with <paramref name="next"/> (its <see cref="Start"/> runs first) after the current Update.</summary>
    protected void SwitchTo(Scene next) => RequestedScene = next;

    /// <summary>Stops the frame loop after the current Update (same as pressing Escape).</summary>
    protected void Quit() => QuitRequested = true;

    internal void ClearRequests()
    {
        RequestedScene = null;
        QuitRequested = false;
    }

    /// <summary>
    /// Game thread, start of every render: lets objects cache their transforms (rotation matrices,
    /// world bounds) for the render threads. Backends call it before tracing.
    /// </summary>
    internal void SyncTransforms()
    {
        _renderCamera.SyncTransform();
        foreach (IDisplays display in _allDisplays)
        {
            if (display is GameObject gameObject) gameObject.SyncTransform();
        }
    }

    protected void SetMainCamera(Camera camera)
    { _renderCamera = camera; }
    protected void AddDisplaysObject(IDisplays @object)
    { _allDisplays.Add(@object); }

    protected void AddLight(Light light)
    { _allLight.Add(light); }

    public abstract void Start();
    public abstract void Update();
}
