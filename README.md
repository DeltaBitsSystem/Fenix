# Fenix

**Native desktop and mobile GUI toolkit, visual designer, and Studio — built in F#, rendered with WebGPU.**

[![.NET](https://img.shields.io/badge/.NET-11.0-512BD4?logo=dotnet)](global.json)
[![F#](https://img.shields.io/badge/F%23-First-378BBA?logo=fsharp)](AGENTS.md)
[![WebGPU](https://img.shields.io/badge/Renderer-WebGPU%20%2F%20Vulkan-2C4F7C)](src/Gpu/Fenix.Gpu/Fenix.Gpu.fsproj)
[![Android](https://img.shields.io/badge/Android-Validated%20(arm64)-3DDC84?logo=android)](docs/platforms.md)
[![License](https://img.shields.io/badge/License-MIT-green)](LICENSE)

Fenix is an F#-native application toolkit designed from the ground up for speed, clarity, and cross-platform reach. One Elmish MVU model, one pure F# flexbox layout engine, and one WebGPU renderer drive both **native desktop applications** and **native Android applications** — alongside a self-hosted **Visual Designer** and **Fenix Studio** IDE built on the same stack.

No Electron. No XAML. No CSS. No JavaScript runtime.

![Fenix Pulse — GPU and Fleet Telemetry rendered in pure F# and WebGPU](docs/screenshots/pulse-dark.png)

*Every screenshot below is captured directly from runnable Fenix applications rendered by the WebGPU backend (`--fenix-snapshots` / `--capture`).*

---

## Showcase

### Built with Fenix — FootballEngine

[FootballEngine](https://github.com/DeltaBitsSystem/FootballEngine) is a football management game written in F# on Fenix. Every screen of the game is a Fenix Elmish app, and the 3D match viewer draws its stadium, crowd and players with `Fenix.Engine.Render.WebGPU` on the same device and frame as the UI.

![FootballEngine — a generated stadium and its crowd, rendered by Fenix](docs/screenshots/footballengine-stadium.webp)

| Tactics | Your desk |
|---|---|
| ![FootballEngine tactics screen](docs/screenshots/footballengine-tactics.webp) | ![FootballEngine today screen](docs/screenshots/footballengine-today.webp) |

![FootballEngine — players in the box, seen through the goal net](docs/screenshots/footballengine-detail.webp)

### Real-Time Telemetry & Live Theming — `Sample.Pulse`

Custom WebGPU Bezier charts, radial GPU gauges, segmented meters, live search filtering, and instant Dark/Light + accent re-theming — built with `Fenix.Desktop` in a single F# file.

| Dark (Ember) | Light (Paper · Cobalt) |
|---|---|
| ![Fenix Pulse Dark](docs/screenshots/pulse-dark.png) | ![Fenix Pulse Light](docs/screenshots/pulse-light.png) |

```bash
dotnet run --project samples/Sample.Pulse
```

### Pro Audio DSP Console — `Sample.AudioRack`

An 8-channel mixer with custom SDF vertical faders, 22-segment stereo VU meters with peak hold, a 40-band FFT spectrum analyzer, and a 5-band parametric EQ curve.

![Fenix StudioRack — 8-Channel Audio Mixer and Parametric EQ](docs/screenshots/audiorack.png)

```bash
dotnet run --project samples/Sample.AudioRack
```

### Self-Hosted Fenix Studio & Visual Designer — `src/Fenix.IDE`

Fenix Studio is built on Fenix itself (`Studio.fenix.json`), pairing a visual drag-and-drop designer and property inspector with F# syntax highlighting, FCS semantic tooling, an embedded PTY terminal, and a workspace-scoped AI agent.

| Visual Designer | F# Code Editor & Agent Workspace |
|---|---|
| ![Fenix Studio Visual Designer](docs/screenshots/studio-designer.png) | ![Fenix Studio Code Editor](docs/screenshots/studio-code.png) |

```bash
dotnet run --project src/Fenix.IDE
```

### Shared-Device 3D Engine + HUD — `engine/samples`

3D WGSL scenes and 2D Fenix HUDs share a single `GpuDevice`, command encoder, and frame submission with zero copies between passes. `Fenix.Engine.Core` holds GPU-free building blocks for simulations and animation: fixed-step clocks, SIMD math, a 2D spatial grid, scene culling, skeletons, an inertializer and a motion index. `Fenix.Engine.Render.WebGPU` adds the scene renderer, skinning, reversed depth, a directional shadow pass and HDR output.

| 3D Scene + Frame Telemetry (`Sample.Scene3D`) |
|---|
| ![Fenix Scene3D](docs/screenshots/engine-scene3d.png) |

```bash
dotnet run --project engine/samples/Sample.Scene3D
```

### Controls, Vector Icons & Typography — `Sample.Gallery`

Resolution-independent SVG path icons, buttons, toggles, segmented level meters, and typography roles across Dark and Light themes.

| Dark Theme | Light Theme |
|---|---|
| ![Fenix Gallery Dark](docs/screenshots/gallery-dark.png) | ![Fenix Gallery Light](docs/screenshots/gallery-light.png) |

```bash
dotnet run --project samples/Sample.Gallery
```

---

## Why Fenix

- **F#-first by design.** Immutable models, pure `update` functions, and a composable functional DSL (`vstack`, `hstack`, `button`, `TextInput`, `ScrollContainer`). Every public API, control, sample, and Studio surface is idiomatic F#.
- **One WebGPU pipeline everywhere.** UI, 2D vector/SDF primitives, FreeType glyph atlases, and 3D scenes (`engine/`) share a single `GpuDevice`, command encoder, and frame submission.
- **Invalidation-driven & fluid.** Frames render only when state, metrics, or animations change — zero idle polling. On Android, `Choreographer` paces frames at native 60/90/120 Hz with touch-slop disambiguation, fling physics, edge-to-edge `SafeArea` insets, and native IME support.
- **Toolkit and Studio evolve together.** Fenix Studio is self-hosted via `DesignRuntime` (`Studio.fenix.json`) and includes a visual drag-and-drop canvas, property inspector, F# code generator, FSharp.Compiler.Service diagnostics/rename, an embedded PTY terminal, and a deterministic CLI/JSON interface for scripts and AI agents.
- **Strict architecture, honest validation.** Lower layers never reference higher ones; platform and rendering remain independent contracts composed only in Presentation; `TreatWarningsAsErrors` is enabled across the solution and backed by 1,300+ Expecto tests.

---

## A Fenix App in 25 Lines

```fsharp
open Fenix.Dsl
open Fenix.Dsl.Leaves
open Fenix.Dsl.Props
open Fenix.Elmish
open Fenix.Desktop

type Msg = Increment | Decrement

let init () = 0, Cmd.none

let update msg count =
    match msg with
    | Increment -> count + 1, Cmd.none
    | Decrement -> count - 1, Cmd.none

let view count dispatch =
    let theme = Themes.dark
    vstack [ widthFill; heightFill; padding 24f; gap 16f; justify Justify.Center; align Align.Center ] [
        text (sprintf "Count: %d" count) [ textStyle (toTextStyle { theme.Text.Primary with Size = 28f; Bold = true }) ]
        hstack [ gap 12f ] [
            button "- 1" [ width 96f; height 40f; onClick (fun () -> dispatch Decrement) ]
            button "+ 1" [ width 96f; height 40f; onClick (fun () -> dispatch Increment) ]
        ]
    ]

[<EntryPoint>]
let main _ =
    Program.mkProgram init update view
    |> App.create "Fenix Counter"
    |> App.withSize 420f 280f
    |> App.withTheme (fun _ -> Themes.dark)
    |> App.run
```

The exact same `init`, `update`, and `view` run on Android by hosting the program in `FenixActivity` with `WebGpuAndroidPresenter` and `Render.attachWithTheme` — see [samples/Sample.Counter.Android/MainActivity.fs](samples/Sample.Counter.Android/MainActivity.fs).

---

## Quick Start

### Desktop (Linux)

Prerequisites: **.NET SDK 11.0.100** (pinned in [global.json](global.json)), SDL3, and a Vulkan/WebGPU-capable GPU driver.

```bash
# Build the desktop solution
dotnet build Fenix.slnx -c Debug

# Run the reference desktop sample
dotnet run --project samples/Sample.Counter

# Launch Fenix Studio
dotnet run --project src/Fenix.IDE

# Run all Expecto test suites (use dotnet run, never dotnet test)
dotnet run --project tests/Fenix.Core.Tests
dotnet run --project tests/Fenix.Layout.Tests
dotnet run --project tests/Fenix.Dsl.Tests
dotnet run --project tests/Fenix.Controls.Tests
dotnet run --project tests/Fenix.Elmish.Tests
dotnet run --project tests/Fenix.Designer.Tests
dotnet run --project tests/Fenix.IDE.Tests
dotnet run --project tests/Fenix.Platform.Tests
dotnet run --project tests/Fenix.Ai.Tests
dotnet run --project tests/Fenix.Terminal.Tests

# Run format check, build, test suites, and smoke runs
scripts/gates.sh
```

> **Wayland note:** Prefix desktop runs with `SDL_VIDEODRIVER=x11` until native Wayland validation completes.

### Android (Vulkan + Choreographer)

Android projects live in a dedicated solution ([Fenix.Android.slnx](Fenix.Android.slnx)) so desktop builds stay completely independent of the Android workload.

Prerequisites: `.NET 11` `android` workload (`sudo dotnet workload install android`), Android SDK (API 36/37) + NDK, JDK 21, and Rust with Android targets (`aarch64-linux-android` / `x86_64-linux-android`).

```bash
# 1. Build ABI-matched libwgpu_native.so (16 KB page-aligned) and libfreetype.so
ANDROID_ABIS=arm64-v8a ./scripts/fetch-android-natives.sh

# 2. Build the Android solution
dotnet build Fenix.Android.slnx -c Debug

# 3. Install and run on a device over USB or adb wireless debugging
dotnet build samples/Sample.Counter.Android/Sample.Counter.Android.fsproj -t:Run -c Debug
```

See [docs/platforms.md](docs/platforms.md) for wireless debugging setup, SDK properties, and device validation details.

### Consume Fenix as a NuGet Package

```bash
scripts/pack-local.sh --verify
```

Packs every `Fenix.*` library into `~/.fenix/packages` and verifies a clean consumer app against `Fenix.Desktop`. See [docs/packages.md](docs/packages.md).

---

## Platform Matrix

Fenix distinguishes between **validated** platforms (actually built and smoke-run on hardware) and **planned/unverified** targets. Full evidence lives in [docs/platforms.md](docs/platforms.md).

| Platform | Status | Window & Input | Renderer | Highlights |
|---|---|---|---|---|
| **Linux (X11)** | **Validated** | SDL3 | WebGPU (`wgpu`) | Primary desktop path; samples, Studio, and embedded PTY terminal validated |
| **Linux (Headless)** | **Validated** | `Fenix.Platform.Headless` | Headless / Offscreen | Drives 1,320+ Expecto unit, layout, interaction, and IDE tests |
| **Android (`arm64-v8a`)** | **Validated** | `Fenix.Platform.Android` (`SurfaceView` + `Choreographer`) | WebGPU Vulkan (`Fenix.Presentation.WebGPU.Android`) | Validated on Android 16 hardware: edge-to-edge `SafeArea`, touch slop & fling scrolling, scroll-aware hit testing, IME, and surface recreation |
| **Linux (Wayland)** | Experimental | SDL3 | WebGPU (`wgpu`) | Starts via SDL; native Wayland validation pending |
| **Windows / macOS** | CI-authored | SDL3 | WebGPU (`wgpu`) | Workflows authored in `.github/workflows/ci.yml`; hardware audit pending |
| **iOS** | Planned | `Fenix.Platform.iOS` | WebGPU Metal | Planned under P8.T7 |

---

## Architecture

```text
Fenix.Core                              Geometry, Color, Dim, Edges, logging, undo/redo

Fenix.Layout                            Pure F# flexbox engine (measure, arrange, cache)
Fenix.Render                            Backend-neutral ICanvas contract
Fenix.Platform                          IWindow, IApplicationHost, IDispatcher, IFrameScheduler, InputEvent

Fenix.Gpu                               Shared WebGPU device, surfaces, frames, resource tracking
Fenix.Render.WebGPU                     SDF UI renderer, FreeType glyph atlas, layers & effects
Fenix.Platform.Sdl                      SDL3 desktop backend
Fenix.Platform.Android                  Native Activity, SurfaceView, Choreographer, WindowInsets, IME
Fenix.Platform.Headless                 Deterministic test fakes

Fenix.Presentation                      IPresenter, FrameInfo
Fenix.Presentation.WebGPU.Sdl           SDL3 + WebGPU presenter (UI + optional 3D scene)
Fenix.Presentation.WebGPU.Android       ANativeWindow + WebGPU Vulkan presenter

Fenix.Dsl                               Element tree, Theme, Props, ToLayout, Paint, scroll-aware HitTest
Fenix.Controls                          TextInput, ScrollContainer, Slider, DataGrid, TreeView, CodeEditor, TerminalView, ...
Fenix.Elmish                            MVU runtime (Cmd, Sub, Focus, TouchScroll, Render.run / Render.attach)

Fenix.Designer                          Visual canvas, property inspector, DesignRuntime, F# code generator
Fenix.IDE                               Self-hosted Fenix Studio, FCS semantic tools, PTY terminal, CLI/JSON commands
Fenix.Ai                                BYOK provider plumbing and validated agent task loop
engine/                                 GPU-free engine core (sim, animation, culling) + shared-device WebGPU 3D renderer (shadows, HDR)
```

**Core boundary rules:**
- Lower layers never reference higher layers.
- `Fenix.Render` and `Fenix.Platform` are independent siblings; only `Fenix.Presentation.*` composes a platform window with a GPU renderer.
- Controls and Elmish applications never depend on SDL, Android, or WebGPU handles.

---

## Controls & Samples

**Controls (`Fenix.Controls`):** `TextInput`, `ScrollContainer`, `Button` (variants, toggle, icon-only), `Toggle`, `Checkbox`, `RadioButton`, `Slider`, `ComboBox`, `TabControl`, `DocumentTabs`, `ListView`, `TreeView`, `DataGrid`, `Card`, `Panel`, `Stat`, `Badge`, `Banner`, `EmptyState`, `Menu`, `ToolBar`, `Splitter`, `Dialog`, `LevelMeter`, `CodeEditor`, `DiffViewer`, `OutputPanel`, `SearchPanel`, and `TerminalView`.

| Sample | Platform | Highlights |
|---|---|---|
| `samples/Sample.HelloWorld` | Desktop | Minimal SDL3 + WebGPU window |
| `samples/Sample.Counter` | Desktop | Design-first counter (`DesignRuntime`), theme toggle, scenes |
| `samples/Sample.Counter.Android` | Android | Edge-to-edge Vulkan app with `SafeArea`, `TextInput` IME, and 40-item fling-scrollable list |
| `samples/Sample.TodoApp` | Desktop | `TextInput` editing, caret, selection, clipboard |
| `samples/Sample.TaskTracker` | Desktop | Full control showcase (`ComboBox`, `Slider`, `TabControl`, `ListView`, `Checkbox`) |
| `samples/Sample.Gallery` | Desktop | Control, vector icon, and theme catalog |
| `samples/Sample.Pulse` | Desktop | GPU & fleet telemetry console with Bezier charts, donut gauge, and live theming |
| `samples/Sample.AudioRack` | Desktop | 8-channel audio mixer, stereo VU meters, 40-band FFT, and 5-band parametric EQ |
| `samples/Sample.Http` | Desktop | Cancellable async `Cmd` work and dispatcher marshalling |
| `engine/samples/Sample.Scene3D` | Desktop | Shared-device 3D WebGPU scene composed with Fenix UI |

---

## Roadmap & Documentation

Fenix is in active alpha development. The toolkit core, desktop runtime, and Android head are functional and tested; Fenix Studio, the visual designer, and multi-platform packaging continue to mature alongside the toolkit.

| Document | Purpose |
|---|---|
| [ROADMAP.md](ROADMAP.md) | Master implementation plan, milestones, and commit gates |
| [roadmap/architecture.md](roadmap/architecture.md) | Normative layered architecture |
| [roadmap/decisions/architecture-decisions.md](roadmap/decisions/architecture-decisions.md) | Architecture Decision Records (ADR-0001 through ADR-0023) |
| [docs/platforms.md](docs/platforms.md) | Platform validation matrix and Android wireless debugging guide |
| [docs/terminal.md](docs/terminal.md) | Embedded VT/PTY terminal architecture |
| [AGENTS.md](AGENTS.md) | Coding conventions, testing rules, and AI workflow guide |
| [CONTRIBUTING.md](CONTRIBUTING.md) | Setup, formatting, and pull request guidelines |

---

## Contributing & License

Contributions are welcome. Before opening a PR:
- Keep public surfaces and product logic pure F# (see ADR-0021 for bounded OS helpers).
- Format with `fantomas` (`dotnet fantomas src/ tests/ samples/`) and ensure zero warnings (`TreatWarningsAsErrors=true`).
- Run Expecto suites via `dotnet run --project tests/<Suite>` — never `dotnet test`.
- Report security issues privately per [SECURITY.md](SECURITY.md).

Licensed under the **MIT License** — see [LICENSE](LICENSE) and [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
