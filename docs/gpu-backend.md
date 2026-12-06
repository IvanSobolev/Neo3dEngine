# GPU backend contract (GPURayTracer / GPUConsoleScreen)

This document is the checklist for adding a Vulkan ray tracing backend next to `CpuRayTracer`.
The goal: **the same C# shader structs render on both backends**, and scenes/screens do not care which one runs.

## 1. Where the backend plugs in

```
Frame.MainLoop ─► Screen.RenderFrame(scene)
                   └─ ConsoleScreen(IRayTracer)            // tone mapping + console output, backend-agnostic
                        ├─ tracer.Render(scene, view, ColorF[] target)
                        └─ ToConsoleCell → IConsolePresenter
```

- `IRayTracer` (`Engine/Rendering/IRayTracer.cs`): `Name`, `Render(Scene, in RenderView, ColorF[] target)`, `IDisposable`.
  `target` is row-major `Width × Height`, first row = top, linear HDR `ColorF` (no clamping, the screen does exposure).
- `RenderView`: `Width`, `Height`, `PixelAspect` (console cell ≈ 11/24), `FrameIndex`, and `GetUV(x, y)` — the
  raygen mapping. A GPU raygen shader must reproduce `GetUV` exactly so both backends frame the scene identically.
- `GPUConsoleScreen` should just be `new ConsoleScreen(new GpuRayTracer(...))` (see `CPUConsoleScreen`).
  Readback of a `Width × Height` RGBA32F image per frame is tiny for console resolutions.

## 2. Pipeline stages (CPU → Vulkan RT)

| Stage | CPU (`CpuRayTracer`) | Vulkan |
|---|---|---|
| raygen | `Render`: `RenderView.GetUV` → `Camera.GetRayForUv`, seed = `Hash(index ^ Hash(FrameIndex * 0x9E3779B9 + 1))` | raygen shader, same math |
| traversal | `Scene.SyncTransforms()`, then `TraceClosest`: scene BVH over `IDisplays.Bounds` (rebuilt per frame) → per-mesh BVH in local space (`Object3d`, built once) | TLAS (instances: `Rotation`/`Position`) / BLAS per mesh (`traceRayEXT`) |
| closest-hit | `Shade`: `GetSurface` → `Material.Evaluate` (surface shader) → `Lighting.Ambient` + Σ `Lighting.Direct` | closest-hit shader; one per material type (SBT hit groups) or an uber-shader `switch` on material id |
| miss | `Scene.Background.Evaluate(direction, time)` | miss shader 0 (radiance) |
| shadow / any-hit | `Occluded` (first hit closer than max distance) | miss shader 1 + `gl_RayFlagsTerminateOnFirstHitEXT \| SkipClosestHitShader` |

Recursion: `TraceRadiance` returns black when `depth > Scene.MaxBounces`. On the GPU set
`maxPipelineRayRecursionDepth` ≥ `MaxBounces + 2` (radiance + shadow ray at the deepest level), or iterate.

## 3. Shader intrinsics → GLSL

| C# (shader side) | Meaning | GLSL |
|---|---|---|
| `SurfaceData.TraceRay(dir, maxDist)` / `Trace(dir)` | radiance ray from `OffsetRay(dir)`, depth+1, child seed | `traceRayEXT(tlas, flags, 0xFF, 0, 0, 0, origin, 0, dir, maxDist, 0)`, payload `{color, hit, distance, depth, seed}` |
| `SurfaceData.Occluded(dir, maxDist)` | any-hit query | shadow `traceRayEXT` with terminate-on-first-hit, payload `bool` |
| `LightSample.Visibility()` | shadow ray to the light (1 or 0), respects `CastShadows` | same as `Occluded` toward light |
| `SurfaceData.Random(i)` / `ShaderMath.Random01(seed, i)` | stateless hash RNG | `lowbias32` hash on `uint`, identical constants |
| `ShaderMath.FloatBits(x)` | float → bits | `floatBitsToUint(x)` |
| `Texture2D.Sample(uv)` | bilinear, repeat, v = 0 is bottom row | `texture(sampler2D[nonuniformEXT(id)], uv)` with `REPEAT`/`LINEAR`; upload rows bottom-first or flip v |
| `ShaderMath.Mod` | floor-based | `mod()` (already floor-based) |
| `SurfaceData.Depth`, `Time`, `Seed` | read-only frame/ray info | payload / push constants |

The C# offsets (`CpuRayTracer.SurfaceBias = 0.01`, along the **geometric** normal, on the side the ray leaves through) must be identical on the GPU, or self-intersection/acne will differ.

## 4. Data to upload each frame

| Data | Source | Notes |
|---|---|---|
| Camera | `Scene.MainCamera` (position, rotation) + `RenderView` | push constants |
| Lights | `LightData` (built in `CpuRayTracer.SnapshotLights`) | SSBO array; `Direction` is already normalized, spot cosines precomputed |
| Meshes | `Object3d.LocalVertices`, `TriangleIndices` (0-based, 3 per tri), `FaceNormals` (geometric, per face), `CornerNormals` (3 per face), `FaceUVs` (3 per face), `FaceTangents`/`FaceBitangents` (per face), all local space; `DoubleSided` | BLAS per mesh, built once (geometry is immutable); instance transform from `Rotation` (3×3) + `Position` every frame; `DoubleSided` → `VK_GEOMETRY_INSTANCE_TRIANGLE_FACING_CULL_DISABLE_BIT_KHR` |
| Spheres | `Sphere.Position`, `Sphere.R` | procedural AABB geometry + intersection shader (same analytic test, same spherical UV) |
| Shader parameters | `ShaderBinding.ShaderType`, `ParameterSize`, `WriteParameters(Span<byte>)` for every `Material`, `Scene.Lighting`, `Scene.Background` | raw struct bytes; one SSBO slot per material, index in the instance custom index |
| Textures | `Texture2D.Id`, `Width`, `Height`, `GetPixels()` (RGB float) | bindless `sampler2D[]` indexed by `Id`; upload once (storage is append-only) |
| Frame | `Scene.Time`, `Scene.MaxBounces`, `RenderView.FrameIndex` | push constants |

**Layout warning:** `WriteParameters` copies the C# struct as laid out by .NET (sequential, natural alignment).
GLSL std430 aligns `vec3` to 16 bytes, `Vector3`/`ColorF` are 12 bytes in C#. The generator must either emit
GLSL structs with explicit `float` members (`float tintR, tintG, tintB` / `layout(offset=…)`) matching the C# layout,
or repack. `bool` is 1 byte in C#, 4 in GLSL — same issue. Enums are `int`.

## 5. C# → GLSL translation of shaders

Shader structs are written so a source generator (Roslyn, NuGet dependency allowed for the generator only) can translate
them mechanically:

- struct fields → uniform/SSBO block members; `readonly` methods → GLSL functions taking the params block;
- `in`/`ref` parameters → `in`/`inout`;
- `ShaderMath` / `ShadingMath` → a hand-written `neo_math.glsl` with the same names (these two files are the only
  "standard library" a shader may use);
- static helper methods on shader structs (`RaytracedLighting.DirectTerm`, `RainbowShader.Hue`) → free functions;
- `Material<T>` per T → one closest-hit shader (or one `case` in an uber-shader);
- `ILightingShader` → called inside every closest-hit shader as `ambient(surface) + Σ direct(surface, light_i)`.

Forbidden in shaders (already enforced by convention, see the rules at the top of `Core/Shaders/ISurfaceShader.cs`): allocations, class references,
virtual/interface calls, recursion, writes to fields, LINQ, exceptions, `Math`/`MathF` directly (use `ShaderMath`).

## 6. Known limitations to resolve or document for the GPU backend

- Custom `IDisplays` implementations (anything other than `Object3d` and `Sphere`) have no GPU form; the backend
  should reject them or fall back to the CPU tracer.
- Meshes cull back faces unless `Object3d.DoubleSided` (glass meshes need it). Mirror this per instance on the GPU.
  On the GPU, use `gl_RayFlagsCullBackFacingTrianglesEXT` only for radiance rays of opaque materials to keep parity.
- Shadow rays treat transparent objects as opaque (glass casts a full shadow) on both backends.
- No temporal accumulation: stochastic shaders (`CinematicLighting`) are noisy frame-to-frame. Accumulation, if
  added, belongs in the screen/backend, not in shaders.
- `Scene.Lighting` is global: all materials use the same lighting shader.

## 7. Verification

Render the same scene with both backends at the same `RenderView` and compare the `ColorF[]` buffers
(mean absolute error per channel; deterministic shaders should match to ~1e-3, stochastic ones only on average).
`SampleGame` → `ShowcaseScene` exercises every shader kind: textures, procedural noise, glass, mirrors,
emission, time animation, three light types and all lighting modes.
