# GPU backend contract (GPURayTracer / GPUConsoleScreen)

This document is the checklist for adding a Vulkan ray tracing backend next to `CpuRayTracer`.
The goal: **the same C# shader structs render on both backends**, and scenes/screens do not care which one runs.

## 0. Implementation status

Branch `feat/VulcanIntegration`. Code lives in `Neo3dEngine/LowLevel/Vulkan/` (no NuGet: raw `delegate* unmanaged`
pointers resolved via `vkGetInstanceProcAddr`/`vkGetDeviceProcAddr`, structs mirrored by hand in `Vk.Structs.cs`).

- [x] Loader (`vulkan-1.dll` / `libvulkan.so.1` / `libvulkan.1.dylib`), instance (Vulkan 1.2), debug messenger → `Log`
- [x] Adapter selection: requires `VK_KHR_acceleration_structure`, `VK_KHR_ray_tracing_pipeline`,
      `VK_KHR_deferred_host_operations`, a compute queue and the 1.2 features `bufferDeviceAddress`, descriptor indexing
      (bindless textures) and `scalarBlockLayout` (shader parameter structs keep the C# layout, see §4); discrete GPU preferred
- [x] Logical device + queue (`VulkanContext`), `VulkanProbe` / `SampleGame -- gpu-info`
- [x] Device entry points table (`VkDeviceApi`), memory type selection, `VulkanBuffer` (dedicated allocation,
      persistently mapped when host-visible), `VulkanCommands` (one command buffer + fence, submit-and-wait per frame),
      `VulkanComputePipeline` (storage buffers + push constants)
- [x] Readback: the shader writes a host-visible (cached, coherent) buffer in `ColorF` layout (scalar, 12 B/pixel),
      copied straight into the `ColorF[]` target. `GpuRayTracer : IRayTracer` + public `GPUConsoleScreen`
      (`SampleGame -- showcase --gpu`, falls back to CPU). `test_pattern.comp` stays as the readback smoke test;
      `gpu-info` checks it against the same math in C# (max error ~1e-7, ~0.3 ms/frame at 97×31 on an RTX 3050 Ti)
- [ ] Sub-allocator for many mesh buffers (one `vkAllocateMemory` per buffer is fine only for a few)
- [x] SPIR-V toolchain (`Neo3dEngine/VulkanShaders.targets`): GLSL in `Neo3dEngine/Shaders/Vulkan`, SPIR-V committed in
      `Shaders/Vulkan/Compiled` and embedded into the dll (`VulkanShaderLibrary`). With `glslc` (Vulkan SDK, `GLSLC` env,
      `-p:Glslc=`) build recompiles changed shaders and publish recompiles all; without it the committed `.spv` are used,
      so no machine needs the SDK to build, publish or run. Commit the `.spv` together with the GLSL change.
      `neo_common.glsl` mirrors `ShaderMath.Hash`/`Random01`, `RenderView.GetUV` and the per-pixel seed;
      `test_pattern.comp` writes a `ColorF[]`-layout buffer (smoke test for dispatch + readback)
- [x] Acceleration structures (`GpuSceneGeometry`, `VulkanAccelerationStructure`): one BLAS per `Object3d` (local-space
      triangles, built when first seen, freed when the mesh leaves the scene), one shared unit-sphere AABB BLAS for every
      `Sphere` (instance transform = scale `R` + position), TLAS rebuilt every frame (instance custom index = display
      index, SBT offset 0 = mesh, 1 = sphere, `DoubleSided` → triangle cull disable). Ray flags cull back faces like the
      CPU; Vulkan's default facing already matches the CPU's counter-clockwise front, so no flip flag is set
- [x] RT pipeline + SBT (`VulkanRayTracingPipeline`): `visibility.rgen` (same camera math as `Camera.GetRayForUv`),
      `visibility.rmiss`, `mesh.rchit`, `sphere.rint` + `sphere.rchit`; they write one `HitRecord` per pixel
      (t, display index, triangle, barycentrics; `neo_visibility.glsl`)
- [x] **Hybrid stage**: `GpuRayTracer` traces the camera rays on the GPU and the CPU shades those hits with the C#
      shaders (`CpuRayTracer.BeginFrame` / `ShadePrimary` / `Miss`); secondary rays (reflections, shadows) still use the
      CPU BVH. Scenes with custom `IDisplays` fall back to the CPU tracer. `gpu-info` traces a test scene both ways:
      0 object/triangle mismatches, distance error ~1e-5, identical colors (GPU pass ~0.6 ms/frame at 160×48)
- [x] **Shaders on the GPU** (default path): `LowLevel/ShaderCompiler` translates the C# shaders' IL straight to
      SPIR-V at run time (no glslc, no NuGet): `IlShaderTranslator` inlines every call into one CFG (structs → SPIR-V
      structs, `ref`/`in`/`this` → pointers, `MathF`/`Math`/`BitConverter` → GLSL.std.450, constrained interface calls
      resolved, `static readonly` → constants), `CfgStructurizer` makes it structured (loop headers/continue/merge,
      selection merges), `SpirvBuilder` writes the module. Entry points are C#: `GpuShadingProgram`
      (`MeshClosestHit`/`SphereClosestHit<TSurface, TLighting>` mirror `GetSurface` + `CpuRayTracer.Shade`;
      `BackgroundMiss<TBackground>`), engine intrinsics are swapped for `GpuShaderRuntime` (TraceRay/Occluded/
      Visibility/Texture2D.Sample on `GpuIntrinsics`). Pipeline per shader combination: `shade.rgen`, hit groups
      (mesh, sphere) per surface shader type (instance SBT offset = 2 × slot + kind), misses = background + `shadow.rmiss`,
      recursion MaxBounces + 2. Data: `GpuSceneData` writes the scene word buffer (time, display records, shader
      parameters in `GpuStructLayout` form, lights) every frame and the geometry buffer (face attributes, textures)
      when meshes/textures change; layout in `GpuSceneLayout`. A new combination is built on a worker thread (hybrid
      frames meanwhile); a shader that cannot be translated logs one warning and that combination stays hybrid.
      `NEO3D_GPU_SHADING=0` forces the hybrid path. `gpu-info [WxH]` compares GPU vs CPU colors for the test scene
      and every showcase lighting mode/background: all match except ≤ 0.1 % edge pixels; 640×192: GPU 3–20 ms,
      CPU 22–105 ms per frame. Not supported in shaders: arrays, strings, boxing, double/long math, class fields read,
      `ref` ternaries, try/catch (the translator throws `NotSupportedException` naming the method).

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

## 5. C# → GPU translation of shaders

Done at run time from IL (see §0, "Shaders on the GPU"). The original plan, kept for the mapping it describes:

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
