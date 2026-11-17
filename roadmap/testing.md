# Testing Strategy

> Last updated: 2026-11-17. Counts verified by running every suite.
> Roadmap context: [ROADMAP.md](../ROADMAP.md). Baseline: [audit-2026-10-17.md](audit-2026-10-17.md).

All test projects are Expecto console applications. Run them with
`dotnet run`; `dotnet test` does not discover these tests and silently passes
with zero tests.

## Current coverage (2026-11-17)

| Project | Tests | Status |
|---|---:|---|
| `Fenix.Core.Tests` | 33 | Passing; includes WCAG contrast |
| `Fenix.Layout.Tests` | 150 | Passing; incremental layout and text layout |
| `Fenix.Dsl.Tests` | 50 | Passing; paint states, wrapping and truncation, semantic tree, theme and contrast audit |
| `Fenix.Elmish.Tests` | 93 | Passing; fresh handlers between frames, explicit focus, raw key routing, disabled buttons, keyboard audit, runtime and interaction suite |
| `Fenix.Controls.Tests` | 399 | Passing; typed property inputs, editing, splitter proportions, vector icons, diff, tabs, trees, grids, dialogs, terminal view, accessibility snapshots and keyboard reachability |
| `Fenix.Designer.Tests` | 64 | Passing; clipboard IDs, resize snap/minimum, selection and atomic gesture undo |
| `Fenix.IDE.Tests` | 141 | Passing; real controller edit/save/design/build/run, protected batch save/close, stale gesture rejection, local runners, NuGet argv, persistence and terminal runtime/integration; sequenced because runtime process ownership is shared |
| `Fenix.Platform.Tests` | 53 | Passing; SDL input mapping, services and native PTY integration; 5 Windows-only tests ignored on Linux |
| `Fenix.Ai.Tests` | 120 | Passing against fake providers; no paid API calls |
| `Fenix.Terminal.Tests` | 128 | Passing; parser, screen, UTF-8, reflow, selection and key encoding, including FsCheck groups |
| `Fenix.Engine.Core.Tests` | 7 | Passing |
| `Fenix.Render.Tests` | 6 | Passing with GPU required on Linux/Vulkan |
| **Executable total** | **1238** | All green in the normal gate; GPU adds 6 tests with `FENIX_GPU_SMOKE=1` |

## Required commands

```bash
dotnet fantomas --check src/ tests/ samples/
dotnet build Fenix.slnx -c Debug

dotnet run --project tests/Fenix.Core.Tests
dotnet run --project tests/Fenix.Layout.Tests
dotnet run --project tests/Fenix.Dsl.Tests
dotnet run --project tests/Fenix.Elmish.Tests
dotnet run --project tests/Fenix.Controls.Tests
dotnet run --project tests/Fenix.Designer.Tests
dotnet run --project tests/Fenix.IDE.Tests
dotnet run --project tests/Fenix.Platform.Tests
dotnet run --project tests/Fenix.Ai.Tests
dotnet run --project tests/Fenix.Terminal.Tests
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
test does not exist for agents.

| Area | Owning phase | Target |
|---|---|---|
| Platform/runtime contracts (frames, input, disposal) | P1.T8 | `Fenix.Platform.Tests` and runtime tests in `Fenix.Elmish.Tests` |
| Layout invalidation queues | P1.T7 | `Fenix.Layout.Tests` |
| Text editing model, tokenizer, text layout | P2.T5..T9 | `Fenix.Controls.Tests`, `Fenix.Layout.Tests` |
| Control interaction (synthetic input) | P2.T20 | `Fenix.Controls.Tests` driven through the headless runtime |
| Designer geometry and gestures | P3.T1..T15 | `Fenix.Designer.Tests` plus CLI tests in `Fenix.IDE.Tests` |
| Studio commands, diagnostics, build/run | P4.T11 | `Fenix.IDE.Tests` |
| AI providers, agent permissions, tools | P5.* | new provider/agent suites with fake servers |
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
- Tests that shell out (`dotnet build`) write under `/tmp/opencode` and clean
  after themselves, as `Fenix.IDE.Tests` already does.
