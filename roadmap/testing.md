# Testing Strategy

> Last updated: 2026-12-21. Counts verified by running every suite.
> Roadmap context: [ROADMAP.md](../ROADMAP.md). Baseline: [audit-2026-10-17.md](audit-2026-10-17.md).

All test projects are Expecto console applications. Run them with
`dotnet run`; `dotnet test` does not discover these tests and silently passes
with zero tests.

## Current coverage (2026-12-21)

| Project | Tests | Status |
|---|---:|---|
| `Fenix.Core.Tests` | 36 | Passing; includes WCAG contrast |
| `Fenix.Layout.Tests` | 173 | Passing; incremental layout and text layout |
| `Fenix.Dsl.Tests` | 82 | Passing; paint states, wrapping and truncation, semantic tree, theme and contrast audit |
| `Fenix.Elmish.Tests` | 126 | Passing; fresh handlers between frames, explicit focus, raw key routing, disabled buttons, keyboard audit, runtime and interaction suite |
| `Fenix.Controls.Tests` | 455 | Passing; typed property inputs, editing, splitter proportions, diff, tabs, trees, grids, dialogs, accessibility snapshots and keyboard reachability |
| `Fenix.Platform.Tests` | 30 | Passing; SDL input mapping and services |
| `Fenix.Engine.Core.Tests` | 55 | Passing |
| `Fenix.Render.Tests` | 115 | Passing; 4 more are skipped unless the GPU run is requested |
| `Fenix.Engine.Render.Tests` | 2 | Passing; 7 more are skipped unless the GPU run is requested |
| **Executable total** | **1074** | Without the 11 GPU cases, which need `FENIX_GPU_SMOKE=1 scripts/gates.sh` |

## Required commands

```bash
dotnet fantomas --check src/ tests/ samples/
dotnet build Fenix.slnx -c Debug

dotnet run --project tests/Fenix.Core.Tests
dotnet run --project tests/Fenix.Layout.Tests
dotnet run --project tests/Fenix.Dsl.Tests
dotnet run --project tests/Fenix.Elmish.Tests
dotnet run --project tests/Fenix.Controls.Tests
dotnet run --project tests/Fenix.Platform.Tests
```

Filter with Expecto arguments:

```bash
dotnet run --project tests/Fenix.Layout.Tests -- --filter "Align.Stretch"
```

## GPU golden tests

`tests/Fenix.Render.Tests` renders fixed scenes offscreen (Rgba8Unorm, fixed size, scale 1 or 2) and compares them with `tests/Fenix.Render.Tests/goldens/<name>.png`. Scenes: `shapes`, `gradients-shadows`, `text` (Inter and JetBrains Mono), `images`, `paths` (fill rules, joins, caps), `layers` (opacity, clip, blend modes, blur) and `dpi-2x`.

- Comparison: a pixel differs when any channel differs by more than the scene's `Channel` tolerance; the test fails when differing pixels exceed `MaxRatio` of the frame. Default is 8 levels and 0.5%; text, paths and layers use 16 levels and 2% to absorb driver anti-aliasing and blur differences.
- On failure the actual frame and a diff (red marks differing pixels) are written to `$FENIX_GOLDEN_OUT`, default `golden-failures/` next to the test binary. The message names the golden path, the differing pixel count and the maximum delta.
- Update goldens after an intentional renderer change: `FENIX_GOLDEN_UPDATE=1 dotnet run --project tests/Fenix.Render.Tests -- --filter-test-list "Fenix.Render.Golden"`, then review every changed PNG by eye before committing. A failing golden is a renderer bug until proven otherwise; never regenerate to make a test pass.
- Without a GPU the tests skip; `FENIX_GPU_REQUIRED=1` makes the suite fail instead. Linux CI installs Mesa lavapipe and runs with `FENIX_GPU_REQUIRED=1 FENIX_GPU_ADAPTER=vulkan FENIX_GPU_FALLBACK=1`, uploading `golden-failures` on failure. `scripts/gates.sh` runs the suite when `FENIX_GPU_SMOKE=1`.
- Defects found by the first goldens (gradients, shadows, path fill rules, `ScaleDown`, Multiply/Screen layers) are fixed and pinned by pixel probes and CPU tessellator tests in `RendererDefectTests.fs`, which run independently of the goldens.

## Test ownership by phase

The roadmap assigns coverage growth explicitly; a feature without an acceptance
test does not exist.

| Area | Owning phase | Target |
|---|---|---|
| Platform/runtime contracts (frames, input, disposal) | P1.T8 | `Fenix.Platform.Tests` and runtime tests in `Fenix.Elmish.Tests` |
| Layout invalidation queues | P1.T7 | `Fenix.Layout.Tests` |
| Text editing model, tokenizer, text layout | P2.T5..T9 | `Fenix.Controls.Tests`, `Fenix.Layout.Tests` |
| Control interaction (synthetic input) | P2.T20 | `Fenix.Controls.Tests` driven through the headless runtime |
| Packaging and template smoke | P6.T2, P7.T2/T3 | template smoke test in CI |

## Current gaps

- Rendering and presentation behavior has no dedicated test project yet (P1.T8).
- SDL backend behavior is validated manually until P1 completes.
- No pixel-level visual regression tests; screenshots are reviewed manually.
- No accessibility or multi-monitor automation (P7, P8).
- Windows/macOS are not exercised in CI until P7.T1.

## Conventions

- Test files live under `tests/<Project>.Tests/` and are listed in the `.fsproj`.
- Each project has an `[<EntryPoint>]` in `Program.fs` registering its modules.
- Use descriptive `test` names and Expecto assertions (`Expect.equal`,
  `Expect.isTrue`, `Expect.hasLength`) or FsCheck for properties.
- Backend-specific tests stay behind the corresponding abstraction or backend
  project; runtime tests use headless fakes, never a native window.
