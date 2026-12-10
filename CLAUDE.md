# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Project

Neo 3D: a minimalist C# (.NET 10, `net10.0`) 3D engine that raytraces scenes on the CPU and renders them as characters inside the system console. No third-party NuGet packages — everything (vector math, raytracing, input, networking) is built on the standard .NET library. Keep it that way (see `.github/CONTRIBUTING.md`).

## Commands

```bash
dotnet build Neo3dEngine.sln                                   # build all projects
dotnet run --project SampleGame --configuration Release        # run the sample (Release matters: rendering is CPU-bound)
```

The solution should build with 0 warnings (nullable reference types are enabled) — keep it that way. There is no test project and no linter configured. Verification is done by running `SampleGame` in a real terminal (Esc quits). `SampleGame` shows a menu, or takes the scene as an argument: `dotnet run --project SampleGame -c Release -- showcase` (also `preview`, `network`). `ShowcaseScene` exercises every shader kind and lighting mode (keys 1–7 lighting, B sky, P pause, Z/X/C lights) — use it to check rendering changes.

Logging: a normal run writes only warnings/errors/crashes to `SampleGame/bin/<cfg>/net10.0/logs/neo3d_<time>.log` (no file if nothing went wrong). Verbose run: `-- showcase --log` (debug), `--log=trace|info|...`, `--log-dir=path`, or env `NEO3D_LOG=debug`. Read the log after a run to see what happened.

On Linux under Wayland, input uses the kitty keyboard protocol when the terminal supports it (kitty, foot, WezTerm, Ghostty, Alacritty, Rio), else evdev (`/dev/input`, needs the `input` group), else the limited `DotNetInputProvider`. The X11 provider is used only in X11 sessions (or with `WAYLAND_DISPLAY=` in an XWayland terminal such as xterm).

## Solution layout

- `Neo3dEngine/` — engine library. Namespaces: `Neo3dEngine` (public API) and `Neo3dEngine.LowLevel` (platform/pipeline implementations, mostly `internal`).
  - `Core/` — math (`Vector2/3`, `Vector2Int`, `Ray`), `Color`, `ColorF`, interfaces, `Logging/` (`Log`, `LogLevel`), `Textures/` (`Texture2D` + its storage), `Loaders/` (`ObjLoader` with `vt` UVs, `BmpLoader`), plain data types (`RayHit`, `FacingInfo`, `LightData`).
  - `Core/Shaders/` — shader interfaces and bindings (`ISurfaceShader` holds the shader authoring rules, `Material`/`LightingModel`/`BackgroundModel`, `ShaderBinding`); `Data/` (`SurfaceInput`, `SurfaceData`, `LightSample`, `TraceResult`); `Math/` (`ShaderMath`, `ShadingMath`); `BuiltIn/` (default shaders).
  - `Engine/` — game-facing classes: `Frame` (main loop), `Screen`/`ConsoleScreen`/`CPUConsoleScreen`, `IRayTracer`/`RenderView`, `Scene`, scene objects (`Camera`, `Sphere`, `Object3d`, `Light`, `Primitives`), static `Input`, `GameTime`, `UIManager`.
  - `LowLevel/` — input providers (User32 / LibX11 / .NET fallback), terminal true-color enabling and console presenters, `CpuRayTracer`, `Triangle`.
- `Neo3dEngine.Network/` — independent TCP client/server library (no reference to the engine).
- `SampleGame/` — executable demo referencing both libraries; scenes, example shaders (`Shaders/Surface`, `Shaders/Lighting`, `Shaders/Sky`) and example network packets.

File layout rule: one top-level type per file, named after the type. Allowed exceptions: a generic type with its non-generic base of the same name (`Material` + `Material<T>`), and a small enum used only by one type (`LightType` in `Light.cs`, `DebugView` in `DebugLighting.cs`). Namespaces are flat (`Neo3dEngine`, `SampleGame.Shaders`) and do not follow folders.
- `docs/gpu-backend.md` — contract for a future Vulkan `GPURayTracer`/`GPUConsoleScreen`.

## Architecture

**Frame loop** (`Frame.MainLoop`): `scene.Start()` once, then per frame `GameTime.StartFrame` → `Input.Update` → `scene.Time += delta * TimeScale` → `scene.Update()` → scene switch (`SwitchTo`) / `Quit` requests → `screen.RenderFrame(scene)` → `GameTime.EndFrame`. Escape exits the loop; the screen is disposed afterwards (static `Input` disposes itself on process exit).

**Rendering pipeline** (one primary ray per console cell, no rasterization). Stages mirror a Vulkan ray tracing pipeline (raygen / traversal / closest-hit / miss) so a GPU backend can run the same shaders — its contract is in `docs/gpu-backend.md`:
1. `ConsoleScreen(IRayTracer)` builds a `RenderView` (size, cell aspect 11/24, frame index) and calls `tracer.Render(scene, view, ColorF[])`. `CPUConsoleScreen` = `ConsoleScreen` + `CpuRayTracer`. The screen is backend-agnostic; a `GPUConsoleScreen` only swaps the tracer.
2. `LowLevel/Pipeline/CpuRayTracer.Render`: snapshots lights into `LightData[]`, then `Parallel.For` over rows: `RenderView.GetUV` → `Camera.GetRayForUv` → `TraceRadiance`. Anything called from here runs concurrently — keep `Intersect`/`GetSurface` and shaders thread-safe and allocation-free.
3. `TraceRadiance`: `TraceClosest` = scene BVH (TLAS, rebuilt every frame from `IDisplays.Bounds`; objects without finite bounds are tested linearly) → each mesh's own BVH (BLAS, local space, built once); miss → `Scene.Background` (background shader); hit → `GetSurface` → `Material` (surface shader) → `Scene.Lighting`: `Ambient` once + `Direct` per light, summed. Black past `Scene.MaxBounces` (default 4). Before tracing, `Render` calls `Scene.SyncTransforms()` (game thread): objects cache rotation matrices/bounds, so the render threads never read half-updated transforms.
4. `ConsoleScreen.ToConsoleCell`: `(max channel × Exposure)^(1/Gamma)` (Gamma 2.2 by default) picks the glyph in `" .:!/r(l1Z4H9W8$@"` (1.0 = densest), the hue (color / max channel) is the char color. UI text (`scene.UI`) and the FPS overlay (`ShowFps`) are drawn into the buffer, then `TrueColorConsolePresenter` (24-bit ANSI) or `LegacyConsolePresenter` (`ConsoleColor`) writes the frame.

**Renderable objects** implement `IDisplays`: `Material`, `Aabb Bounds` (world box for the scene BVH; default = infinite), `bool Intersect(in Ray, ref RayHit)` (cheap; `hit.Distance` is the current max, update it and return true only for a closer hit) and `SurfaceInput GetSurface(in Ray, in RayHit)` (full attributes, called once for the winner). Only `Object3d` and `Sphere` are planned to have a GPU form.
- `Object3d`: triangle mesh kept in **local space** with its own BVH (`LowLevel/Pipeline/Bvh`, binned SAH); the ray is moved into local space instead of moving vertices. Back faces are culled unless `DoubleSided = true` (needed for glass meshes). `FacingInfo` indices are **1-based** (OBJ convention); normals are per corner (three indices = smooth shading, one or 0 = flat, 0 = computed from the triangle). UV = interpolated per-face UVs (from OBJ `vt`, else barycentric); per-face tangent/bitangent from UVs (for normal maps). `Primitives.Cube`/`Plane` build UV-mapped meshes. Read-only spans (`LocalVertices`, `TriangleIndices`, `FaceNormals`, `CornerNormals`, `FaceUVs`, `FaceTangents`) + `Rotation`/`Position` are for GPU upload (BLAS + instance transform).
- `Sphere`: analytic intersection; rotation turns its spherical UV mapping and tangents only.

**Transforms**: `GameObject.Position`/`LocalRotate`/`GlobalRotate` are plain fields — change them freely in `Update`, no update call. World rotation = `Rotation` matrix = `FromEuler(GlobalRotate) * FromEuler(LocalRotate)` (local first; composed, not added). `Matrix3`/`Aabb` live in `Core/Math`.

**Shaders** (`Core/Shaders`): all appearance and lighting math lives in shaders; the engine only traces rays. Three kinds, each an `unmanaged` struct whose fields are its parameters:
- `ISurfaceShader.Surface(in SurfaceInput, ref SurfaceData)` — material: `Albedo`, `Normal`, `Emission`, `Reflectivity`, `Roughness`, `Transmission`, `Ior`, `Metallic`, `Occlusion`. `SurfaceInput` has the shading `Normal`, `GeometricNormal` (used for ray offsets), `Tangent`/`Bitangent` (+U/+V). Bound with `obj.Material = Material.From(new ChessShader())`; parameters via `material.Shader.<field>`. `StandardShader` (built-in) is the texture-map material: base color, normal (`ShadingMath.UnpackNormal` + `TangentToWorld`), metallic, roughness, occlusion and emission maps; `Texture2D.LoadBmp(path, srgb: true)` for color maps, `srgb: false` for data maps.
- `ILightingShader` — one per scene (`Scene.Lighting = LightingModel.From(...)`, default `LambertLighting`): `Ambient(in SurfaceData)` (also where reflections/refraction go) and `Direct(in SurfaceData, in LightSample)`.
- `IBackgroundShader.Background(direction, time)` — miss shader (`Scene.Background = BackgroundModel.From(...)`, default black; `SolidBackground`, `GradientSky`).
- Intrinsics (GPU equivalents of `traceRayEXT` / `texture`): `SurfaceData.TraceRay`/`Trace` (radiance ray, re-enters the pipeline), `SurfaceData.Occluded` and `LightSample.Visibility()` (any-hit shadow rays), `SurfaceData.Random(i)` (stateless hash RNG from the per-pixel `Seed`), `Texture2D.Sample(uv)` (bilinear, repeat; v = 0 is the bottom row). `SurfaceData.Depth`/`Time` are read-only.
- Lights: `Light` (point by default, `Light.Directional(...)`, `Light.Spot(...)`; `Radius` for soft shadows) is snapshotted into `LightData` per frame; shaders see a `LightSample`. `ShadingMath.Attenuation(in light)` applies falloff and the spot cone.
- `ShaderMath` (GLSL semantics: floor-based `Mod`, `Refract`, `Hash`, `Noise`, `Fbm`, `FloatBits`, …) and `ShadingMath` (`FresnelSchlick`, `BlinnPhong`, `CosineHemisphere`, …) are the only library shaders may use. No allocations, class refs, virtual calls, recursion or writes to fields. `Material<T>`/`LightingModel<T>`/`BackgroundModel<T>` devirtualize the CPU call and expose `ParameterSize`/`WriteParameters` for GPU upload.
- **Struct pitfall**: `new S()` on a struct whose primary constructor has only optional parameters zero-initializes it (the ctor is not called). For shaders with defaults use `struct S() : ...` with field initializers.
- Examples in `SampleGame/Shaders/`: `RaytracedLighting` (Whitted: Fresnel reflections, glass refraction, shadows), `CinematicLighting` (soft shadows, AO, glossy reflections), `ToonLighting`, `FakeLighting` (cheap: reflections sample a fake environment, glass = one straight see-through ray), `DebugLighting`, surface shaders (mirror, glass, marble, bumpy, rainbow, pulse glow), `StarfieldSky`.
- Colors in shaders are `ColorF` (float RGB, componentwise `*`); `Color` (bytes) only at the output.

**Math conventions**: `Vector3 * Vector3` is the **dot product**. Rotations are Euler via `Vector3.Rotate`. Camera/movement basis used in samples: forward = +X, right = +Z, up = +Y.

**Input**: static `Input` picks a provider in its static constructor by OS/session (Windows → `User32InputProvider`; Linux X11 → `LibX11InputProvider`; Linux Wayland, or X11 unavailable → `KittyKeyboardInputProvider` (terminal escape-code protocol, focus-aware) → `EvdevInputProvider` (kernel devices, gated by DECSET 1004 focus reports); all failed → `DotNetInputProvider` with a startup warning). The Linux terminal providers put stdin in raw mode via `UnixRawTerminal`/`LibC` and give it back while `Input.IsPollingEnabled = false` (`SetSuspended`), so `Console.ReadKey` works for text entry. Providers hold unmanaged resources and are disposed on `ProcessExit`/`CancelKeyPress`/`UnhandledException`. Changes here should be considered for both Windows and X11.

**Logging** (`Core/Logging`): static `Log` (`Trace`/`Debug`/`Info`/`Warning`/`Error`/`Fatal`, source = calling file via `[CallerFilePath]`), thread-safe, file only, never the console (it belongs to the renderer). `MinLevel` defaults to `Warning`; `Log.Configure(args)` strips the `--log*` switches and returns the rest. The file opens lazily on the first entry; Warning+ is flushed at once, the rest every second; unhandled exceptions are logged as `Fatal` (`Frame.MainLoop` logs crashes with the scene and frame). In per-pixel/per-frame code guard with `Log.IsEnabled(level)` so disabled logs cost no string formatting. `Neo3dEngine.Network` doesn't reference the engine: it raises `NetworkLog.Message`, which the game forwards to `Log` (see `SampleGame/Program.cs`). Swallowed exceptions should at least be logged, not `catch {}`.

**Networking**: `NetworkManager` (TCP server/client, `SendPacket`, `ProcessEvents` to dispatch on the game thread) + static `PacketManager`. Packets implement `INetworkPacket` (manual `BinaryWriter`/`BinaryReader` serialization, need a parameterless ctor) and must be registered with `PacketManager.RegisterPacket<T>()`; IDs are a stable hash of the **type name**, so renaming a packet class changes its wire ID. Handlers subscribe via `PacketManager.Subscribe<T>`.

## Repo notes

- PRs target the `development` branch; `main` is stable releases only. Feature branches are short-lived (e.g. `feat/...`).
- The C# example in `readme.md` is outdated (old `_3dEngine` namespaces, `ConsoleColor`-based `Sphere.Color`, `ConsoleScreenAsync`); trust the code and `SampleGame` instead.
- Hot paths (per-pixel code, vector math, buffers) must not regress performance.
