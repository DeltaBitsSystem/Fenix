# P9 — WebGPU runtime and engine

> Status: in-progress.
> Toolkit renderer work (device/surface lifecycle, batching, paths, layers,
> image assets and render statistics) is planned in
> [P10](10-renderer-and-gui.md). P9 keeps the engine, shared-frame contract and
> engine-specific validation.

## Constraints

- WebGPU is the only renderer.
- UI, 2D and 3D share one `GpuContext`, encoder and submission.
- Engine lives in `engine/` in this repository; engine core has no GPU dependency.
- Source remains F#. The future editor is built with Fenix itself.
- Fidelity, simulation scale and authoring tools all matter. FootballEngine
  (its `FootballEngine.Match3D` viewer and motion system) is the reference
  consumer; `Sample.Scene3D` is the in-repository sample. An engine capability
  is proven when that consumer uses it, not when a sample does.
- FreeType is packaged per RID with bundled UI and monospace fonts.

## Completed slices

- [x] Migrate IDE, samples and generated projects to WebGPU.
- [x] Add first scene renderer, GPU-free engine core and Football sample.
- [x] Package FreeType native assets and embed Inter/JetBrains Mono with licenses.
- [x] Replace object-backed images with RGBA8 data; upload and paint through DSL.
- [x] Add initial headless tests for text, family lists, images and resize.
- [x] Per-pass GPU timing with asynchronous readback and frame timing reports
      (ADR-0025).
- [x] WGSL module composition, typed constants, source-mapped compiler errors
      and generated uniform layouts.
- [x] Verified asset reads and the `ChunkFile` container.
- [x] Allocation-free Verlet cloth.
- [x] Deduplicate the engine sample's PNG writer.

## Remaining work

- [ ] Validate Windows text ABI and desktop presentation on Windows runners.
- [ ] Implement macOS surface integration and validate Retina/native packaging.
- [ ] Add per-character fallback, missing-glyph policy and complex text shaping.
- [ ] Expand GPU tests: DPI, image alpha/order/clips, gradients/shadows,
      transforms, lifecycle and scene/UI composition; require GPU tests in CI
      with a known software adapter rather than best-effort execution.
- [ ] Add image decoding and explicit immutable resource lifetime/eviction;
      current RGBA arrays must not be mutated after first upload.
- [ ] Handle atlas exhaustion and bound text/measurement caches.
- [ ] Define engine MVP acceptance against the reference consumer: a match
      viewer built from Fenix passes (shadows, HDR output, timing), assets read
      through `ChunkFile` or verified files, motion matching on Fenix
      primitives, and a Fenix editor viewport with inspection tools.
- [x] Replace `FramePlan` with a frame graph that allocates transient targets
      and times its stages, and capture and replay frames (ADR-0030, ADR-0031).
- [ ] Establish performance budgets for scene scale, text and editor interaction.

## Verification

```bash
dotnet run --project tests/Fenix.Render.Tests
FENIX_GPU_SMOKE=1 bash scripts/gates.sh
```

Renderer tests skip only when context creation fails and GPU smoke is not
required. With `FENIX_GPU_SMOKE=1`, unavailable adapters are failures. Current
validation is Linux only; do not claim Windows/macOS support from a build alone.
