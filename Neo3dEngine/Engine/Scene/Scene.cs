using Neo3dEngine.LowLevel;

namespace Neo3dEngine;

public abstract class Scene
{
    private readonly List<IDisplays> _allDisplays = new List<IDisplays>();
    private readonly List<Light> _allLight = new List<Light>();
    private Camera _renderCamera = new Camera(Vector3.Zero, Vector3.Zero);

    protected Scene()
    {
        Tracer = new CpuRayTracer(this);
    }

    internal CpuRayTracer Tracer { get; }
    internal List<IDisplays> DisplayList => _allDisplays;
    internal List<Light> LightList => _allLight;
    internal Camera MainCamera => _renderCamera;

    public readonly UIManager UI = new UIManager();

    /// <summary>Lighting shader used for every surface in the scene.</summary>
    public LightingModel Lighting { get; set; } = LightingModel.From(new LambertLighting());

    protected void SetMainCamera(Camera camera)
    { _renderCamera = camera; }
    protected void AddDisplaysObject(IDisplays @object)
    { _allDisplays.Add(@object); }

    protected void AddLight(Light light)
    { _allLight.Add(light); }

    public abstract void Start();
    public abstract void Update();
}
