using ManagementGrid.Content;
using ManagementGrid.Shaders;
using Neo3dEngine;
using static Neo3dEngine.ShaderMath;

namespace ManagementGrid.Scenes;

/// <summary>
/// Управленческая решётка 9×9 в 3D. Команда (розовые шары) и руководитель (золотой шар) стоят в клетке
/// выбранной позиции, свет показывает метафору стиля: прожектор = единоличная власть, мягкий свет со всех
/// сторон = участие, полумрак сбоку = попустительство. Панель справа — страницы (<see cref="ScenePage"/>):
/// позиция решётки, сводная схема, методы, стили Левина и симулятор руководителя.
/// Эта часть — 3D, ввод и камера; страницы панели — в GridScene.Pages.cs.
/// </summary>
public partial class GridScene(ScenePage startPage = ScenePage.Style) : Scene
{
    private const int TeamSize = 6;
    private const float EmployeeRadius = 0.22f;
    private const float LeaderRadius = 0.34f;
    private const float TourSeconds = 9f;
    private static readonly Vector3 GridCenter = new(4.5f, 0f, 4.5f);

    private readonly ManagementStyle[] _styles = StyleCatalog.All;
    private readonly MethodGroup[] _methods = MethodCatalog.All;
    private readonly LewinStyle[] _lewin = LewinCatalog.All;
    private readonly ManagerSimulator _simulator = new();

    private ScenePage _page = ScenePage.Style;
    private int _styleIndex = 4; // 9.9
    private int _methodIndex;
    private int _lewinIndex;

    // ---- Объекты ----
    private readonly Object3d _floor = Primitives.Plane(13f);
    private readonly Material<GridFloorShader> _floorMaterial = Material.From(new GridFloorShader());
    private readonly Sphere _leader = new(Vector3.Zero, Vector3.Zero, LeaderRadius);
    private readonly Material<OrbShader> _leaderMaterial = Material.From(new OrbShader
    {
        Color = new ColorF(1f, 0.78f, 0.35f), Metallic = 0.85f, Glow = 0.08f,
    });
    private readonly Sphere[] _team = new Sphere[TeamSize];
    private readonly Material<OrbShader>[] _teamMaterials = new Material<OrbShader>[TeamSize];
    private readonly Vector3[] _teamScatter = new Vector3[TeamSize];

    // ---- Свет ----
    private readonly Light _spot = Light.Spot(Vector3.Zero, new Vector3(0, -1, 0), 0.42f, 0f);
    private readonly Light[] _soft = new Light[3];
    private readonly Light _side = new(Vector3.Zero, 0f);
    private readonly Light _fill = Light.Directional(new Vector3(0.6f, -1f, 0.3f), 0.22f);

    // ---- Анимируемое состояние (плавно тянется к параметрам целевого стиля) ----
    private Vector3 _focus;
    private Vector3 _leaderOffset;
    private float _spotLevel, _softLevel, _sideLevel, _teamRadius, _climate, _disorder;
    private ColorF _softColor = ColorF.White;

    // ---- Камера ----
    private readonly Camera _camera = new(Vector3.Zero, Vector3.Zero);
    private float _orbitYaw = 0.35f;
    private float _distance = 8f;          // у выбранной позиции
    private float _overviewDistance = 15f; // общий вид
    private bool _cameraOverview;
    private Vector3 _pivot = GridCenter;   // сглаженные точка взгляда и расстояние
    private float _cameraDistance = 8f;
    private const float Elevation = 0.72f;
    private Matrix3 _cameraBasis = Matrix3.Identity;

    // ---- Ввод ----
    private bool _showPanel = true;
    private bool _tour;
    private float _tourTimer;
    private readonly HashSet<ConsoleKey> _keysDown = [];

    public override void Start()
    {
        Lighting = LightingModel.From(new StageLighting());
        Background = BackgroundModel.From(new SolidBackground(ColorF.Black));
        MaxBounces = 2;

        _floor.Position = GridCenter;
        _floor.Material = _floorMaterial;
        AddDisplaysObject(_floor);

        _leader.Material = _leaderMaterial;
        AddDisplaysObject(_leader);

        var random = new Random(7);
        for (int i = 0; i < TeamSize; i++)
        {
            _teamMaterials[i] = Material.From(new OrbShader { Color = new ColorF(1f, 0.42f, 0.72f), Phase = i * 1.3f });
            _team[i] = new Sphere(Vector3.Zero, Vector3.Zero, EmployeeRadius) { Material = _teamMaterials[i] };
            _teamScatter[i] = new Vector3(random.NextSingle() * 2f - 1f, 0f, random.NextSingle() * 2f - 1f);
            AddDisplaysObject(_team[i]);
        }

        _spot.Color = new ColorF(0.85f, 0.92f, 1f);
        _spot.SpotSoftness = 0.15f;
        AddLight(_spot);
        for (int i = 0; i < _soft.Length; i++)
        {
            _soft[i] = new Light(Vector3.Zero, 0f) { Radius = 0.3f };
            AddLight(_soft[i]);
        }
        _side.Color = new ColorF(0.55f, 0.6f, 0.8f);
        AddLight(_side);
        _fill.Color = new ColorF(0.7f, 0.75f, 0.9f);
        _fill.CastShadows = false;
        AddLight(_fill);

        SetPage(startPage);
        SnapToTarget();
        SetMainCamera(_camera);
    }

    public override void Update()
    {
        float dt = GameTime.GetDeltaTime();
        HandleKeys(dt);
        Animate(dt);
        UpdateCamera(dt);
        DrawUi();
    }

    private ManagementStyle Current => _styles[_styleIndex];

    private static Vector3 CellCenter(ManagementStyle style) => new(style.People - 0.5f, 0f, style.Production - 0.5f);

    /// <summary>Куда идёт команда и чьи параметры света берутся на текущей странице.</summary>
    private (ManagementStyle Style, Vector3 Focus) Target()
    {
        switch (_page)
        {
            case ScenePage.Lewin:
                var lewinStyle = _styles[_lewin[_lewinIndex].GridStyleIndex];
                return (lewinStyle, CellCenter(lewinStyle));
            case ScenePage.Simulator:
                var (production, people) = _simulator.Point;
                return (NearestStyle(production, people), new Vector3(people - 0.5f, 0f, production - 0.5f));
            default:
                return (Current, CellCenter(Current));
        }
    }

    private ManagementStyle NearestStyle(float production, float people)
        => _styles.MinBy(s => (s.Production - production) * (s.Production - production) + (s.People - people) * (s.People - people))!;

    // ================= Ввод =================

    private void SetPage(ScenePage page)
    {
        _page = page;
        _cameraOverview = page != ScenePage.Style;
        if (page != ScenePage.Style) _tour = false;
    }

    private void HandleKeys(float dt)
    {
        for (int i = 0; i < _styles.Length; i++)
        {
            if (Pressed(ConsoleKey.D1 + i) | Pressed(ConsoleKey.NumPad1 + i))
            {
                _styleIndex = i;
                _tour = false;
                SetPage(ScenePage.Style);
            }
        }

        if (Pressed(ConsoleKey.D0) | Pressed(ConsoleKey.NumPad0))
            SetPage(_page == ScenePage.Overview ? ScenePage.Style : ScenePage.Overview);
        if (Pressed(ConsoleKey.M))
        {
            if (_page == ScenePage.Methods) _methodIndex = (_methodIndex + 1) % _methods.Length;
            else SetPage(ScenePage.Methods);
        }
        if (Pressed(ConsoleKey.L))
        {
            if (_page == ScenePage.Lewin) _lewinIndex = (_lewinIndex + 1) % _lewin.Length;
            else SetPage(ScenePage.Lewin);
        }
        if (Pressed(ConsoleKey.S)) SetPage(ScenePage.Simulator);
        if (_page == ScenePage.Simulator)
        {
            if (Pressed(ConsoleKey.A)) _simulator.Choose(0);
            if (Pressed(ConsoleKey.B)) _simulator.Choose(1);
            if (Pressed(ConsoleKey.C)) _simulator.Choose(2);
            if (Pressed(ConsoleKey.Enter)) _simulator.Next();
            if (Pressed(ConsoleKey.R)) _simulator.Restart();
        }

        if (Pressed(ConsoleKey.Tab))
        {
            _tour = !_tour;
            _tourTimer = 0f;
            if (_tour) SetPage(ScenePage.Style);
        }
        if (Pressed(ConsoleKey.H)) _showPanel = !_showPanel;
        if (Pressed(ConsoleKey.V)) _cameraOverview = !_cameraOverview;

        if (Input.IsGetKey(ConsoleKey.LeftArrow)) _orbitYaw += 1.2f * dt;
        if (Input.IsGetKey(ConsoleKey.RightArrow)) _orbitYaw -= 1.2f * dt;
        float zoom = (Input.IsGetKey(ConsoleKey.DownArrow) ? 6f : 0f) - (Input.IsGetKey(ConsoleKey.UpArrow) ? 6f : 0f);
        if (_cameraOverview) _overviewDistance = Math.Clamp(_overviewDistance + zoom * dt, 6f, 25f);
        else _distance = Math.Clamp(_distance + zoom * dt, 3.5f, 20f);

        if (_tour)
        {
            _tourTimer += dt;
            if (_tourTimer >= TourSeconds)
            {
                _tourTimer = 0f;
                _styleIndex = (_styleIndex + 1) % _styles.Length;
            }
        }
    }

    /// <summary>True один раз на нажатие, а не каждый кадр, пока клавиша зажата.</summary>
    private bool Pressed(ConsoleKey key)
    {
        bool down = Input.IsGetKey(key);
        bool wasDown = _keysDown.Contains(key);
        if (down) _keysDown.Add(key); else _keysDown.Remove(key);
        return down && !wasDown;
    }

    // ================= Анимация =================

    private void SnapToTarget()
    {
        var (s, focus) = Target();
        _focus = focus;
        _leaderOffset = s.LeaderOffset;
        (_spotLevel, _softLevel, _sideLevel) = (s.SpotLight, s.SoftLight, s.SideLight);
        (_teamRadius, _climate, _disorder, _softColor) = (s.TeamRadius, s.Climate, s.Disorder, s.SoftColor);
    }

    private void Animate(float dt)
    {
        var (s, focus) = Target();
        float k = 1f - MathF.Exp(-dt * 2.5f);
        _focus = Lerp(_focus, focus, k);
        _leaderOffset = Lerp(_leaderOffset, s.LeaderOffset, k);
        _spotLevel = Mix(_spotLevel, s.SpotLight, k);
        _softLevel = Mix(_softLevel, s.SoftLight, k);
        _sideLevel = Mix(_sideLevel, s.SideLight, k);
        _teamRadius = Mix(_teamRadius, s.TeamRadius, k);
        _climate = Mix(_climate, s.Climate, k);
        _disorder = Mix(_disorder, s.Disorder, k);
        _softColor = Mix(_softColor, s.SoftColor, k);

        UpdateFloor(s);

        // Команда: строй при порядке, «кто где» при беспорядке; вращение круга — живая работа.
        float t = Time;
        float spin = t * 0.25f * (1f - _disorder * 0.8f) * (1f - _spotLevel);
        for (int i = 0; i < TeamSize; i++)
        {
            float angle = i * MathF.Tau / TeamSize + spin;
            Vector3 ring = new Vector3(Cos(angle), 0f, Sin(angle)) * _teamRadius;
            Vector3 wander = (_teamScatter[i] * 0.55f + new Vector3(Sin(t * 0.4f + i), 0f, Cos(t * 0.33f + i * 2f)) * 0.25f) * _disorder;
            float bob = Sin(t * 2f + i * 1.3f) * 0.05f * (1f - _spotLevel);
            _team[i].Position = _focus + ring + wander + new Vector3(0f, EmployeeRadius + bob, 0f);
            _teamMaterials[i].Shader.Glow = _climate;
        }

        Vector3 leaderPos = _focus + _leaderOffset + new Vector3(0f, LeaderRadius + Sin(t * 1.5f) * 0.04f, 0f);
        _leader.Position = leaderPos;

        // Прожектор исходит от руководителя и бьёт в центр группы.
        _spot.Position = leaderPos + new Vector3(0.3f, 4.2f, 0f);
        _spot.Direction = _focus - _spot.Position;
        _spot.Intensity = 42f * _spotLevel;

        for (int i = 0; i < _soft.Length; i++)
        {
            float angle = i * MathF.Tau / _soft.Length + t * 0.3f;
            _soft[i].Position = _focus + new Vector3(Cos(angle) * 1.8f, 1.3f, Sin(angle) * 1.8f);
            _soft[i].Intensity = 2.4f * _softLevel;
            _soft[i].Color = _softColor;
        }

        _side.Position = _focus + new Vector3(-0.3f, 0.9f, 2.9f);
        _side.Intensity = 1.8f * _sideLevel;
    }

    /// <summary>Веса подсветки ключевых клеток для текущей страницы, или null — обычная пульсация активной клетки.</summary>
    private float[]? CellWeights() => _page switch
    {
        ScenePage.Methods => _methods[_methodIndex].Dominance,
        ScenePage.Lewin => _lewin[_lewinIndex].GridWeights,
        _ => null,
    };

    private void UpdateFloor(ManagementStyle active)
    {
        ref var floor = ref _floorMaterial.Shader;
        floor.ActiveProduction = active.Production;
        floor.ActivePeople = active.People;
        float[]? weights = CellWeights();
        floor.UseWeights = weights is null ? 0f : 1f;
        if (weights is null) return;
        (floor.Weight0, floor.Weight1, floor.Weight2, floor.Weight3, floor.Weight4) =
            (weights[0], weights[1], weights[2], weights[3], weights[4]);
    }

    private static Vector3 Lerp(Vector3 a, Vector3 b, float k) => a + (b - a) * k;

    // ================= Камера и проекция =================

    private void UpdateCamera(float dt)
    {
        ReadScreenSize();
        // Общий вид — центр решётки, иначе — выбранная позиция; переход плавный.
        Vector3 targetPivot = _cameraOverview ? GridCenter : _focus + new Vector3(0f, 0.4f, 0f);
        float k = 1f - MathF.Exp(-dt * 3f);
        _pivot = Lerp(_pivot, targetPivot, k);
        _cameraDistance = Mix(_cameraDistance, _cameraOverview ? _overviewDistance : _distance, k);

        Vector3 flatForward = new(Cos(_orbitYaw), 0f, -Sin(_orbitYaw));
        Vector3 position = _pivot - flatForward * (_cameraDistance * Cos(Elevation)) + new Vector3(0f, _cameraDistance * Sin(Elevation), 0f);

        Vector3 dir = (_pivot - position).Norm();
        float pitch = MathF.Asin(dir.Y);
        float yaw = MathF.Atan2(-dir.Z, dir.X);

        // Панель закрывает правую часть экрана: поворачиваем камеру так, чтобы решётка была в центре свободной зоны.
        if (_showPanel && _screenWidth > 0)
        {
            float panelFraction = (float)(_screenWidth - _panelLeft) / _screenWidth;
            float shiftU = panelFraction * Aspect;
            yaw -= MathF.Atan(shiftU / 3f / Cos(pitch));
        }

        _camera.Position = position;
        _camera.LocalRotate = new Vector3(0f, yaw, pitch);
        _cameraBasis = Matrix3.FromEuler(new Vector3(0, yaw, 0)) * Matrix3.FromEuler(new Vector3(0, 0, pitch));
    }

    private float Aspect => _screenHeight > 0 ? (float)_screenWidth / _screenHeight * ConsoleScreen.CharacterAspect : 1f;

    /// <summary>Мировая точка → ячейка консоли (обратное к <see cref="Camera.GetRayForUv"/> + <see cref="RenderView.GetUV"/>).</summary>
    private bool Project(Vector3 world, out int x, out int y)
        => ProjectUnclipped(world, out x, out y) && x >= 0 && x < _screenWidth && y >= 0 && y < _screenHeight;

    /// <summary>Как <see cref="Project"/>, но точка может быть за краем экрана (false — только если она позади камеры).</summary>
    private bool ProjectUnclipped(Vector3 world, out int x, out int y)
    {
        x = y = 0;
        if (_screenWidth < 2 || _screenHeight < 2) return false;
        Vector3 local = _cameraBasis.TransformTransposed(world - _camera.Position);
        if (local.X <= 0.1f) return false;

        float u = local.Z * 3f / local.X;
        float v = local.Y * 3f / local.X;
        x = (int)MathF.Round((u / Aspect + 1f) * 0.5f * (_screenWidth - 1));
        y = (int)MathF.Round((1f - v) * 0.5f * (_screenHeight - 1));
        return true;
    }
}
