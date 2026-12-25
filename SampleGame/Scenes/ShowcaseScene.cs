using Neo3dEngine;
using SampleGame.Shaders;
using static Neo3dEngine.ShaderMath;

namespace SampleGame.Scenes;

/// <summary>
/// Shader showcase: one scene, many materials, switchable lighting models, backgrounds and lights.
/// Every visual difference between the modes comes from shaders; the engine code is the same.
/// </summary>
public class ShowcaseScene : Scene
{
    private readonly Camera _camera = new Camera(new Vector3(0, 0.6f, 0), Vector3.Zero);
    private Vector3 _cameraPosition = new Vector3(0, 0.6f, 0);

    // ---- Lighting modes (keys 1..7) ----
    private readonly (string Name, LightingModel Model)[] _lightingModes =
    [
        ("Lambert",        LightingModel.From(new LambertLighting { AmbientColor = new ColorF(0.05f) })),
        ("Toon",           LightingModel.From(new ToonLighting())),
        ("Ray traced",     LightingModel.From(new RaytracedLighting())),
        ("Cinematic",      LightingModel.From(new CinematicLighting())),
        ("Fake (cheap)",   LightingModel.From(new FakeLighting { Environment = new GradientSky { SunDirection = SunDirection } })),
        ("Debug: normals", LightingModel.From(new DebugLighting(DebugView.Normals))),
        ("Debug: UV",      LightingModel.From(new DebugLighting(DebugView.UV))),
    ];
    private int _lightingIndex = 2;

    // ---- Backgrounds (key B) ----
    private static readonly Vector3 SunDirection = Normalize(new Vector3(-0.45f, 0.55f, 0.5f)); // towards the sun
    private readonly (string Name, BackgroundModel Model)[] _backgrounds =
    [
        ("Day sky", BackgroundModel.From(new GradientSky { SunDirection = SunDirection })),
        ("Night",   BackgroundModel.From(new StarfieldSky())),
        ("Black",   BackgroundModel.From(new SolidBackground(ColorF.Black))),
    ];
    private int _backgroundIndex;

    // ---- Lights (keys Z / X / C) ----
    private readonly Light _sun = Light.Directional(-SunDirection, 0.75f);
    private readonly Light _orbitLight = new Light(new Vector3(7, 1.5f, 0), 3f);
    private readonly Light _spotLight = Light.Spot(new Vector3(5, 5, 4.5f), new Vector3(3.5f, -6, -1.9f), 0.32f, 30f);
    private readonly Light[] _lights;
    private readonly bool[] _lightOn = [true, true, true];

    // ---- Objects ----
    private readonly Object3d _floor = Primitives.Plane(60f, 30f);
    private readonly Sphere _glass = new Sphere(new Vector3(6, 0, 0), Vector3.Zero);
    private readonly Sphere _mirror = new Sphere(new Vector3(8.5f, 0, -2.6f), Vector3.Zero);
    private readonly Sphere _marble = new Sphere(new Vector3(8.5f, 0, 2.6f), Vector3.Zero);
    private readonly Sphere _bumpy = new Sphere(new Vector3(11.5f, -0.2f, 0), Vector3.Zero, 0.8f);
    private readonly Sphere _glow = new Sphere(new Vector3(7, 1.6f, 0), Vector3.Zero, 0.3f);
    private readonly Object3d _brickCube = Primitives.Cube(1.4f);
    private readonly Object3d _rainbowCube = Primitives.Cube(1.0f);
    private readonly Object3d _glassCube = Primitives.Cube(0.8f);
    private readonly Sphere _metalSphere = new Sphere(new Vector3(11.5f, -0.3f, -3f), Vector3.Zero, 0.7f);
    private Object3d? _monkey;

    private bool _wasKeyDown;

    public ShowcaseScene()
    {
        _sun.Color = new ColorF(1f, 0.92f, 0.8f);
        _sun.Radius = 0.08f;

        _orbitLight.Color = new ColorF(1f, 0.55f, 0.2f);
        _orbitLight.Radius = 0.25f;

        _spotLight.Color = new ColorF(0.3f, 0.8f, 1f);
        _spotLight.Radius = 0.3f;

        _lights = [_sun, _orbitLight, _spotLight];
    }

    public override void Start()
    {
        // Floor: glossy checkerboard.
        _floor.Position = new Vector3(0, -1, 0);
        _floor.Material = Material.From(new ChessShader
        {
            Scale = 1f,
            ColorA = new ColorF(0.85f, 0.85f, 0.82f),
            ColorB = new ColorF(0.18f, 0.18f, 0.2f),
            Reflectivity = 0.12f,
            Roughness = 0.08f,
        });

        _glass.Material = Material.From(new GlassShader(new ColorF(0.9f, 0.97f, 1f)));
        _mirror.Material = Material.From(new MirrorShader(new ColorF(1f, 0.85f, 0.55f), 0.9f) { Roughness = 0.05f });
        _marble.Material = Material.From(new MarbleShader());
        _bumpy.Material = Material.From(new BumpyShader(new ColorF(0.4f, 0.9f, 0.5f)));
        _glow.Material = Material.From(new PulseGlowShader(new ColorF(1f, 0.4f, 0.8f), 3f));

        // Brick cube: color, normal and roughness maps (generated at startup; .bmp files work the same
        // way via Texture2D.LoadBmp — color maps with srgb: true, data maps without).
        _brickCube.Position = new Vector3(4.5f, -0.3f, -2.6f);
        _brickCube.Material = Material.From(new StandardShader
        {
            BaseColorMap = CreateBrickTexture(),
            NormalMap = CreateBrickNormalMap(),
            NormalStrength = 1.5f,
            Roughness = 1f,
            RoughnessMap = Texture2D.Create(64, 64, (x, y) => new ColorF(BrickHeight(x, y) > 0.5f ? 0.35f : 1f)),
            Tiling = new Vector2(2, 2),
        });

        // Metal sphere: a metallic map makes gold stripes on dark plastic, a roughness map adds smudges.
        _metalSphere.Material = Material.From(new StandardShader
        {
            BaseColor = new ColorF(1f, 0.78f, 0.4f),
            Metallic = 1f,
            MetallicMap = Texture2D.Create(64, 32, (x, y) => new ColorF(y / 4 % 2 == 0 ? 1f : 0f)),
            Roughness = 1f,
            RoughnessMap = Texture2D.Create(64, 32, (x, y) => new ColorF(0.05f + Fbm(new Vector3(x * 0.15f, y * 0.15f, 0), 3) * 0.3f)),
        });

        // Glass cube: meshes need DoubleSided so refracted rays find the faces they leave through.
        _glassCube.Position = new Vector3(6.4f, -0.6f, -2.6f);
        _glassCube.DoubleSided = true;
        _glassCube.Material = Material.From(new GlassShader(new ColorF(0.75f, 1f, 0.85f)));

        _rainbowCube.Position = new Vector3(4.5f, -0.5f, 2.6f);
        _rainbowCube.Material = Material.From(new RainbowShader());

        string monkeyPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "monkey.obj");
        if (File.Exists(monkeyPath))
        {
            _monkey = ObjLoader.Load(monkeyPath);
            _monkey.Position = new Vector3(12.5f, 0.2f, 3.2f);
            _monkey.LocalRotate = new Vector3(0, -2.2f, 0);
            _monkey.Material = Material.From(new MirrorShader(new ColorF(0.95f, 0.75f, 0.35f), 0.55f));
            AddDisplaysObject(_monkey);
        }


        AddDisplaysObject(_floor);
        AddDisplaysObject(_glass);
        AddDisplaysObject(_mirror);
        AddDisplaysObject(_marble);
        AddDisplaysObject(_bumpy);
        AddDisplaysObject(_glow);
        AddDisplaysObject(_brickCube);
        AddDisplaysObject(_rainbowCube);
        AddDisplaysObject(_glassCube);
        AddDisplaysObject(_metalSphere);

        foreach (var light in _lights) AddLight(light);

        _camera.LocalRotate.Z = -0.12f;
        SetMainCamera(_camera);
        ApplyModes();
    }

    public override void Update()
    {
        float dt = GameTime.GetDeltaTime();
        HandleModeKeys();
        MoveCamera(dt);
        Animate();
        DrawHud();
    }

    private void Animate()
    {
        float t = Time;

        // The orange light and the glowing sphere orbit the glass sphere.
        _orbitLight.Position = new Vector3(7 + Cos(t * 0.7f) * 2.8f, 1.4f, Sin(t * 0.7f) * 2.8f);
        _glow.Position = new Vector3(7 + Cos(t * 0.7f + 3.14f) * 2.2f, 1.3f + Sin(t * 1.3f) * 0.3f, Sin(t * 0.7f + 3.14f) * 2.2f);

        _brickCube.LocalRotate = new Vector3(0, t * 0.5f, 0);
        _rainbowCube.LocalRotate = new Vector3(t * 0.3f, t * 0.8f, 0);
        _glassCube.LocalRotate = new Vector3(0.6f, t * 0.4f, 0.3f);
        _metalSphere.LocalRotate = new Vector3(0, t * 0.6f, 0.4f);
    }

    private void HandleModeKeys()
    {
        ConsoleKey? pressed = null;
        ConsoleKey[] keys =
        [
            ConsoleKey.D1, ConsoleKey.D2, ConsoleKey.D3, ConsoleKey.D4, ConsoleKey.D5, ConsoleKey.D6, ConsoleKey.D7,
            ConsoleKey.B, ConsoleKey.P, ConsoleKey.Z, ConsoleKey.X, ConsoleKey.C,
        ];
        foreach (var key in keys)
        {
            if (Input.IsGetKey(key)) { pressed = key; break; }
        }

        // React once per press, not every frame the key is held.
        bool isDown = pressed is not null;
        if (!isDown || _wasKeyDown) { _wasKeyDown = isDown; return; }
        _wasKeyDown = true;

        switch (pressed)
        {
            case >= ConsoleKey.D1 and <= ConsoleKey.D7:
                _lightingIndex = pressed.Value - ConsoleKey.D1;
                break;
            case ConsoleKey.B:
                _backgroundIndex = (_backgroundIndex + 1) % _backgrounds.Length;
                break;
            case ConsoleKey.P:
                TimeScale = TimeScale > 0f ? 0f : 1f;
                break;
            case ConsoleKey.Z: Toggle(0); break;
            case ConsoleKey.X: Toggle(1); break;
            case ConsoleKey.C: Toggle(2); break;
        }
        ApplyModes();
    }

    /// <summary>Names of the lighting modes (keys 1..7) and backgrounds (key B), for tools such as <c>gpu-info</c>.</summary>
    public string[] LightingModeNames => _lightingModes.Select(m => m.Name).ToArray();
    public string[] BackgroundNames => _backgrounds.Select(b => b.Name).ToArray();

    /// <summary>Same as pressing the lighting key and cycling backgrounds: selects both by index.</summary>
    public void SetModes(int lighting, int background)
    {
        _lightingIndex = lighting;
        _backgroundIndex = background;
        ApplyModes();
    }

    private void Toggle(int light) => _lightOn[light] = !_lightOn[light];

    private void ApplyModes()
    {
        Lighting = _lightingModes[_lightingIndex].Model;
        Background = _backgrounds[_backgroundIndex].Model;
        for (int i = 0; i < _lights.Length; i++)
        {
            // Lights are plain data: "off" = zero intensity, no shader change needed.
            _lights[i].Intensity = _lightOn[i] ? DefaultIntensity(i) : 0f;
        }
    }

    private static float DefaultIntensity(int light) => light switch { 0 => 0.75f, 1 => 3f, _ => 30f };

    private void MoveCamera(float dt)
    {
        const float rotateSpeed = 1.5f;
        const float moveSpeed = 4.0f;

        if (Input.IsGetKey(ConsoleKey.LeftArrow)) _camera.LocalRotate.Y += rotateSpeed * dt;
        if (Input.IsGetKey(ConsoleKey.RightArrow)) _camera.LocalRotate.Y -= rotateSpeed * dt;
        if (Input.IsGetKey(ConsoleKey.UpArrow)) _camera.LocalRotate.Z += rotateSpeed * dt;
        if (Input.IsGetKey(ConsoleKey.DownArrow)) _camera.LocalRotate.Z -= rotateSpeed * dt;
        _camera.LocalRotate.Z = Math.Clamp(_camera.LocalRotate.Z, -1.5f, 1.5f);
        _camera.LocalRotate.X = 0;

        Vector3 forward = new Vector3(1, 0, 0).Rotate(_camera.LocalRotate);
        Vector3 right = new Vector3(0, 0, 1).Rotate(_camera.LocalRotate);

        if (Input.IsGetKey(ConsoleKey.W)) _cameraPosition += forward * moveSpeed * dt;
        if (Input.IsGetKey(ConsoleKey.S)) _cameraPosition -= forward * moveSpeed * dt;
        if (Input.IsGetKey(ConsoleKey.D)) _cameraPosition += right * moveSpeed * dt;
        if (Input.IsGetKey(ConsoleKey.A)) _cameraPosition -= right * moveSpeed * dt;
        if (Input.IsGetKey(ConsoleKey.Spacebar)) _cameraPosition.Y += moveSpeed * dt;
        if (Input.IsShift) _cameraPosition.Y -= moveSpeed * dt;

        _camera.Position = _cameraPosition;
    }

    private void DrawHud()
    {
        UI.Clear();
        string lights = $"{(_lightOn[0] ? "SUN" : "sun")} {(_lightOn[1] ? "ORBIT" : "orbit")} {(_lightOn[2] ? "SPOT" : "spot")}";
        UI.AddText($" Lighting [1-7]: {_lightingModes[_lightingIndex].Name,-15} Sky [B]: {_backgrounds[_backgroundIndex].Name,-8}" +
                   $" Lights [Z/X/C]: {lights}   Time [P]: {(TimeScale > 0 ? "running" : "paused")} ",
            new Vector2Int(0, 1), Color.White);
        UI.AddText(" WASD/Space/Shift move, arrows look, Esc quit ", new Vector2Int(0, 2), Color.Gray);
    }

    /// <summary>Brick height field: 1 on bricks, 0 in the mortar (same 64×64 layout as the color texture).</summary>
    private static float BrickHeight(int x, int y)
    {
        x = ((x % 64) + 64) % 64;
        y = ((y % 64) + 64) % 64;
        int row = y / 16;
        int shiftedX = x + (row % 2) * 16;
        return y % 16 < 2 || shiftedX % 32 < 2 ? 0f : 1f;
    }

    /// <summary>
    /// Tangent-space normal map from the brick height field: slope → normal, packed into RGB as n * 0.5 + 0.5.
    /// Texture rows go down while +V goes up, hence the sign of the Y slope.
    /// </summary>
    private static Texture2D CreateBrickNormalMap()
    {
        return Texture2D.Create(64, 64, (x, y) =>
        {
            float du = (BrickHeight(x + 1, y) - BrickHeight(x - 1, y)) * 0.5f;
            float dv = (BrickHeight(x, y - 1) - BrickHeight(x, y + 1)) * 0.5f;
            Vector3 n = Normalize(new Vector3(-du, -dv, 1f));
            return new ColorF(n.X * 0.5f + 0.5f, n.Y * 0.5f + 0.5f, n.Z * 0.5f + 0.5f);
        });
    }

    /// <summary>64×64 brick texture generated in code (a .bmp could be loaded with Texture2D.LoadBmp instead).</summary>
    private static Texture2D CreateBrickTexture()
    {
        const int size = 64;
        var mortar = new ColorF(0.75f, 0.72f, 0.66f);
        return Texture2D.Create(size, size, (x, y) =>
        {
            int row = y / 16;
            int shiftedX = x + (row % 2) * 16;
            bool isMortar = y % 16 < 2 || shiftedX % 32 < 2;
            if (isMortar) return mortar;

            // Per-brick color variation from a hash of the brick's id.
            uint brick = Hash((uint)(row * 131 + shiftedX / 32));
            float shade = 0.75f + (brick >> 24) / 255f * 0.35f;
            float grain = Noise(new Vector3(x * 0.35f, y * 0.35f, 0)) * 0.15f;
            return new ColorF(0.62f, 0.24f, 0.16f) * (shade - grain);
        });
    }
}
