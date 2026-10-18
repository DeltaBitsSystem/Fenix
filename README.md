# Fenix

**The F# Native Desktop GUI Toolkit (Alpha)**

> Fenix is an alpha GUI framework for building native desktop applications in pure F#. The current runnable path is Linux through Silk.NET and SkiaSharp.

[![.NET](https://img.shields.io/badge/.NET-10.0-512BD4?logo=dotnet)](global.json)
[![F#](https://img.shields.io/badge/F%23-10.1-378BBA?logo=fsharp)](Directory.Packages.props)
[![SkiaSharp](https://img.shields.io/badge/SkiaSharp-4.148-2C4F7C)](Directory.Packages.props)
[![License](https://img.shields.io/badge/license-MIT-green)](LICENSE)

---

## What is Fenix?

Fenix is an alpha, ground-up GUI framework for the F# ecosystem. It provides a flexbox layout engine, SkiaSharp rendering, an Elmish-style MVU runtime, a DSL, and a control library.

The visual designer and Fenix Studio are working prototypes, not production tooling. The Linux Silk.NET window backend and SkiaSharp renderer are implemented. Additional native platform backends and a database/persistence layer are not implemented.

The stack is **100% F#** -- no C#, JavaScript, or CSS in the source tree. APIs and behavior may still change during alpha.

---

## Quick Start

```bash
# Prerequisites: .NET 10 SDK
# Run these commands from the repository root

# Build everything
dotnet build Fenix.slnx -c Debug

# Run a sample
dotnet run --project samples/Sample.Counter

# Run the Fenix Studio prototype
dotnet run --project src/Fenix.IDE

# Run tests (Expecto -- use dotnet run, NOT dotnet test)
dotnet run --project tests/Fenix.Layout.Tests
dotnet run --project tests/Fenix.Controls.Tests
dotnet run --project tests/Fenix.Core.Tests
dotnet run --project tests/Fenix.Dsl.Tests
dotnet run --project tests/Fenix.Elmish.Tests
dotnet run --project tests/Fenix.Designer.Tests

# Filter tests
dotnet run --project tests/Fenix.Layout.Tests -- --filter "flexbox wrap"

# Restore the repository tool and format code
dotnet tool restore
dotnet fantomas src/ tests/ samples/
```

### Minimal GUI

```fsharp
open Fenix.Core
open Fenix.Dsl
open Fenix.Dsl.Leaves
open Fenix.Dsl.Props
open Fenix.Elmish
open Fenix.Platform.Silk
open Fenix.Render

type Msg =
    | Increment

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
    let host = WindowFactory.createWindow "Fenix" 420 240
    Render.run host (Color.rgb 30uy 41uy 59uy) ExtendedTheme.Default (fun _ -> None) view program
    0
```

`vstack` and `hstack` take a `Prop list` followed by an `Element list`; leaves such as `text` and `button` take their own `Prop list`. The sample uses the current `Program.mkProgram`, `Render.run`, and `WindowFactory.createWindow` APIs.

## Public Surface (Alpha)

The currently supported public surface is deliberately small:

- `Fenix.Core` value types and layout primitives such as `Size`, `Rect`, `Color`, `Dim`, `Edges`, and `LayoutProps`.
- `Fenix.Layout` combinators and `LayoutCompute.compute` for measure/arrange layout.
- `Fenix.Dsl` elements, `Prop`, `vstack`, `hstack`, leaves, and composable props.
- `Fenix.Elmish` `Cmd`, `Program.mkProgram`, `Program.step`, and `Render.run`.
- `Fenix.Render` and `Fenix.Platform` interfaces, plus the Linux `Fenix.Platform.Silk.WindowFactory.createWindow` entry point.
- `Fenix.Controls` control modules and their current `create` functions.

This is the surface used by the samples and tests. Designer/IDE internals, F# project tooling, future backends, and persistence are not stable APIs.

---

## Architecture

```
Fenix.Core
|-- Fenix.Layout
|-- Fenix.Render
|   `-- Fenix.Render.Skia
`-- Fenix.Platform
    `-- Fenix.Platform.Silk

Fenix.Dsl (Core, Layout, Render, Platform)
|-- Fenix.Controls
|   `-- Fenix.Elmish
`-- Fenix.Designer
    `-- Fenix.IDE
```

**Dependency rule**: Each project depends only on lower-level abstractions or sibling libraries required by its implementation. `Fenix.Controls` never references `SkiaSharp` or `Silk.NET` directly. The graph is not a single chain: `Fenix.Layout` depends on `Fenix.Core`, while the DSL, controls, designer, and IDE add their respective higher-level dependencies.

**Cross-platform design**: The `Platform/Fenix.Platform` and `Rendering/Fenix.Render` layers define pure interfaces. Backend projects (`Fenix.Platform.Silk`, `Fenix.Render.Skia`) implement them. Adding a new platform means implementing `IWindowHost` and `ICanvas` -- no framework code changes needed.

---

## Features

### Framework (libraries)

- **Pure F#** -- Zero C#, zero JavaScript. The entire stack is written in and for F#.
- **Backend abstractions** -- Render through `ICanvas`/`ISurface`, window through `IWindowHost`. The implemented desktop path is Linux; Windows, macOS, and other native backends are not implemented.
- **Elmish (MVU) Architecture** -- Immutable models, pure update functions, declarative views. Predictable state management at any scale.
- **Custom Flexbox Layout** -- A purpose-built layout engine that mirrors CSS Flexbox. No Yoga, no Taffy -- pure F# with 129 passing tests.
- **SkiaSharp Rendering** -- High-quality 2D graphics with gradients, shadows, rounded rectangles, image rendering, font caching, and paint pooling.
- **Composable DSL** -- Build UIs with `vstack`, `hstack`, `text`, `button`, `textInput`, and composable props.
- **Rich Control Library** -- TextInput, Checkbox, RadioButton, Slider, ComboBox, TabControl, Menu, TreeView, ListView, DataGrid, Dialog, ScrollContainer, CodeEditor.
- **Code Editor Widget** -- Built-in editor with F# tokenizer (keywords, strings, comments, numbers, types), line numbers, and gutter.
- **Layered Architecture** -- Core types, rendering/platform abstractions, layout, DSL, controls, designer, and IDE are separate projects with explicit references.

### Visual Designer (prototype)

- **Drag-and-drop canvas** -- Visually compose UIs from a toolbox palette.
- **Property inspector** -- Edit component properties in real time.
- **Component tree** -- Navigate the widget hierarchy.
- **F# code generation** -- Export supported controls as a separate F# view module; save and reopen versioned JSON designs without overwriting application logic.
- **Toolbox palette** -- Categorized controls (containers, standard, data views).

### Fenix Studio (IDE prototype)

- **Dual workspace** -- Switch between Designer View, Code View, and Split View.
- **Integrated code editor** -- Full F# syntax highlighting powered by FSharp.Compiler.Service.
- **Live preview** -- See changes instantly as you design or code.
- **Project management** -- Open, save, and export F# projects.
- **Menu bar, toolbar, sidebar panels** -- Traditional IDE chrome built in F#.
- **Headless designer commands** -- Validate, inspect, edit, and export designs with JSON responses for scripts and AI agents. See [IDE hardening](roadmap/ide-hardening.md) for usage and current limitations.

### Not Implemented

- Additional native platform backends beyond the Linux Silk.NET/SkiaSharp path.
- Database or persistence infrastructure.
- Production-ready designer, IDE, and F# project tooling.

---

## Project Structure

```
Fenix.slnx
+-- src/
|   +-- Fenix.Core/              Primitive types (Point, Rect, Color, Theme)
|   +-- Fenix.Layout/            Flexbox layout engine (129 tests)
|   +-- Fenix.Dsl/               Composable UI DSL (Element, Prop, builders)
|   +-- Fenix.Elmish/            Elm architecture runtime (Cmd, Program, Render)
|   +-- Fenix.Controls/          Widget library
|   +-- Fenix.Designer/          Visual GUI designer prototype
|   +-- Fenix.IDE/               Fenix Studio prototype
|   +-- Rendering/
|   |   +-- Fenix.Render/        Rendering abstractions (ICanvas, ISurface)
|   |   +-- Fenix.Render.Skia/   SkiaSharp implementation
|   +-- Platform/
|       +-- Fenix.Platform/      Windowing abstraction (IWindowHost)
|       +-- Fenix.Platform.Silk/ Silk.NET windowing implementation
+-- samples/
|   +-- Sample.HelloWorld/       Minimal window rendering
|   +-- Sample.Counter/          Elmish counter with gradients and shadows
|   +-- Sample.TodoApp/          Todo list with TextInput
|   +-- Sample.Dashboard/        Layout-only dashboard structure
|   +-- Sample.TaskTracker/      Full controls demo
+-- tests/
|   +-- Fenix.Core.Tests/
|   +-- Fenix.Layout.Tests/      129 layout tests
|   +-- Fenix.Dsl.Tests/
|   +-- Fenix.Elmish.Tests/
|   +-- Fenix.Controls.Tests/
|   +-- Fenix.Designer.Tests/
+-- benchmarks/
    +-- Fenix.Benchmarks/
```

---

## Samples

| Sample | Description |
|---|---|
| `Sample.HelloWorld` | Minimal window with SkiaSharp rendering |
| `Sample.Counter` | Elmish counter -- click handling, gradients, shadows, theme toggle |
| `Sample.TodoApp` | Todo list with keyboard-driven TextInput |
| `Sample.Dashboard` | Layout-only dashboard (console-driven) |
| `Sample.TaskTracker` | Full controls demo -- TextInput, Checkbox, gradients |

Run any sample with:

```bash
dotnet run --project samples/Sample.Counter
```

---

## Roadmap

The roadmap documents planned work; it is not a claim that those features are production-ready. The current focus is stabilization of the alpha framework.

| Phase | Description | Status |
|---|---|---|
| Framework alpha | Core, layout, DSL, Elmish, controls, Linux desktop path | Available for experimentation |
| Designer | Canvas, inspector, toolbox, and code generation | Prototype |
| Fenix Studio | IDE shell, editor, project operations | Prototype |
| Additional backends | Windows, macOS, and other native backends | Not implemented |
| Persistence | Database or application data layer | Not implemented |
| Production hardening | Broader validation, packaging, and API stabilization | Planned |

---

## Contributing

See [AGENTS.md](AGENTS.md) for development conventions, code style, testing workflow, and AI-assisted contribution guidelines.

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

Fenix is in active development. The GUI framework is alpha-quality, while the visual designer and IDE are functional prototypes. There is no database or persistence layer yet.

**License**: MIT
