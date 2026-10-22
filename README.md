# Fenix

**The F# Native Desktop GUI Toolkit (Alpha)**

> Fenix is an alpha GUI framework for building native desktop applications in pure F#. The current runnable path is Linux through SDL3 and SkiaSharp.

[![.NET](https://img.shields.io/badge/.NET-10.0-512BD4?logo=dotnet)](global.json)
[![F#](https://img.shields.io/badge/F%23-10.1-378BBA?logo=fsharp)](Directory.Packages.props)
[![SkiaSharp](https://img.shields.io/badge/SkiaSharp-4.148-2C4F7C)](Directory.Packages.props)
[![License](https://img.shields.io/badge/license-MIT-green)](LICENSE)

---

## What is Fenix?

Fenix is an alpha, ground-up GUI framework for the F# ecosystem. It provides a flexbox layout engine, SkiaSharp rendering, an Elmish-style MVU runtime, a DSL, and a control library.

The visual designer and Fenix Studio are working prototypes, not production tooling. The Linux SDL3 window backend and SkiaSharp renderer are implemented. Additional native platform backends and a database/persistence layer are not implemented.

The stack is **100% F#** -- no C#, JavaScript, or CSS in the source tree. APIs and behavior may still change during alpha.

---

## Quick Start

```bash
# Prerequisite: .NET SDK 10.0.300 or a later 10.0.x (pinned by global.json)

# Run these commands from the repository root

# Restore tools (fantomas) and build the root solution
dotnet tool restore
dotnet build Fenix.slnx -c Debug

# Run the reference sample
dotnet run --project samples/Sample.Counter

# Run Fenix Studio
dotnet run --project src/Fenix.IDE

# Run tests (Expecto console apps -- use dotnet run, NEVER dotnet test)
dotnet run --project tests/Fenix.Core.Tests
dotnet run --project tests/Fenix.Layout.Tests
dotnet run --project tests/Fenix.Dsl.Tests
dotnet run --project tests/Fenix.Controls.Tests
dotnet run --project tests/Fenix.Elmish.Tests
dotnet run --project tests/Fenix.Designer.Tests
dotnet run --project tests/Fenix.IDE.Tests

# Filter tests (Expecto arguments)
dotnet run --project tests/Fenix.Layout.Tests -- --filter "Align.Stretch"

# Format code
dotnet fantomas src/ tests/ samples/

# Run every gate in order (format check, build, all 7 suites, smoke runs)
scripts/gates.sh
```

### Minimal Elmish App

```fsharp
open Fenix.Core
open Fenix.Platform
open Fenix.Dsl
open Fenix.Dsl.Leaves
open Fenix.Dsl.Props
open Fenix.Elmish
open Fenix.Platform.Sdl
open Fenix.Presentation.Skia.Sdl

type Msg = Increment

let init () = 0, Cmd.none

let update msg model =
    match msg with
    | Increment -> model + 1, Cmd.none

let view model dispatch =
    vstack [ gap 16f; padding 24f ] [
        text (sprintf "Count: %d" model) []
        button "Increment" [ onClick (fun () -> dispatch Increment) ]
    ]

[<EntryPoint>]
let main _ =
    let program = Program.mkProgram init update view
    use application = new SdlApplicationHost()
    let host = (application :> IApplicationHost).CreateWindow("Fenix", { Width = 420f; Height = 240f })
    use presenter = new SkiaSdlPresenter(host)
    Render.run host presenter (Color.rgb 30uy 41uy 59uy) ExtendedTheme.Default (fun _ -> None) view program
    0
```

`vstack` and `hstack` take a `Prop list` followed by an `Element list`; leaves such as `text` and `button` take their own `Prop list`. `Render.run` wires a window, a presenter, an input mapper, and the Elmish program into the frame loop. The window is created through the `IApplicationHost` interface, which is why the example casts the application host before calling `CreateWindow`.

`samples/Sample.Counter/Program.fs` is the reference v2 sample: it shows input mapping with `mapInputToMsg`, a theme toggle, and a wider set of DSL props.

## Public Surface (Alpha)

The currently supported public surface is deliberately small:

- `Fenix.Core` value types such as `Size`, `Rect`, `Color`, `Dim`, `Edges`, and `Point`.
- `Fenix.Layout` combinators and `LayoutCompute.compute` for measure/arrange layout.
- `Fenix.Dsl` elements, `Prop`, `vstack`, `hstack`, leaves, `ExtendedTheme`, and composable props.
- `Fenix.Elmish` `Cmd`, `Program.mkProgram`, `Program.step`, and `Render.run`.
- `Fenix.Render` (`ICanvas`) and `Fenix.Platform` (`IWindow`, `IApplicationHost`, `IFrameScheduler`, `IDispatcher`, `InputEvent`) contracts.
- `Fenix.Presentation` (`IPresenter`, `FrameInfo`) and the Linux `Fenix.Platform.Sdl.SdlApplicationHost` plus `Fenix.Presentation.Skia.Sdl.SkiaSdlPresenter` entry points.
- `Fenix.Controls` control modules and their current `create` functions.

This is the surface used by the samples and tests. Designer/IDE internals, F# project tooling, future backends, and persistence are not stable APIs.

---

## Architecture

```
Fenix.Core                          primitives, geometry, theming

Fenix.Layout                        flexbox measure and arrange
Fenix.Render                        rendering contracts (ICanvas)
Fenix.Platform                      windowing, input, dispatch, frame scheduling

Fenix.Render.Skia                   SkiaSharp backend for Fenix.Render
Fenix.Platform.Sdl                  SDL3 backend for Fenix.Platform
Fenix.Platform.Headless             headless fakes used by tests
Fenix.Presentation                  composes a platform window with a render canvas
Fenix.Presentation.Skia.Sdl         the only project bridging platform and renderer

Fenix.Dsl                           Element tree, props, paint, hit test
Fenix.Controls                      widget library
Fenix.Elmish                        MVU runtime (Cmd, Program, Render.run)

Fenix.Designer                      visual designer
Fenix.IDE                           Fenix Studio
```

**Dependency rule**: A lower layer never references a higher one, and `Fenix.Render` and `Fenix.Platform` are independent siblings that must not reference each other. `Fenix.Presentation` is the only abstraction allowed to compose a platform window with a render canvas, and `Fenix.Presentation.Skia.Sdl` is the only project that references both a platform backend and a renderer backend. Backend implementations only implement interfaces from their abstraction layer, so `Fenix.Controls` never references SkiaSharp or SDL directly.

**Cross-platform design**: `Fenix.Render` and `Fenix.Platform` define pure interfaces -- `ICanvas` on the rendering side and `IWindow`/`IApplicationHost`/`IFrameScheduler`/`IDispatcher` on the platform side -- while `IPresenter` in `Fenix.Presentation` connects a window to a canvas. Backends implement these contracts: `Fenix.Render.Skia`, `Fenix.Platform.Sdl`, and the `Fenix.Platform.Headless` fakes used by tests. Adding a new platform means implementing the `Fenix.Platform` contracts and providing a presenter; no framework code changes are needed.

---

## Features

### Framework (libraries)

- **Pure F#** -- Zero C#, zero JavaScript. The entire stack is written in and for F#.
- **Backend abstractions** -- Rendering goes through `ICanvas`; windowing, input, dispatch, and frame scheduling go through `Fenix.Platform` contracts; `IPresenter` connects the two. The implemented desktop path is Linux (SDL3 + SkiaSharp); Windows, macOS, and mobile backends are not implemented.
- **Elmish (MVU) Architecture** -- Immutable models, pure update functions, declarative views. Predictable state management at any scale.
- **Custom Flexbox Layout** -- A purpose-built layout engine that mirrors CSS Flexbox. No Yoga, no Taffy -- a pure F# engine with its own Expecto suite (`Fenix.Layout.Tests`).
- **SkiaSharp Rendering** -- High-quality 2D graphics with gradients, shadows, rounded rectangles, image rendering, font caching, and paint pooling.
- **Composable DSL** -- Build UIs with `vstack`, `hstack`, `text`, `button`, `textInput`, and composable props.
- **Rich Control Library** -- TextInput, Checkbox, RadioButton, Slider, ComboBox, TabControl, Menu, TreeView, ListView, DataGrid, Dialog, ScrollContainer, CodeEditor, and more.
- **Code Editor Widget** -- Built-in editor with an F# tokenizer (keywords, strings, comments, numbers, types), syntax highlighting, line numbers, and gutter.
- **Layered Architecture** -- Core types; layout, render, and platform as sibling layers; presentation composition; DSL, controls, and Elmish above; designer and IDE on top -- separate projects with explicit references.

### Visual Designer (prototype)

- **Drag-and-drop canvas** -- Visually compose UIs from a toolbox palette.
- **Property inspector** -- Edit component properties in real time.
- **Component tree** -- Navigate the widget hierarchy.
- **F# code generation** -- Export supported controls as a separate F# view module; save and reopen versioned JSON designs without overwriting application logic.
- **Toolbox palette** -- Categorized controls (containers, standard, data views).

### Fenix Studio (IDE prototype)

- **Three-view workspace** -- Switch between Designer View, Code View, and Split View.
- **Integrated code editor** -- F# syntax highlighting with a built-in tokenizer, line numbers, and gutter.
- **Live preview** -- Designer canvas and code view render side by side in Split View.
- **Project management** -- Open, save, and export F# projects.
- **Menu bar, toolbar, sidebar panels** -- Traditional IDE chrome built in F#.
- **Headless designer commands** -- Validate, inspect, edit, and export designs with JSON responses for scripts and AI agents (`src/Fenix.IDE/DesignCli.fs`). Current limitations and planned work are tracked in [ROADMAP.md](ROADMAP.md).

### Not Implemented

- Additional native platform backends beyond the Linux SDL3/SkiaSharp path (Windows, macOS, mobile).
- FSharp.Compiler.Service-powered editor features such as diagnostics and IntelliSense (the editor currently highlights with a built-in tokenizer).
- Database or persistence infrastructure.
- Production-ready designer, IDE, and F# project tooling.

---

## Project Structure

```
Fenix.slnx
+-- src/
|   +-- Fenix.Core/                    Primitive types (Point, Rect, Color, Theme)
|   +-- Fenix.Layout/                  Flexbox layout engine
|   +-- Fenix.Dsl/                     Composable UI DSL (Element, Prop, builders)
|   +-- Fenix.Elmish/                  MVU runtime (Cmd, Program, Render)
|   +-- Fenix.Controls/                Widget library
|   +-- Fenix.Designer/                Visual GUI designer prototype
|   +-- Fenix.IDE/                     Fenix Studio prototype
|   +-- Rendering/
|   |   +-- Fenix.Render/              Rendering abstractions (ICanvas)
|   |   +-- Fenix.Render.Skia/         SkiaSharp implementation
|   +-- Platform/
|   |   +-- Fenix.Platform/            Platform contracts (IWindow, IApplicationHost)
|   |   +-- Fenix.Platform.Sdl/        SDL3 implementation
|   |   +-- Fenix.Platform.Headless/   Headless fakes for tests
|   +-- Presentation/
|       +-- Fenix.Presentation/        IPresenter, FrameInfo
|       +-- Fenix.Presentation.Skia.Sdl/  Skia-over-SDL presenter
+-- samples/
|   +-- Sample.HelloWorld/             Minimal window
|   +-- Sample.Counter/                Reference v2 sample (SDL + Skia + Elmish)
|   +-- Sample.TodoApp/                Todo list with TextInput
|   +-- Sample.Dashboard/              Layout-engine demo (console output)
|   +-- Sample.TaskTracker/            Full controls demo
+-- tests/
|   +-- Fenix.Core.Tests/
|   +-- Fenix.Layout.Tests/
|   +-- Fenix.Dsl.Tests/
|   +-- Fenix.Elmish.Tests/
|   +-- Fenix.Controls.Tests/
|   +-- Fenix.Designer.Tests/
|   +-- Fenix.IDE.Tests/
+-- benchmarks/
    +-- Fenix.Benchmarks/
```

---

## Samples

| Sample | Description |
|---|---|
| `Sample.HelloWorld` | Minimal window on the SDL3/Skia path |
| `Sample.Counter` | Reference sample -- Elmish counter with gradients, shadows, and a theme toggle |
| `Sample.TodoApp` | Todo list on the real TextInput -- caret, selection, clipboard and Enter to add |
| `Sample.Dashboard` | Layout-engine demo -- computes a dashboard layout and prints it (console output, no window) |
| `Sample.TaskTracker` | Interactive controls showcase -- TextInput, ComboBox, Slider, TabControl, ListView and Checkbox rows |
| `Sample.Http` | Async HTTP fetch -- cancellable `Cmd` work, dispatcher delivery and a Stop button |

See [docs/samples.md](docs/samples.md) for screenshots, what each sample demonstrates, and the exact run commands.

Run any sample with:

```bash
dotnet run --project samples/Sample.Counter
dotnet run --project samples/Sample.TodoApp
dotnet run --project samples/Sample.TaskTracker
dotnet run --project samples/Sample.Http
```

On Wayland sessions, prefix SDL samples with `SDL_VIDEODRIVER=x11` until the
native Wayland backend lands.

---

## Roadmap

The authoritative plan is [ROADMAP.md](ROADMAP.md): milestones, gates, and the phase index. Task-level plans live under [roadmap/plan/](roadmap/plan/), and [roadmap/README.md](roadmap/README.md) indexes the normative references. Historical documents such as `roadmap/phases/` and `roadmap/ide-hardening.md` are superseded and kept for context only.

The roadmap documents planned work; it is not a claim that those features are production-ready. The current focus is stabilization of the alpha framework.

| Area | Description | Status |
|---|---|---|
| Framework | Core, layout, DSL, Elmish, controls, Linux SDL3 + SkiaSharp desktop path | Alpha, available for experimentation |
| Designer | Canvas, property inspector, toolbox, F# code generation | Prototype |
| Fenix Studio | IDE shell, editor, project operations, headless commands | Prototype |
| Additional backends | Windows, macOS, and other native backends | Not implemented |
| Persistence | Database or application data layer | Not implemented |
| Production hardening | Packaging, CI matrix, performance budgets, API stabilization | Planned |

---

## Contributing

See [CONTRIBUTING.md](CONTRIBUTING.md) for setup, testing, and pull request conventions, and [AGENTS.md](AGENTS.md) for development conventions, code style, testing workflow, and AI-assisted contribution guidelines. Report vulnerabilities privately through [SECURITY.md](SECURITY.md); never open a public security issue.

Key points:

- **100% F#** -- no C#, no JavaScript, no CSS
- **No comments** in code unless logic is genuinely non-obvious
- **No emojis** in code
- **Expecto** for all tests -- run with `dotnet run --project`, never `dotnet test`
- **TreatWarningsAsErrors** is enabled -- fix all warnings before committing
- Run `dotnet fantomas` on changed files before committing

---

## Why Fenix?

| Alternative | Limitation | Fenix Advantage |
|---|---|---|
| **Avalonia F#** | C#-first API; no visual designer for F#; complex binding system | F#-native DSL and native rendering path |
| **Electron / WebView** | 100+ MB overhead; not native; JavaScript dependency | Native rendering, pure F#, minimal footprint |
| **WinForms / WPF** | Windows-only; legacy; C#-centric tooling | Cross-platform, modern architecture, F#-first |
| **Web (Blazor)** | Browser sandbox; not native; CSS complexity | Native window, no browser, no CSS |
| **GTK# / Qyoto** | Binding wrappers; limited F# support; no visual designer | Purpose-built for F#; designer prototype included |

Fenix is **F#-native from the ground up**. The immutable MVU model, functional DSL, and interface boundaries are available for experimentation; the designer and IDE remain prototypes, and additional platform backends are future work.

---

## Status & License

Fenix is in active development. The GUI framework is alpha-quality, while the visual designer and IDE are functional prototypes. There is no database or persistence layer yet. Current focus and next steps are tracked in [ROADMAP.md](ROADMAP.md). Validated and unverified platforms are listed in [docs/platforms.md](docs/platforms.md).

**License**: MIT -- see [LICENSE](LICENSE).
