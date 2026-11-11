# P10 — Renderer foundation and durable GUI

> Status: planned. Depends: P1, P2 and the P9 renderer baseline.
> Normative architecture: [architecture.md](../architecture.md).
> This plan proposes ADR-0018 through ADR-0025.
> Run P10 before P3/P4 while the toolkit is the product focus.

## Goal

Turn the WebGPU renderer from a compact vertical slice into a durable rendering
platform, then build a GUI that stays correct on top of it.

The renderer must own explicit device, surface, frame and resource lifetimes;
keep memory bounded; support vector paths, text fallback, images, layers and
effects; report enough diagnostics to verify itself; and fail clearly when the
GPU is unavailable. The GUI must add stable control identity, multiline text and
IME, semantics and accessibility, everyday controls and forms, and visual
verification.

## Why now

- WebGPU is the only renderer. Every GUI feature depends on its correctness,
  performance and lifetime behavior.
- The current renderer covers flat rectangles, text, images, gradients, shadows,
  clips and transforms. It does not cover paths, layers, filters, image decoding,
  atlas eviction, device loss, fallback, statistics or macOS surfaces.
- The current GUI has a process-global control-state problem, no multiline text
  input, no IME preedit, no semantic tree and no visual regression suite.
  Adding more controls before those are fixed compounds the debt.
- The long-term goal is AI-generated apps with verification. Render statistics,
  a semantic tree and golden images are the substrate that makes verification
  observable.

## Current baseline

- `Fenix.Gpu.GpuContext` owns instance, adapter, device, queue and an optional
  window surface. It has resource factories, a validation error callback and
  texture readback. It has no capability report, statistics, device-loss
  recovery, adapter fallback or shared-device API.
- `WebGpuUiRenderer` uses one pipeline, SDF rounded rectangles, a single 2048x2048
  R8 glyph atlas, image textures keyed by `ImageData` reference, scissor clips
  and CPU transforms. It records vertices and batches by scissor and bind group,
  then uploads and draws in `Finish`.
- `WebGpuSdlPresenter` extracts X11, Wayland or Win32 surfaces, configures the
  surface, renders an optional engine scene to an offscreen texture, records the
  UI in the same encoder and presents. Capture writes PPM. Surface
  `Outdated`/`Lost` reconfigures and skips the frame.
- The engine renderer uses the same device and encoder for depth-tested, MSAA
  shaded meshes and a grid.
- `ICanvas` exposes rectangles, rounded rectangles, lines, text, images,
  gradients, shadows, clips and transforms. It has no path, layer, filter or
  image-option API.

## Principles

1. One renderer and one device per application. UI, 2D and 3D share the device,
   the frame encoder and one submission. Do not add a second renderer or a Skia
   fallback.
2. `Fenix.Gpu` is the only native GPU layer. Silk.NET types and WebGPU handles
   never appear above `Fenix.Gpu`.
3. `Fenix.Render` stays backend-neutral. `ICanvas` is the only drawing contract;
   new capabilities are additive and have a headless implementation.
4. Resource ownership is explicit. Every GPU resource has an owner, a disposal
   path and a bounded cache. No cache grows without a byte or entry budget.
5. Capabilities are detected, not assumed. A missing feature produces a clear
   error or a documented degraded path, never a silent corrupt frame.
6. Every feature ships with CPU tests, GPU golden tests when it changes pixels,
   and a statistic that makes its cost observable.
7. Prefer small vertical slices. Each task leaves the repository buildable and
   the gates green.

## Target architecture

### Device, surface and frame

Split the current `GpuContext` into three concepts:

- `GpuDevice`: instance, adapter, device, queue, capabilities, limits, feature
  set, resource factories, statistics and health. One device per application.
- `GpuSurface`: native surface, chosen format, alpha mode, present mode, size,
  scale, configure/acquire/present/reconfigure. One surface per window.
- `GpuFrame`: command encoder, acquired surface texture and view, timestamp and
  surface reference. The presenter owns one frame at a time.

Resources belong to the device. A presenter owns only per-window frame resources
(vertex/instance buffers, uniform buffers, bind groups, scene target). A future
multi-window application can create one device and multiple presenters; the
first implementation may keep one device per presenter while the API shape is
already shared-device-ready.

`IPresenter` remains the presentation contract. Concrete
`WebGpuSdlPresenter` may gain an overload that accepts an existing `GpuDevice`.
Device loss is a device-level health event; the presenter either rebuilds its
resources or fails with an actionable error. Do not pretend recovery works until
the device-lost callback is proven.

### Frame composition

Introduce an internal `FrameComposer` with an ordered, explicit pass plan:

1. Optional scene pass: render the engine scene to `sceneTexture` with depth and
   MSAA as the engine requires.
2. UI pass: render the scene background and the base UI to `uiTexture`.
3. Layer passes: render each layer to a transient texture.
4. Composite pass: composite base UI and layers to the surface with opacity,
   blend mode and filters.
5. Capture pass: copy the final surface or UI target into a readback texture.

The composer owns a transient texture pool keyed by size, format and usage.
Transient textures are returned to the pool at frame end and trimmed when idle.
A display-list replayer supports nested layers without nesting WebGPU render
passes: layer boundaries are recorded, then replayed into their targets in
order.

The extra UI target is deliberate. It enables backdrop blur, correct layer
compositing and deterministic capture. The cost is one fullscreen composite
pass, which is negligible for a UI.

### Display list and batching

Replace the flat vertex stream with a recorded display list:

- A quad primitive is one instance with 16 floats: rect, local coordinates,
  half size, UVs, colors, primitive kind, radius, stroke width and blur.
- The vertex shader emits the six quad corners from `vertex_index`; no per-quad
  vertex expansion happens on the CPU.
- A path primitive is a tessellated triangle mesh with its own pipeline.
- Batches are keyed by pipeline, bind group and scissor. Consecutive compatible
  primitives merge into one draw.
- Instance buffers are persistent and grow geometrically. Do not allocate a new
  GPU buffer per frame.
- Pipelines are cached by target format, blend mode, sample count and layer
  mode. Bind groups are cached by texture view, sampler, uniform buffer and scene
  view.
- `RenderStats` records instances, draw calls, pipeline switches, bind-group
  switches, upload bytes and batch count.

### WebGPU features used and deferred

Use now: one device and queue, render pipelines, instanced quads, offscreen
render targets, depth and MSAA for the engine scene, texture sampling, readback,
validation callbacks and timestamp queries when the adapter exposes them.

Defer until a measured need exists: compute shaders for UI geometry (layout and
tessellation stay on the CPU), storage-buffer batching, render bundles, indirect
draws and bindless-style texture arrays. WebGPU does not expose geometry or
tessellation shaders, and ray tracing is out of scope; do not design around
features the API does not have.

The UI is CPU-bound in practice: layout, text measurement, tessellation, upload
and allocation dominate, while the GPU is mostly idle. Optimize the CPU path and
the number of uploads/draw calls first. Do not chase GPU micro-optimizations
before `RenderStats` proves the GPU is the bottleneck.

### Text

- `FontResolver` resolves a family to an ordered fallback chain. Each rune picks
  the first face that contains a glyph. Missing glyphs follow an explicit policy
  (tofu or skip) and increment a statistic.
- `TextShaper` is an abstraction. The first implementation keeps the current
  rune-and-kerning path; complex shaping, bidi and cluster handling come later
  behind the same interface.
- `GlyphAtlas` uses multiple pages, not one fixed 2048 texture. Pages have a
  byte/entry budget and least-recently-used eviction. When all pages are full,
  the renderer evicts or resets and invalidates the text cache.
- `TextRunCache` stores laid-out lines and glyph positions keyed by text, style,
  scale, wrap width and max lines. Paint and measure share it. The cache is
  bounded and invalidated on font, scale or atlas changes.
- IME preedit uses the same text pipeline. `TextInput` and `TextArea` render the
  composition text with an underline and caret instead of waiting for commit.

### Images and assets

- Keep `ImageData` as raw, immutable, tightly packed RGBA8. Document that the
  pixel array must not be mutated after first upload.
- Add an asset module with a PNG decoder first. JPEG decoding is a separate
  pluggable decoder so the core does not take a hard dependency on a large
  native or managed codec.
- `ImageCache` keys decoded images by path and modification time (or content
  hash for in-memory data), has a byte budget, LRU eviction, pin/release per
  frame and statistics.
- Add image draw options: source rectangle, `ImageFit`, corner radius, tint and
  opacity. Keep the existing `DrawImage(handle, destRect)` overload.
- Small icons may use an image atlas later; do not block the first slice on it.

### Paths

- Add an immutable `Path` with `MoveTo`, `LineTo`, `QuadraticTo`, `CubicTo`,
  `ArcTo` and `Close`, plus `FillRule` (`NonZero` or `EvenOdd`).
- Add a CPU tessellator: adaptive curve flattening based on scale and tolerance,
  fill triangulation and stroke expansion with joins and caps. Start with
  non-intersecting fills and round/miter strokes; record holes and complex joins
  as follow-up.
- Cache tessellated meshes by path hash, scale, stroke width and fill rule.
  Bound the cache.
- Add `ICanvas.DrawPath(path, fill, stroke)`. Paths unlock icons, charts,
  designer shapes and custom drawing without a second renderer.
- Test the tessellator without a GPU, then verify the GPU output with golden
  images.

### Layers and effects

- Add `PushLayer(options)` and `PopLayer` to `ICanvas`.
- `LayerOptions` carries opacity, clip, blur radius, backdrop blur and blend
  mode (`Normal`, `Additive`, `Multiply`, `Screen` for the first slice).
- Render layers into transient textures and composite them in order. Nested
  layers use a target stack.
- Implement separable Gaussian blur at reduced resolution for performance.
  Backdrop blur samples the UI target, not the surface.
- Add the pipelines and blend states required by each blend mode. Do not use a
  single alpha pipeline for every mode.

### Robustness

- Adapter selection tries high performance, then low power, then a fallback
  adapter when explicitly allowed. `FENIX_GPU_ADAPTER` may select a backend or
  adapter for diagnostics. Log the chosen backend, device name, driver and
  limits at startup.
- `FENIX_GPU_REQUIRED=1` makes renderer tests fail when no adapter is available.
  Without it, tests skip with a clear message.
- Validation errors from the uncaptured-error callback are collected and fail
  the current test/frame instead of being logged and ignored.
- Handle surface `Outdated`, `Lost` and `Timeout`: reconfigure, skip the frame
  and request another frame. Log the transition once.
- Device loss: first spike the wgpu-native device-lost callback through a narrow
  P/Invoke if Silk.NET does not expose it. If recovery is not reliable, fail with
  a clear fatal error and a documented restart path. Do not claim seamless
  recovery without a test.
- Add the macOS CAMetalLayer surface in Presentation. Windows and Wayland remain
  validation targets, not assumptions.

### Diagnostics

Add a renderer-neutral `RenderStats` record in `Fenix.Render`:

- frame number, CPU frame time, GPU time when timestamp queries are supported;
- surface size, scale, format and present mode;
- draw calls, instances, vertices, batches, pipeline and bind-group switches;
- upload bytes and transient texture count;
- glyph atlas pages, glyph entries and cache hits/misses;
- image cache entries, bytes, hits/misses and evictions;
- resource counts and estimated GPU bytes.

Expose stats through the presenter or a diagnostics contract. Use them in the
IDE debug overlay, samples and tests. A feature without a counter is not
observable and therefore not finished.

### Public API

Add to `Fenix.Render`:

- `Path`, `PathCommand`, `FillRule`, `PathBuilder`;
- `LayerOptions`, `BlendMode`;
- `ImageOptions` (source rect, fit, radius, tint, opacity);
- `RenderStats`.

Add to `ICanvas`:

- `DrawPath(path, fill, stroke)`;
- `PushLayer(options)` / `PopLayer()`;
- `DrawImage(handle, destRect, options)` overload.

Keep the existing members. New members need an implementation in the headless
fake, the WebGPU renderer and any future backend. No WebGPU or Silk type may
appear in these signatures.

## Non-goals

- No second renderer, no Skia, no software rasterizer as the primary path.
- No mobile heads in P10.
- No full game engine (ECS, shadows, asset pipeline, editor viewport) in P10;
  P9 continues to own the engine.
- No video or camera capture unless a target application requires it.
- No public custom-shader API in the first slice. Internal effect pipelines are
  enough; expose a stable material API after the layer model is proven.
- No PDF, SVG export or print pipeline.
- No charts library. Paths and layers make charts possible; charts remain an
  ecosystem package.

## Tasks

### P10.1 Renderer foundation

| ID | Task | Deliverable and acceptance | Size | Depends |
|---|---|---|---|---|
| P10.R1 | Capabilities, errors and stats | Add `GpuCapabilities` (backend, device, driver, limits, features, timestamp support, max texture size) and `RenderStats`. Log the chosen adapter. Collect validation errors and fail tests. Add `FENIX_GPU_REQUIRED` and adapter-selection overrides. Acceptance: stats invariants tested; forced no-adapter path fails clearly; no validation errors in the existing GPU suite. | S | — |
| P10.R2 | Device/surface split | Introduce `GpuDevice`, `GpuSurface` and `GpuFrame`; migrate presenter and engine. One device can create two surfaces and render two targets. Resize and surface recreation return resource counts to baseline. Acceptance: existing gates green; two-surface headless test; no leaked textures/buffers across ten resize cycles. | M | R1 |
| P10.R3 | Instanced batch and caches | Record a display list of 16-float quad instances; generate corners in the vertex shader; persist instance buffers; cache pipelines and bind groups. Acceptance: golden scenes pixel-identical to the current renderer; vertex upload bytes reduced at least 5x for a text-heavy scene; draw calls reported; CPU frame not slower. | M | R2 |
| P10.R4 | Glyph atlas pages and text cache | Multiple atlas pages with LRU eviction, missing-glyph policy, bounded text-run cache shared by measure and paint. Acceptance: 20 font sizes and several faces stay within the atlas budget; repeated frames hit the text cache; no unbounded glyph growth. | M | R3 |
| P10.R5 | Image cache, PNG decoder and image options | `ImageCache` with byte budget, LRU, pin/release and stats; F# PNG decoder with fixtures; `DrawImage` options for source rect, fit, radius, tint and opacity. Acceptance: 100 images stay under a 64 MB budget; decode fixtures match expected pixels; mutating uploaded pixels is rejected or documented and tested. | M | R3 |
| P10.R6 | Path API and tessellation | Immutable `Path`, `PathBuilder`, `FillRule`, CPU tessellator, `ICanvas.DrawPath`, bounded mesh cache, GPU path pipeline. Acceptance: CPU tests for lines, curves, arcs, fills and strokes; GPU golden tests; icons or a chart sample render without a second renderer. | L | R3 |
| P10.R7 | Layers, composite and blur | UI offscreen target, layer stack, opacity, clip, blend modes, separable blur and backdrop blur, transient texture pool. Acceptance: golden tests for opacity, clip, blend and blur; no transient texture leaks; frame stats account for each pass. | L | R3 |

### P10.2 GUI durability

| ID | Task | Deliverable and acceptance | Size | Depends |
|---|---|---|---|---|
| P10.G1 | Control state identity | Runtime-scoped control-state store per window/program; explicit key wins, stable tree path is the fallback; cleanup on unmount; migrate `TextInput`, `ScrollContainer`, `ListView`, `DataGrid`, `Splitter` and `OutputPanel`. Acceptance: two windows and two forms with repeated placeholders do not share focus or state; unmount/remount starts clean; no dictionary growth. Done 2026-11-11: `ControlStateStore` per `Render.run`, resolved by `ControlState.resolve` (explicit key, else tree path) with an unmount sweep per tree; the six controls bind through `StateCell`. | M | — (parallel with R1) |
| P10.G2 | TextArea, IME and editing | Multiline `TextArea` on top of `Editing`; composition preedit painting; candidate-window rectangle through `ITextInputService`; undo/redo, caret blink and keyboard shortcuts. Acceptance: IME CJK preedit is visible; candidate rectangle follows the caret; TextArea wraps, selects, undoes and scrolls; screenshots. | L | R4, G1 |
| P10.G3 | Semantics and accessibility | Typed `Semantics` record on `Element` (role, name, description, state, value, disabled, required, invalid), semantic tree builder, keyboard-only audit and contrast pass; AT-SPI spike with an ADR. Acceptance: tree snapshots; every stock control reachable by keyboard; contrast checklist; bridge decision recorded. Done 2026-11-11: `Element.Semantics` plus props (`role`, `accessibleName`, `accessibleDescription`, `accessibleValue`, `required`, `invalid`, `decorative`); stock controls fill role, name, value, range, checked, selected, expanded and items; `SemanticTree.build` and deterministic `toJson` (ids reuse control keys, else tree path); `Fenix.IDE --semantics-studio [PROYECTO MODO]` dumps the Studio tree (approximate text metrics, so bounds are layout-only); `KeyboardAudit.audit`; `Contrast` (WCAG) and `ContrastAudit`. Checkbox, RadioButton, TabControl, DocumentTabs, menu items and toolbar buttons are now focusable (tabs switch with Left/Right). Default theme tokens raised to 4.5:1 for body text (`Accent.Primary`, `Accent.Hover`, `Text.Secondary`, `Input.Placeholder`, `Slider.Fill`); known remaining: `Danger` background fails with white (3.76) and primary text (3.02); ADR-0018 records the bridge decision. | L | G1 |
| P10.G4 | Everyday controls and forms | Tooltip, context menu, toast, popover, progress/spinner, date/time/file/color pickers, editable `DataGrid`, validation and error props. Acceptance: a real form sample uses them without custom render callbacks; keyboard and pointer tests per control. | L | R6, R7, G2, G3 |
| P10.G5 | Theme and assets | Token-based theme with light/dark/system and high-contrast variants; runtime switch; image asset store; custom font and icon registration. Acceptance: runtime switch without restart; contrast audit; an app loads PNG assets and a custom font from the asset store. | L | R5, G4 |

### P10.3 Verification and hardening

| ID | Task | Deliverable and acceptance | Size | Depends |
|---|---|---|---|---|
| P10.V1 | GPU golden tests in CI | Required `Fenix.Render.Tests` with a known software adapter; golden images for shapes, text, images, paths and layers; validation errors fail. Acceptance: CI runs the suite without `continue-on-error`; a deliberate pixel change fails with a useful diff. Done 2026-11-11: `Golden.fs` harness (PNG encode/decode, per-channel tolerance plus differing-pixel ratio, `FENIX_GOLDEN_UPDATE=1`, failures written to `FENIX_GOLDEN_OUT`); seven scenes (shapes, gradients-shadows, text, images, paths, layers, dpi-2x) plus a mutation test proving a block change is caught; Linux CI runs the suite required on Mesa lavapipe with `FENIX_GPU_REQUIRED=1`, `FENIX_GPU_ADAPTER=vulkan`, `FENIX_GPU_FALLBACK=1`. Goldens were generated on a hardware Vulkan adapter; lavapipe was not available locally and the first CI run may need tolerance tuning or a golden refresh. Renderer defects found by the goldens were fixed the same day and the goldens refreshed: linear gradients are per-pixel, multi-stop and run from the first stop in the named direction; shadows use an analytic Gaussian blurred rounded rectangle; path fills use a CPU trapezoid sweep that honours `NonZero` and `EvenOdd` for self-intersecting, nested and multi-contour paths; `ImageFit.ScaleDown` never upscales; layer compositing is premultiplied so Multiply and Screen leave the destination unchanged where the layer is transparent. Probe tests in `tests/Fenix.Render.Tests/RendererDefectTests.fs` pin each fix independently of the goldens. | M | R3–R7 |
| P10.V2 | Cross-platform surfaces | macOS CAMetalLayer surface; Windows and Wayland validation; CI matrix green. Acceptance: a real window smoke run on each OS with recorded dates and evidence. | L | R2, V1 |
| P10.V3 | Performance and long-run | Budgets for draw calls, upload bytes, atlas pages, image bytes and frame time; 10,000-frame stress run with resize, images, text and layers; memory bounded. Acceptance: report with before/after numbers; regression fails the gate. | M | R3–R7 |
| P10.V4 | Docs, ADRs and API review | ADR-0018..0025, architecture/P9/platform/testing/performance updates, public API review and XML docs. Acceptance: docs build; no undocumented public surface; ADRs accepted. | M | All |

## Milestone exits

### P10.1 exit

- R1–R5, G1 and G3 are complete.
- Adapter, capabilities and frame stats are visible and tested.
- One device can drive two surfaces; resize and recreate do not leak.
- Instanced batching keeps pixels and improves upload cost.
- Glyph atlas, text cache and image cache are bounded.
- Control state no longer collides across fields, panels or windows.
- Golden tests cover rectangles, text and images.

### P10.2 exit

- R6, R7, G2 and G3 are complete.
- Paths render icons and charts; layers support opacity, clip, blur and backdrop.
- TextArea, IME preedit and candidate placement work.
- Semantic tree, keyboard audit and contrast baseline exist.
- A real sample uses a form, a chart or path, an image, an overlay and a theme.

### P10.3 exit

- GPU tests run in CI with a software adapter on every supported OS.
- Windows/macOS window smoke runs are green and recorded.
- Long-run memory is bounded and performance budgets are enforced.
- ADRs and architecture documents match the implementation.

## First implementation slice

Run these first, in this order:

1. P10.R1 and P10.G1 in parallel; they touch different projects.
2. P10.R2; it changes presenter, engine and GPU contracts.
3. P10.R3; it changes `UiRenderer`, shaders and batching.
4. P10.R4 and P10.R5; serialize them because both touch `UiRenderer`.
5. P10.R6 and P10.R7; serialize them because both change the display list and
   pass composition.

Do not start P10.G2 before P10.R4: text caching and fallback change the text
pipeline that `TextArea` will use.

## Long-horizon execution

Use three long-horizon workstreams, in this order. Each workstream is one
subagent session with a narrow file ownership boundary. Do not split the
renderer across parallel agents: `UiRenderer.fs`, `ICanvas.fs`, the presenter
and `Gpu.fs` are the hot shared files, and parallel edits there cost more in
merge conflicts than they save in wall-clock time.

### Workstream R — Renderer (R1–R7)

- Owns `src/Gpu`, `src/Rendering`, `src/Presentation`, the engine renderer
  changes required by R2 and `tests/Fenix.Render.Tests`.
- Never edits `Fenix.Dsl`, `Fenix.Controls` or `Fenix.Elmish` except the
  headless canvas fake and test harness needed by a new `ICanvas` member.
- Order: R1, R2, R3, R4, R5, R6, R7.
- Checkpoints: after R3 and after R5, run the full build and targeted tests and
  report. Continue in the same session if context allows; otherwise stop at a
  coherent checkpoint and hand off the exact state.
- Definition of done: `FENIX_GPU_SMOKE=1 bash scripts/gates.sh` green, renderer
  tests green, no validation errors, stats and caches bounded.

### Workstream G — GUI (G1–G5)

- Owns `src/Fenix.Dsl`, `src/Fenix.Controls`, `src/Fenix.Elmish`,
  `src/Fenix.Core` when a primitive is required, and their tests.
- Never edits the WebGPU renderer or the presenter. New `ICanvas` methods come
  from Workstream R; G consumes them.
- Order: G1, G3, G2, G4, G5. G1 and G3 do not depend on the renderer; G2 needs
  R4; G4 needs R6 and R7; G5 needs R5.
- Definition of done: state collisions gone, TextArea and IME work, semantic
  tree and keyboard audit exist, a real form sample uses the new controls.

### Workstream V — Verification, platform and docs (V1–V4)

- Owns `tests/Fenix.Render.Tests` after Workstream R hands it over, CI files,
  `docs/`, ADRs and the macOS surface in `Fenix.Presentation.WebGPU.Sdl`.
- Never changes renderer behavior to make a test pass. A failing golden is a
  renderer bug until proven otherwise.
- Order: V1, V3, V2, V4. V2's macOS code can be implemented without a Mac, but
  the task is not complete until a real macOS smoke run is recorded; do not
  claim validation from a cross-build.
- Definition of done: required GPU tests in CI, golden images, stress run,
  ADRs and architecture docs updated.

### Handoff contract

Every workstream ends with a short report:

- tasks completed and tasks remaining;
- files changed;
- commands run and their results;
- known deviations from the plan;
- risks and blockers;
- the exact next task for the following workstream.

The next workstream starts by reading this plan, the report and the current
diff. It does not re-plan completed work. If a task is too large for one
session, stop at a green checkpoint, not in the middle of a refactor.

## Subagent protocol

- One task per subagent. Work in an isolated worktree; never reset or discard
  the user's current checkout.
- Read `AGENTS.md`, this plan, `roadmap/architecture.md` and every file named by
  the task before editing.
- Implement the smallest vertical slice. No drive-by refactors outside the task
  files.
- Add tests for the new behavior. GPU changes add or update golden tests; CPU
  modules add pure tests.
- Run `dotnet fantomas` on changed files, `dotnet build Fenix.slnx`, the
  affected Expecto suites and `FENIX_GPU_SMOKE=1` when GPU code changed.
- Return: summary, changed files, commands and results, known risks, follow-ups.
- Do not commit or push unless explicitly asked.
- Serialize tasks that touch `ICanvas.fs`, `UiRenderer.fs`, `Gpu.fs` or the
  presenter. Parallelize only disjoint task pairs such as R1 + G1.

## Verification

```bash
dotnet fantomas --check src/ tests/ samples/ engine/ benchmarks/
dotnet build Fenix.slnx -c Debug
dotnet run --project tests/Fenix.Render.Tests
FENIX_GPU_REQUIRED=1 dotnet run --project tests/Fenix.Render.Tests
FENIX_GPU_SMOKE=1 bash scripts/gates.sh
dotnet run --project tests/Fenix.Dsl.Tests
dotnet run --project tests/Fenix.Controls.Tests
dotnet run --project tests/Fenix.Elmish.Tests
```

GPU tests skip only when no adapter exists and `FENIX_GPU_REQUIRED` is not set.
A green CPU-only run is not evidence that the renderer works.

## Risks and mitigations

| Risk | Mitigation |
|---|---|
| Device/surface refactor breaks presenter and engine | Keep `ICanvas` stable; migrate presenter first, engine second; add a two-surface test. |
| Device-lost callback is missing from Silk.NET 2.23 | Spike the wgpu-native P/Invoke; if unreliable, fail fast with a documented restart path. Do not claim recovery. |
| Path tessellation quality and cost | Start with non-intersecting fills and round/miter strokes; add golden tests and a bounded mesh cache; record holes and complex joins as follow-ups. |
| Text shaping scope explodes | Ship per-rune fallback and the simple shaper first; put complex shaping and bidi behind `TextShaper` and defer them. |
| Golden images are flaky across drivers | Run with a known software adapter in CI, compare with tolerance and record the adapter in test output. |
| Cache growth returns | Every cache has a byte/entry budget, LRU and a statistic; stress tests enforce the budget. |
| Subagents conflict on shared files | One task per worktree; serialize `ICanvas`, `UiRenderer`, `Gpu` and presenter changes. |
| Renderer work delays GUI features | Run G1 in parallel; keep P10.1 narrow and defer paths/layers until R1–R5 are green. |

## ADRs to write

- ADR-0018: device, surface and frame ownership.
- ADR-0019: instanced display list, pipeline cache and bind-group cache.
- ADR-0020: path tessellation and fill/stroke rules.
- ADR-0021: font fallback, shaping boundary and missing-glyph policy.
- ADR-0022: image decoding, asset cache and immutability.
- ADR-0023: UI layers, compositing and filters.
- ADR-0024: adapter selection, device loss and fallback behavior.
- ADR-0025: semantics and accessibility tree.
- ADR-0006 update: control state scoping and identity.

## Definition of done

A renderer task is done when its pixels, memory, lifetime and cost are all
observable: golden output, bounded cache, disposal test and `RenderStats` entry.
A GUI task is done when it is keyboard-operable, semantically named, visually
verified and covered by an interaction test. A milestone is done when a real
application can use the feature through the public API without a private
renderer hook.
