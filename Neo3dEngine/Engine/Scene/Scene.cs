// SPDX-License-Identifier: GPL-3.0-or-later
// by bitzuka <bitzuka.koutnet@gmail.com>
// author of project IvanSobolev https://github.com/IvanSobolev

using Neo3dEngine.LowLevel;

namespace Neo3dEngine;

public abstract class Scene
{
    private readonly IDisplaysManagerAsync _displaysManager;
    private readonly List<IDisplays> _allDisplays = new List<IDisplays>();
    private readonly List<Light> _allLight = new List<Light>();
    private Camera _renderCamera = new Camera(Vector3.Zero, Vector3.Zero);
    
    protected Scene() : this(new DisplayManager()) { }
    
    internal Scene(IDisplaysManagerAsync displaysManager)
    {
        _displaysManager = displaysManager;
    }
    
    internal IReadOnlyList<IDisplays> Displays => _allDisplays;
    internal IReadOnlyList<Light> Lights => _allLight;
    internal Camera MainCamera => _renderCamera;
    
    public readonly UIManager UI = new UIManager();

    protected void SetMainCamera(Camera camera)
    { _renderCamera = camera; }
    protected void AddDisplaysObject(IDisplays @object)
    { _allDisplays.Add(@object); }

    protected void AddLight(Light light)
    { _allLight.Add(light); }
    
    public abstract void Start();
    public abstract void Update();

    public virtual (int Brightness, Color Color) GetPixelData(Vector2 uv)
    {
        Ray ray = _renderCamera.GetRayForUv(uv);

        var renderData = _displaysManager.FindClosestIntersection(ray, _allDisplays);

        if (Math.Abs(renderData.Intersection - (-1)) < 0.2)
        {
            return (0, Color.Black);
        }

        int maxBrightness = 0;
        foreach (var light in _allLight)
        {
            var brightness = light.PointBright(renderData, _allDisplays, _displaysManager);
            if (brightness > maxBrightness)
            {
                maxBrightness = brightness;
            }
        }

        return (maxBrightness, renderData.Color);
    }
}
