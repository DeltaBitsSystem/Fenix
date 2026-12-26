# Migrating FootballEngine to Fenix foundation v2

> Historical: the pass, target and binding types named here were replaced by the frame graph. Current guide: [docs/frames.md](../frames.md).

No compatibility layer exists: every item below is a compile error until fixed. Plan: `docs/plans/foundation-v2.md`.

## Packages and references

- Consumers reference `Fenix.Gpu` (or anything above it) only. `Silk.NET.WebGPU` flows transitively; delete any direct
  `Silk.*` `PackageReference`. `open Silk.NET.WebGPU` is still needed for enums (`TextureFormat`, `BufferUsage`, ...).
- New packable libraries: `Fenix.Engine.Core`, `Fenix.Engine.Render.WebGPU`.
- `games/FootballManager`, `Fenix.Engine.Football` and `Sample.Football` are gone from Fenix.

## Fenix.Gpu

| Before | After |
|---|---|
| `namespace Fenix.Gpu.Toolkit` (`GpuContext`, `GpuBuffer<'T>`, `GpuPointer`, `ShaderModules`, `RenderPipelines`, `RenderPipelineCache`, `ShaderLibrary`) | `namespace Fenix.Gpu` only. `GpuDevice` is the context; resources are `GpuBuffer`, `GpuTexture`, `GpuSampler`, `GpuShader`, `GpuBindGroupLayout`, `GpuPipelineLayout`, `GpuBindGroup`, `GpuRenderPipeline`, `GpuComputePipeline` |
| `context.Api`, `context.Device`, `gpu.DeviceHandle` | `gpu.Api`, `gpu.Handle` (`nativeptr<Device>`), `gpu.Queue` |
| `GpuPointer.isMissing` / `Result<_, GpuError>` returns | creation throws `GpuException of GpuError`; wrap a block in `Gpu.attempt (fun () -> ...)` for a `Result` |
| `ShaderModules.compile` | `gpu.CreateShader(label, wgsl)` |
| `GpuBuffer<'T>.Create` / `gpu.WriteBuffer` | `gpu.CreateBuffer(label, usage, bytes)`, `gpu.CreateBufferWithData(label, usage, span)`, `buffer.Write(span, offsetBytes)` (bounds-checked) |
| `GpuTexture.Create`, `GpuTexture.UploadLevel`, `gpu.WriteTexture` | `gpu.CreateTexture(TextureSpec.create label w h format usage \|> TextureSpec.withMips n)`, `texture.Write(TextureRegion.rect x y w h, bytesPerRow, data)`, `texture.WriteMip(level, data)` |
| `GpuSampler.Create` | `gpu.CreateSampler(label, SamplerSpec.linear / comparison / ...)` |
| `BindGroupLayouts.create` / `pipelineLayout` | `gpu.CreateBindGroupLayout(label, entries)`, `gpu.CreatePipelineLayout(label, layouts)`; entry builders stay in `BindGroupLayouts.*` (`uniform`, `storage`, `texture`, `textureArray`, `depthTexture`, `sampler`, `comparisonSampler`) |
| `BindGroups.create` + `BindGroups.view` | `gpu.CreateBindGroup(label, layout, [| BindGroups.buffer ...; BindGroups.texture b tex; BindGroups.sampler b s |])` |
| `RenderPipelines.build`, `CreateRenderPipelineFromDescriptor` | `gpu.CreateRenderPipeline(RenderPipelineSpec ... \|> RenderPipelineSpec.withVertexBuffers ...)`; `RenderPipelineSpec.depthOnly` for shadow casters |
| `RenderPipelineCache` | `PipelineCache<'Key, 'Value>` |
| `BlendMode.*` | `ColorBlend.Replace / Alpha / Premultiplied / Additive / Custom` |
| raw `CommandEncoder` / `api.CommandEncoderBeginRenderPass` | `GpuEncoder.Create gpu`, `encoder.BeginRenderPass(ColorAttachment.clear ..., ValueSome depth)`, `BeginDepthPass`, `BeginComputePass`, `CopyTexture`, `encoder.Submit()` |
| `gpu.ReadTexture(tex, ...)` | `gpu.ReadTexture(texture) : byte[]`, `gpu.ReadBuffer(buffer, offset, span)` |
| compute by hand | `gpu.CreateComputePipeline(ComputePipelineSpec ...)` + `StorageBuffer<'T>.Create(gpu, label, length)` with `Write`, `Binding b`, `ReadBack(span)` |
| `SceneFrame.Context`, `SceneFrame.Encoder: nativeptr<CommandEncoder>` | `SceneFrame.Device: GpuDevice`, `SceneFrame.Encoder: GpuEncoder` |
| `RenderTargets` hand-made | `TargetSpec` + `RenderTargets` (MSAA color, resolve, depth) |

Resource lifetime: put owned resources in a `GpuOwner` (`owner.Own(x)` returns `x`) and dispose the owner once.

## Fenix.Render / Fenix.Render.WebGPU

- `ICanvas.DrawText` origin is the **left end of the baseline**. Code that passed a top-left origin moves to
  `CanvasText.drawTopLeft canvas text topLeft style` or `CanvasText.drawCentered canvas text rect style`.
  `CanvasText.baselineFromTop` gives the offset.
- `PathStrokeOptions` gains `DashPattern: float32[] option` and `DashOffset: float32`. Record literals must start from
  `{ PathStrokeOptions.Default with ... }`; `PathStrokeOptions.Dashed [| on; off |]` builds a dashed stroke.
- `RecordingCanvas` records `OpPathStroked(path, fill, stroke, options)`; exhaustive matches on its ops need the case.
- `UiRenderer.Finish(encoder: GpuEncoder, targetView)` replaces the raw-encoder overload.
- Batch offscreen rendering: `new OffscreenCanvasRenderer(gpu, format)` with `Render(job)`, `RenderBatch(jobs)`,
  `RenderTo(...)`, `RenderPixels(...)`; `OffscreenJob { Width; Height; Scale; Background; Paint }`.
  `CanvasCapture.renderPixels` is built on it.

## Fenix.Engine.Core

| Before | After |
|---|---|
| `let v, rng' = Rng.uniform lo hi rng` (every draw) | `let struct (v, rng') = Rng.uniform lo hi rng` |
| `clock.Advance(dt, fun step -> ...)` | `let advance = clock.Advance dt` then `for i in 0 .. advance.Steps - 1 do step (advance.FirstStep + int64 i)`; keep `advance.Clock` |
| `grid.QueryRadius(x, y, r, Action<int>(...))`, `QueryRect(..., visitor)` | `let n = grid.QueryRadius(x, y, r, Span results)` / `QueryRect(x0, y0, x1, y1, Span results)`; stops when the span is full |
| `grid.Insert` with an out-of-range id (silently ignored) | throws `ArgumentOutOfRangeException`; size the grid with `Capacity` |
| `RingBuffer.[i]` out of range returned default | throws; use `Count`, `IsFull`, `Newest`, `CopyTo(span)` |
| `PhaseProfiler.End` with an unknown phase | throws |
| `Simd.minDistSq32` overwrote the excluded lane / padding | inputs are read-only; padding beyond `count` is ignored. `markPairMasks32` throws for `count > 64` or unpadded inputs |
| `Frustum` record, `objectBounds` reference tuple | `[<Struct>] Frustum`; `let struct (center, radius) = SceneCulling.objectBounds o`; allocation-free `visibleInto vp objects (Span indices) : int` |

New: `Projection.reversed` / `Camera.ReversedViewProjection`, `FramePlan<'Pass, 'Target>`, `Skeleton`, `BonePose`,
`SkinnedVertex` (56 bytes), `SkinnedMesh`, `Skeleton.computePalette` (allocation-free).

`FootballEngine.Core/Match/Contracts/Rng.fs` only forwards, so the 50 struct-tuple errors in `FootballEngine.Core`
are fixed at the call sites (`let struct (a, r) = ...`). `Rng.weightedPick` still takes `float[]`.

## Fenix.Engine.Render.WebGPU

- `WebGpuSceneRenderer(gpu, sceneAt)` or `(gpu, sceneAt, SceneRendererSettings)`; record into any encoder with
  `renderer.Record(encoder, target, scene)`. SSAO and the old post shader are removed; tone mapping and bloom live in
  `renderer.Output` (`HdrOutputPass`), shadows in `renderer.Shadow`.
- Depth is **reversed-Z** everywhere in the scene: `Depth32float`, clear 0, compare `Greater`/`GreaterEqual`
  (`ReversedDepth.*`), projection from `Projection.reversed`. Shadow maps keep standard depth.
- Building blocks for `FootballEngine.Match3D` (delete its local copies):
  - `SceneTargets.create gpu label w h samples`: HDR `Rgba16float` MSAA + reversed depth.
  - `DirectionalShadowPass(gpu, settings, shader, vertexEntry, vertexBuffers, casterLayouts)`:
    `Begin(encoder, ShadowCasters.Static | Dynamic)`, `ReceiverLayout`/`ReceiverGroup`, `InvalidateStatic()`;
    `DirectionalLight.stableViewProjection` for texel-snapped light matrices.
  - `HdrOutputPass(gpu, outputFormat, HdrOutputSettings)`: `Bind(scene)`, `Encode(encoder, view)`, `Settings` setter
    (`ToneMapping`, `ColorGrade`, `BloomSettings`).
  - `SkinPalette(gpu, label, capacity)` + `SkinShader.declarations group binding` + `SkinnedVertexLayout.buffer`.
  - `PitchControlPass` moves to `ComputePipelineSpec` + `StorageBuffer<'T>`.
