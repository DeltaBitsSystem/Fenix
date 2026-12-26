# Foundation v2: Fenix as the base for FootballEngine

> Historical: the pass, target and binding types named here were replaced by the frame graph. Current guide: [docs/frames.md](../frames.md).

Fenix stays genre-agnostic. FootballEngine consumes it as a submodule today and as packages later.
No compatibility shims: every duplicated or misdesigned API is replaced.

## 1. `Fenix.Gpu`: one API, compute included

One namespace, `Fenix.Gpu`. The `Fenix.Gpu.Toolkit` namespace and its duplicate types are deleted.

| File | Contents |
|---|---|
| `Native.fs` | internal interop helpers |
| `GpuTypes.fs` | `GpuError` + `GpuException`, `Gpu.attempt`, `SurfaceSource`, capabilities, `TextureSpec`, `SamplerSpec`, `TextureRegion` |
| `GpuResources.fs` | tracked `IDisposable` handles: `GpuBuffer`, `GpuTexture`, `GpuSampler`, `GpuShader`, `GpuBindGroupLayout`, `GpuPipelineLayout`, `GpuBindGroup`, `GpuRenderPipeline`, `GpuComputePipeline`, `GpuOwner` |
| `Gpu.fs` | `GpuSurface`, `GpuDevice` (the only factory), `GpuFrame`, `SceneFrame`, `ISceneRenderer` |
| `GpuBindings.fs` | `BindGroupLayouts` and `BindGroups` entry builders over the wrapped types |
| `GpuPipelines.fs` | `RenderPipelineSpec`, `ComputePipelineSpec`, vertex layouts, blend/depth presets, `PipelineCache` |
| `GpuCommands.fs` | `GpuEncoder`, `RenderPass`, `ComputePass`, attachments, copies |
| `GpuCompute.fs` | `StorageBuffer<'T>` with bounds-checked writes and synchronous readback |
| `RenderTargets.fs` | `TargetSpec` + `RenderTargets` (MSAA color, resolve, depth) |

Decisions:
- `GpuDevice` is the context. `GpuContext` (a borrowing wrapper) disappears; format is an explicit argument.
- Creation throws `GpuException of GpuError`. `Gpu.attempt` turns any creation block into `Result<_, GpuError>`.
  A null WebGPU handle is a failure, not control flow, so one model serves both styles without duplicate APIs.
- Buffers are byte-sized `GpuBuffer` with bounds-checked span writes. `StorageBuffer<'T>` is the typed compute view.
- `Silk.NET.WebGPU` flows transitively from `Fenix.Gpu`; no consumer declares it. Pipelines, bind groups, passes and
  readback are covered by Fenix types, so consumers only open Silk for its enums.

## 2. `Fenix.Render` / `Fenix.Render.WebGPU`

- FreeType error 33 (`FT_Err_Invalid_Library_Handle`): `FontManager` passed the address of an unpinned instance field
  to `FT_Init_FreeType`. A compacting GC on another thread during the call moved the object, FreeType wrote the handle
  into stale memory and `library` stayed 0. The handle is now created through a stack local and stored immutably;
  fontconfig init is serialized. A test runs many managers in parallel under forced compacting GCs.
- `ICanvas.DrawText` origin is the left end of the baseline, everywhere. `CanvasText.drawTopLeft` converts a top-left
  origin with `MeasureText`. Tests pin the contract on `RecordingCanvas` and on the GPU renderer.
- `PathStrokeOptions.DashPattern: float32[] option` (+ `DashOffset`) is tessellated in `PathTessellator`, so the GPU
  renderer gets dashes through its existing cache; `RecordingCanvas` records the options.
- `OffscreenCanvasRenderer(gpu)` renders many 2D jobs on one shared `GpuDevice`, to pixels or to a `GpuTexture`.
  `CanvasCapture` is built on it.

## 3. `Fenix.Engine.Render.WebGPU`: composable 3D blocks

- `FramePlan`: generic, validated pass order (read-before-write, duplicate writer).
- `ReversedDepth` + `SceneTargets`: HDR `Rgba16Float` MSAA + `Depth32Float` reversed-Z.
- `DirectionalShadowPass`: shadow map with an optional static cache copied before dynamic casters.
- `HdrOutputPass`: bloom chain + tonemapping + color grading (`HdrOutputSettings`), WGSL embedded.
- `SkinnedMesh`: CPU skeleton/palette in `Fenix.Engine.Core` (zero-alloc), GPU palette buffer + WGSL in the renderer.
- `WebGpuSceneRenderer` is rebuilt on these blocks; `Sample.Scene3D` is its test bench.

## 4. Engine.Core hygiene, cleanup, packaging

- `Rng` returns struct tuples (no allocation; `weightedPick` keeps `float[]`, which FootballEngine passes); `FixedStepClock.Advance` returns a step count instead of taking a
  closure; `SpatialGrid2D` queries into spans; `RingBuffer` bounds checks; `Simd` kernels stop mutating inputs.
- Allocation tests with `GC.GetAllocatedBytesForCurrentThread`.
- `games/FootballManager`, `Fenix.Engine.Football` and `Sample.Football` leave the repository.
- `--warnon:1182` on `Fenix.Core`, `Fenix.Gpu`, `Fenix.Render`, `Fenix.Render.WebGPU` and both engine libraries; every listed package packs in Release without warnings.

## FootballEngine migration

`FootballEngine.Match3D` drops its copies of `DirectionalShadowPass`, `HdrOutputPass`, `ReversedDepth`, `FramePlan`
and the Toolkit pipeline builder, and uses the Fenix blocks. `PitchControlPass` moves to `ComputePipeline` +
`StorageBuffer<'T>`. Exact breaking changes: `docs/migration/foundation-v2.md`.
