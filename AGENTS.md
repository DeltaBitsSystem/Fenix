# Fenix — AI-Assisted Development Guide

This file captures the project conventions, patterns, and workflows used by AI coding assistants (opencode, Claude Code, etc.) when contributing to Fenix.

Current state and plan: read `ROADMAP.md` and `roadmap/audit-2026-10-17.md` before starting work. `AGENTS.md` describes conventions; the roadmap describes what to build next.

---

## CRITICAL: How to Run Tests

**ALL test projects use Expecto. They are console apps, NOT `dotnet test` projects.**

```bash
# CORRECT — use `dotnet run`
dotnet run --project tests/Fenix.Layout.Tests
dotnet run --project tests/Fenix.Controls.Tests
dotnet run --project tests/Fenix.Core.Tests
dotnet run --project tests/Fenix.Dsl.Tests
dotnet run --project tests/Fenix.Elmish.Tests
dotnet run --project tests/Fenix.Designer.Tests
dotnet run --project tests/Fenix.IDE.Tests
dotnet run --project tests/Fenix.Platform.Tests
dotnet run --project tests/Fenix.Ai.Tests

# WRONG — this produces NO output and exits silently
dotnet test tests/Fenix.Layout.Tests   # DO NOT DO THIS
dotnet test                             # DO NOT DO THIS
```

**Why?** Expecto tests have `[<EntryPoint>]` and are compiled as console executables.
`dotnet test` uses VSTest/MTP which does not discover Expecto tests. It silently passes with 0 tests.
To filter tests, use Expecto's own CLI args: `dotnet run --project tests/Fenix.Layout.Tests -- --filter "test name"`

---

## How we build

Read the decision principles at the end of `roadmap/vision.md` before changing
anything. In short: simple first, rigor where it matters (safety, data, hot
paths), pragmatism elsewhere, and the toolkit and Studio evolve together.

---

## Project Identity

- **Fenix** is a native desktop application toolkit and IDE for F#.
- It is **F#-first**: the product surface, public APIs, controls, DSL, IDE and samples are F#. Users never install or configure a non-F# runtime.
- A bounded non-F# internal component is allowed when an OS or toolchain boundary requires it, provided it ships with Fenix, stays behind an F# contract and is recorded in an ADR (see `roadmap/decisions/architecture-decisions.md`, ADR-0021).
- The **visual GUI designer** (drag-and-drop, property inspector, code generation) is the flagship feature.
- Inspired by Visual Studio WPF Designer, Lazarus, and Qt Creator.
- Target: F# developers building native desktop applications.

---

## Build & Test Commands

```bash
# Build everything
dotnet build

# Build specific project
dotnet build src/Fenix.Dsl

# Run all tests (IMPORTANT: Expecto projects are console apps, use `dotnet run`)
dotnet run --project tests/Fenix.Layout.Tests

# Run specific test project
dotnet run --project tests/Fenix.Layout.Tests
dotnet run --project tests/Fenix.Controls.Tests
dotnet run --project tests/Fenix.Core.Tests
dotnet run --project tests/Fenix.Dsl.Tests
dotnet run --project tests/Fenix.Elmish.Tests
dotnet run --project tests/Fenix.Designer.Tests
dotnet run --project tests/Fenix.IDE.Tests
dotnet run --project tests/Fenix.Platform.Tests
dotnet run --project tests/Fenix.Ai.Tests

# DO NOT use `dotnet test` with Expecto — it produces no output and exits silently.
# Expecto tests are console apps with [<EntryPoint>]. Use `dotnet run` instead.

# Run every gate in order (format check, build, all 7 suites, smoke runs)
scripts/gates.sh

# Pack every library into the local NuGet feed (~/.fenix/packages) and verify a consumer
scripts/pack-local.sh --verify

# Run a sample
dotnet run --project samples/Sample.Counter

# Run the IDE
dotnet run --project src/Fenix.IDE

# Format code
dotnet fantomas src/ tests/ samples/

# Benchmarks
dotnet run --project benchmarks/Fenix.Benchmarks -c Release
```

---

## Code Conventions

### General
- **No comments** in code unless the logic is genuinely non-obvious. Let types and function names be documentation.
- **No emojis** in code.
- **PascalCase** for types, modules, DUs, records, static members.
- **camelCase** for functions, parameters, let-bindings, private members.
- **No underscores** in identifiers except for module-level constants or interop.

### Architecture & layering
- `Fenix.Core` is the base. `Fenix.Render` and `Fenix.Platform` are independent siblings that must not reference each other.
- `Fenix.Presentation` is the only abstraction allowed to compose a platform window with a render canvas.
- Higher layers: `Fenix.Layout`, `Fenix.Dsl`, `Fenix.Controls`, `Fenix.Elmish`, `Fenix.Designer`, `Fenix.IDE`.
- A lower layer must never reference a higher layer.
- WebGPU is the only renderer. Backend implementations (WebGPU, SDL) must only implement interfaces from their abstraction layer.
- UI and engine scenes share one `GpuContext`, encoder and submission. Engine core in `engine/` must stay GPU-free.
- Use interfaces (`ICanvas`, `IWindow`, `IApplicationHost`, `IFrameScheduler`, `IDispatcher`, `IPresenter`) for all backend abstractions.
- The normative architecture is `roadmap/architecture.md`; current work is planned in `ROADMAP.md`.

### Implementation language
- Prefer F# for all first-party code. F# is the default, the public surface and the language users interact with.
- A non-F# complement is allowed only for a bounded OS or toolchain boundary where F# is unsafe or impractical. It must have no public API, ship with Fenix so the user installs nothing extra, stay behind an F# contract, and be recorded in an ADR with tests and packaging.
- Do not add C#, JavaScript or native code to product logic, controls, DSL, samples or public APIs. A complement must not become a second platform.
- The terminal PTY helper is the current implemented example; see `docs/terminal.md`.

### F# style
- Use **records** over classes. Use **DUs** over enums. Use **modules** over static classes.
- Use `open` at the top of files — avoid fully qualified names.
- Prefer `let f x = ...` over `let f (x: Type) = ...` — type annotations only where inference is ambiguous or at public API boundaries.
- Use `'T` for generic type parameters.
- Prefer `{| ... |}` anonymous records only for ad-hoc local data.
- Use `{ ... with ... }` copy-and-update expressions for immutable mutations.
- Prefer `match` expressions with exhaustive patterns over `if/then/else`.
- Use `Result` and `Option` for fallible operations — avoid exceptions for control flow.

### Elmish patterns
- `Model` is an immutable record with all application state.
- `Msg` is a DU of all possible events/messages.
- `update : Msg -> Model -> Model` is a pure function.
- `view : Model -> Element` is a pure function returning the DSL tree.
- `Cmd<'msg>` is a list of imperative commands wrapped as `('msg -> unit) -> unit`.
- Side effects go in `Cmd` — not in `update` or `view`.

### DSL patterns
- UI is built with builder functions: `vstack [props] [children]`, `hstack [props] [children]`.
- Leaf elements: `text "..." [props]`, `button "..." [props]`, `textInput "placeholder" [props]`.
- Props are functions `Prop = Element -> Element` listed in the builder's first argument.
- All visual properties go through props — no direct mutation of `Element` fields.
- Custom controls follow `Control.create : ... -> Element` returning a fully configured `Element`.

### Testing conventions
- Use **Expecto** for unit testing.
- Use **FsCheck** for property-based testing where appropriate.
- Native helper projects are the one exception: they use the Zig SDK test runner (`dotnet test` on the `.zigproj`), not Expecto. The "never use `dotnet test`" rule applies to .NET Expecto projects.
- Test files mirror source files: `src/Fenix.Layout/LayoutCompute.fs` -> `tests/Fenix.Layout.Tests/LayoutCompute.Tests.fs`.
- Prefer `test "description" { ... }` with descriptive names.
- Use `Expect.equal`, `Expect.isTrue`, `Expect.hasLength` for assertions.

### Theme system

- `Fenix.Dsl/Types.fs` defines the single `Theme` record. `ThemeCatalog.fs` exposes `Themes.dark`, `Themes.light`, `Themes.withAccent`, `Themes.withDensity` and `Themes.resolve`.
- A theme is built in two steps: a `ThemePalette` (base colours and font families) and `Theme.fromPalette`, which derives every control style. `ThemeRecipe.palette` derives a palette from a few OKLCH parameters; an app with its own brand fills a `ThemePalette`, calls `Theme.fromPalette` and overrides the record fields it wants different.
- Semantic colours go through `Tone` (`Neutral`, `Accent`, `Info`, `Success`, `Warning`, `Danger`, `Highlight`) and `Tone.color theme tone`; the `textTone` prop colours text by tone. Buttons pick a `ButtonVariant` (`Primary`, `Secondary`, `Ghost`, `Danger`) styled by `theme.Buttons`.
- Controls read the injected theme (`DrawContext.Theme`, `element.Theme`, `Props.themed`); no control takes a `theme` argument or forces a `Key` from its label. Display building blocks live in `Fenix.Controls/Surfaces.fs` (`Card`, `Panel`, `Stat`, `KeyValue`, `EmptyState`, `Banner`, `PageHeader`, `SectionHeader`, `Divider`, `Label`) and `Chip.fs` (`Chip`, `Badge`); apps compose these instead of redrawing them.
- A theme is a value, not CSS or a package. Color tokens, typography, metrics, chrome and component styles live in one record; component states are explicit fields, not a cascade.
- `Paint` and controls read `theme.*`; do not add visual colors, radii or control sizes outside the theme. `ToLayout` reads `ThemeMetrics` for default control sizes.
- `Render.runWithTheme` takes the theme from the model; `Render.injectTheme` applies `explicit > inherited > default`.
- The IDE stores `ThemeSettings` (variant, accent, density) in `IdeState`, persists them in `.fenix/studio.json` and resolves the `Theme` value when settings change. The Designer and `StudioCapture` receive the active theme.
- `ThemeSettings` is the persisted shape; never persist a resolved `Theme` record.

### Layout architecture
- **LayoutNode** has a `Parent: LayoutNode option` field — always set by `ToLayout.toLayoutNode` or `Combinators`.
- **LayoutManager** owns incremental layout: `InvalidateMeasure(node)` propagates up to the root; `ExecutePass` re-measures. Note: the invalidation queues are currently drained without processing — P1.T7 fixes this before relying on incremental behavior.
- **Measure.measure** checks `IsMeasureValid` + constraint equality before recursing — skip clean subtrees.
- **Engine.compute** uses a shared `LayoutManager` instance — calls `Reset()`, `InvalidateMeasure(root)`, then `ExecutePass()`.
- **Direction.Overlay** stacks children in the same content rect. Measure uses the largest child; arrange places each child at the content origin, honoring `Fill` and explicit sizes. The IDE menu layer uses it to paint menus above the workspace without shifting content.
- **Render.fs** caches `LayoutNode` separately from layout computation — only rebuilds LayoutNode when the Element tree changes, not on resize.

---

## Project Structure

```
src/
├── Fenix.Core/                    Primitive types — zero dependencies
├── Fenix.Layout/                  Flexbox layout engine
├── Fenix.Dsl/                     UI DSL (Element, Prop, builders, paint, hittest)
├── Fenix.Elmish/                  MVU runtime (Cmd, Program, Render)
├── Fenix.Controls/                Widget library
├── Fenix.Designer/                Visual designer
├── Fenix.IDE/                     Fenix Studio
├── Rendering/
│   ├── Fenix.Render/              Rendering interfaces (ICanvas)
│   └── Fenix.Render.WebGPU/       WebGPU canvas and FreeType text
├── Platform/
│   ├── Fenix.Platform/            Lifecycle, windows, input, services (contracts)
│   ├── Fenix.Platform.Sdl/        SDL3 implementation
│   └── Fenix.Platform.Headless/   Test fakes implementing the same contracts
└── Presentation/
    ├── Fenix.Presentation/        IPresenter, FrameInfo
    └── Fenix.Presentation.WebGPU.Sdl/  Window-to-canvas bridge (WebGPU over SDL)
```

**Key principle**: If you need to add a new file, first check whether it belongs in an existing project or requires a new one. New projects are expensive — exhaust existing projects first.

---

## File Navigation

### Core types
- `src/Fenix.Core/Types.fs` — Point, Size, Rect, Color, Dim, Edges
- `src/Fenix.Dsl/Types.fs:122` — `Element` record definition, `ElementKind` DU

### Layout engine
- `src/Fenix.Layout/Measure.fs` — flexbox measure pass (recursive, cache-aware)
- `src/Fenix.Layout/Arrange.fs` — flexbox arrange pass (position + size)
- `src/Fenix.Layout/Combinators.fs` — `elem`, `row`, `col`, `overlay`, `shrink` builders
- `src/Fenix.Layout/Engine.fs` — top-level `compute` (Reset, InvalidateMeasure, ExecutePass)
- `src/Fenix.Layout/LayoutManager.fs` — incremental invalidation + cache logic

### DSL and rendering
- `src/Fenix.Dsl/Props.fs` — 50+ composable prop functions
- `src/Fenix.Dsl/Paint.fs` — recursive visual rendering (gradients, shadows, borders, text)
- `src/Fenix.Dsl/ToLayout.fs` — Element -> LayoutNode conversion
- `src/Fenix.Dsl/HitTest.fs` — recursive point-in-rect click dispatch

### Elmish runtime
- `src/Fenix.Elmish/Inspection.fs` — headless semantic inspection and golden reports
- `src/Fenix.Elmish/Cmd.fs` — `Cmd<'msg>` type
- `src/Fenix.Elmish/Program.fs` — `Program.run` bootstrap
- `src/Fenix.Elmish/Render.fs` — Elmish -> Render bridge

### Controls
- `src/Fenix.Controls/TextInput.fs` — text input (caret, selection and clipboard land in P2)
- `src/Fenix.Controls/Icon.fs` — `Icon.view` and `Button` (variants, toggle, icon-only with required tooltip)
- `src/Fenix.Controls/Surfaces.fs` — design-system blocks (Card, Panel, Stat, Banner, headers, labels)
- `src/Fenix.Controls/Slider.fs` — horizontal slider with track/fill/thumb (drag lands in P2)
- `src/Fenix.Controls/TabControl.fs` — tab headers + active tab painting
- `src/Fenix.Controls/DataGrid.fs` — headers, rows, columns, cell rendering
- `src/Fenix.Controls/CodeEditor.fs` — F# tokenizer, syntax highlighting, line numbers
- `src/Fenix.Controls/StudioIcon.fs` — rail icons; embeds 48px PNGs from `assets/icons` and tints them per theme through `DrawImage`

### Designer
- `src/Fenix.Designer/DesignerTypes.fs` — DesignerNode, SelectionState, ControlKind
- `src/Fenix.Designer/DesignerDocument.fs` — validation, transactions, undo history
- `src/Fenix.Designer/DesignerCommands.fs` — JSON deserialization of operations
- `src/Fenix.Designer/DesignRuntime.fs` — design document runtime (bindings, actions, slots, theme tokens)
- `src/Fenix.Designer/DesignerCanvas.fs` — designer preview built on DesignRuntime, selection/hover borders
- `src/Fenix.Designer/ToolboxPalette.fs` — categorized palette
- `src/Fenix.Designer/PropertyInspector.fs` — property editing
- `src/Fenix.Designer/CodeGenerator.fs` — JSON serialization + F# code generation

### IDE
- `src/Fenix.IDE/Program.fs` — IDE entry point, workspace modes, message handling (split into modules in P4)
- `src/Fenix.IDE/DesignCli.fs` — headless design commands (validate, inspect, apply, export)
- `src/Fenix.IDE/AiRuntime.fs` — provider/model resolution from AI settings
- `src/Fenix.IDE/AppInspection.fs` — candidate app semantic inspection
- `src/Fenix.IDE/EvalCli.fs` — repeatable AI loop evaluation harness
- `src/Fenix.IDE/Studio.fenix.json` — self-hosted Studio shell (slots for menu, toolbar, rail, workspace, status)
- `src/Fenix.IDE/StudioDesign.fs` — loads the embedded/source Studio shell document
- `src/Fenix.IDE/FSharpCompiler.fs` — compilation wrapper (rewired in P4)

### IDE and semantic tooling
- `src/Fenix.IDE/FSharpSemantic.fs` — FCS project loading, diagnostics, symbols, references and transactional rename.
- `src/Fenix.IDE/TaskRuntime.fs` — agent tool loop and budgets.
- `src/Fenix.IDE/TaskWorkspace.fs` — worktrees, safe paths, diffs and apply/revert.
- `src/Fenix.IDE/TaskRunner.fs` — DeepSeek task host and candidate capture.

### Rendering backends and platform
- `src/Rendering/Fenix.Render/ICanvas.fs` — ICanvas interface
- `src/Rendering/Fenix.Render.WebGPU/UiRenderer.fs` — WebGPU canvas
- `src/Rendering/Fenix.Render.WebGPU/Font.fs` — packaged FreeType and embedded fonts
- `src/Gpu/Fenix.Gpu/Gpu.fs` — shared GPU context and resource ownership
- `src/Gpu/Fenix.Gpu/GpuTiming.fs` — `GpuPassTimer` (per-pass GPU time, asynchronous readback); frame timing reports live in `src/Rendering/Fenix.Render/FrameTiming.fs`
- `src/Gpu/Fenix.Gpu/ShaderLibrary.fs` — WGSL modules with `#import`, typed constants, source-mapped errors; `UniformLayout`

### Engine
- `engine/src/Fenix.Engine.Core/` — GPU-free engine core: scene, culling, `FramePlan`, skeleton, motion index, inertializer, RNG, SIMD, `Cloth`, `AssetFile` and `ChunkFile`
- `engine/src/Fenix.Engine.Render.WebGPU/` — `SceneRenderer` (reference renderer), `DirectionalShadowPass`, `HdrOutputPass`, `ReversedDepth`
- FootballEngine's `FootballEngine.Match3D` is the reference consumer; a capability it needs and others could use belongs here, not in the game
- `src/Platform/Fenix.Platform/Contracts.fs` — IWindow, IApplicationHost, IFrameScheduler, IDispatcher, services
- `src/Platform/Fenix.Platform.Sdl/SdlWindow.fs` — SDL3 IWindow (under completion in P1)
- `src/Presentation/Fenix.Presentation/IPresenter.fs` — window-to-canvas bridge contract
- `src/Presentation/Fenix.Presentation.WebGPU.Sdl/WebGpuSdlPresenter.fs` — WebGPU-over-SDL presenter

---

## Common Pitfalls

### `dotnet test` does nothing
Expecto tests are console apps with `[<EntryPoint>]`. `dotnet test` uses VSTest which cannot discover them — it silently passes with 0 tests. Always use `dotnet run --project tests/<Project>`.

### Type annotations where not needed
Do not add type annotations to every parameter. The project style is `let f x = ...` not `let f (x: Type) = ...`. Only annotate at public API boundaries or where inference is ambiguous.

### Comments in code
The project follows a no-comments convention. Do not add comments unless the logic is genuinely non-obvious. Let types and function names be documentation.

### Missing `Parent` on LayoutNode
When creating or modifying LayoutNode trees, always ensure `Parent` is set. `ToLayout.toLayoutNode` and `Combinators` handle this. If you construct nodes manually, you will break layout traversal.

### Violating layer dependencies
A lower layer must never reference a higher layer. Controls must never import WebGPU, SDL or other backend libraries. Backend implementations (`Render.WebGPU`, `Platform.Sdl`) implement their abstraction contracts; only `Presentation.*` may compose a platform backend with a renderer backend.

### Not running fantomas after changes
`TreatWarningsAsErrors=true` is on. Fantomas formatting issues can cause warnings which become errors. Run `dotnet fantomas src/ tests/` on changed files before committing.

### Using `Shrink` without understanding flexbox semantics
`Shrink` (in `LayoutProps`) controls how much a child shrinks relative to siblings when the container overflows. A `Shrink` of 0 means the element will not shrink. Default is typically 1.0. See `src/Fenix.Layout/Measure.fs:184` for the shrink algorithm.

---

## Performance Notes

### Hot paths
- **Measure.measure** — recursive, called on every layout pass. Cache-aware: checks `IsMeasureValid` + constraint equality before recursing.
- **Arrange.arrange** — second pass of layout, positions and sizes every node.
- **Paint.paint** — recursive visual tree traversal through `ICanvas`.
- **HitTest.hitTest** — recursive point-in-rect on mouse events.

### Allocation budgets
- Layout passes should avoid allocating new records — use `{ node with ... }` copy-and-update.
- Reuse GPU pipelines, uploaded images and glyph atlas entries; do not create them per primitive.
- Font lookups go through `FontManager`; do not parse fonts per text draw.

### What to avoid
- Do not rebuild the full Element tree on every frame. The Elmish model update produces a new tree, but `Render.fs` diffs and only updates changed nodes.
- Do not allocate `LayoutNode` trees on resize — they are cached and only rebuilt when the Element tree changes.
- Do not use `Array.append` or `List.append` in tight loops — use `ResizeArray` or pre-allocated arrays.
- Do not use exceptions for control flow in hot paths — use `Result` or `Option`.

---

## Common Patterns

### Adding a new control
1. Create file `src/Fenix.Controls/<NewControl>.fs`
2. Open it in `Fenix.Controls.fsproj`
3. Define an internal state record (if stateful) in `Types.fs` using a unique key
4. Implement `create` that returns `Element` with internal handlers
5. Add tests in `tests/Fenix.Controls.Tests/`
6. Add the control to the designer toolbox palette (`ToolboxPalette.fs`)

### Adding a new prop
1. Add the field to the `Element` record in `Fenix.Dsl/Types.fs`
2. Add a prop function in `Fenix.Dsl/Props.fs`
3. Handle it in `Fenix.Dsl/ToLayout.fs` (if layout-related)
4. Handle it in `Fenix.Dsl/Paint.fs` (if rendering-related)

### Adding a new designer feature
1. Add designer types in `Fenix.Designer/DesignerTypes.fs`
2. Implement visual rendering in `Fenix.Designer/DesignerCanvas.fs`
3. Wire up interactions in `DesignerCanvas.fs` mouse handlers
4. Add to `Fenix.IDE/Program.fs` message handling

---

## AI Workflow

When making changes:

1. **Understand before editing** — Read the relevant files first. Understand the layer and patterns.
2. **Build before committing** — Always run `dotnet build` to check for type errors.
3. **Test before committing** — Run `dotnet run --project <test-project>` for the affected test project(s). NEVER use `dotnet test`.
4. **Format** — Run `dotnet fantomas` on changed files.
5. **Check warnings** — `TreatWarningsAsErrors=true` is on. Fix all warnings.

### New feature checklist
- [ ] Does it follow the layered architecture?
- [ ] Does it keep the user-facing surface F#-first, with any non-F# complement behind an ADR-approved contract?
- [ ] Are the types immutable?
- [ ] Are functions pure (no side effects unless explicitly needed)?
- [ ] Are there tests?
- [ ] Does the designer need to know about it?
- [ ] Does it need a sample update?

---

## Documentation References

Detailed plans and design documents live in `roadmap/` and top-level markdown files:

| Document | Description |
|---|---|
| `ROADMAP.md` | Master plan: milestones, gates, phase index |
| `roadmap/vision.md` | Product vision, pillars, non-goals |
| `roadmap/audit-2026-10-17.md` | Audited baseline: build/test results, findings |
| `roadmap/plan/*.md` | Task-level phase plans (the implementation surface) |
| `roadmap/architecture.md` | Normative platform architecture v2 |
| `roadmap/decisions/architecture-decisions.md` | ADR log |
| `roadmap/integration/platform-v2-migration.md` | Migration checklist for P0/P1 |
| `roadmap/testing.md` | Test strategy and current counts |
| `roadmap/phases/*.md` | Historical alpha plans (superseded by `roadmap/plan/`) |
| `roadmap/layout/engine-v2.md` | Historical layout design reference |
| `roadmap/integration/wayland-native.md` | Future research input for P8 |

---

## Git Conventions

This section captures project git conventions. Since this is a new project, conventions are establishing as the team grows.

### Commit messages
- Use imperative mood: "Add feature" not "Added feature"
- Keep subject line under 72 characters
- Reference issue numbers when applicable: `Fix layout overflow #42`

### Branch naming
- `feature/<name>` for new features
- `fix/<name>` for bug fixes
- `refactor/<name>` for refactoring
- `docs/<name>` for documentation changes

### What to commit
- Only commit source files, tests, samples, and project files
- Never commit `bin/`, `obj/`, `.vs/`, or other build artifacts
- Never commit secrets, keys, or connection strings

---

## Package Dependencies

| Package | Version | Used By |
|---|---|---|
| Silk.NET.WebGPU / Native.Wgpu | 2.23.0 | Fenix.Gpu and GPU backends |
| AlvorKit.FreeType.Native | 2.14.3.9 | Fenix.Render.WebGPU; per-RID native assets |
| SDL3-CS | 3.4.x | Fenix.Platform.Sdl (declared; final binding decided by P1.T1) |
| FSharp.Compiler.Service | 43.14.x | Fenix.IDE (semantic diagnostics, symbols, references, rename) |
| Expecto | 11.1.x | All test projects |
| FsCheck | 2.16.x | Test projects |
| BenchmarkDotNet | 0.14.x | Fenix.Benchmarks |

All versions are centrally managed in `Directory.Packages.props`.
