# Fenix Product Vision

> Status: living document. Last updated: 2026-12-21.

Fenix is a native UI toolkit and 3D engine for F#. The same F# model, layout and
renderer serve desktop and Android applications, and 3D scenes draw into the same
frame as the UI.

This document defines what Fenix is, what it deliberately is not, and the
principles that settle disagreements during implementation. The implementation
plan is [ROADMAP.md](../ROADMAP.md); detailed phases live in [plan/](plan/).

---

## Why Fenix exists

F# has a productive, safe language and a mature .NET ecosystem, but the desktop
story is fragmented:

- GUI options are C#-first (WPF, WinForms, Avalonia, Uno). F# works through
  adapters, not through its idioms.
- Combining a real UI with a real 3D scene usually means two stacks, two
  renderers and a bridge between them.

Fenix removes that fragmentation: one toolkit and one engine, F#-native, on
plain F# source and plain .NET projects.

## Product pillars

### 1. F#-native

All first-party source is F#. The API surface speaks F#: records, discriminated
unions, immutable updates, `Prop = Element -> Element` composition, Elmish MVU.
No XAML, CSS, JavaScript or C# in first-party source.

Third-party .NET dependencies are allowed, but only behind F#-facing
abstractions, and only in backend projects that implement framework interfaces
(WebGPU, FreeType, SDL, database drivers, HTTP libraries).

### 2. One frame for UI and 3D

Interface, vector drawing, text and 3D scenes share one GPU device, one command
encoder and one submission. A game HUD and a desktop form use the same controls.

### 3. No lock-in

Applications built with Fenix are ordinary F#/.NET projects: `.fsproj`, NuGet,
`dotnet` CLI. Views are F# code the author owns: no design files, no generated
code and no required editor.

### 4. Curated ecosystem, not a reinvented one

Fenix integrates the standard .NET ecosystem instead of replacing it:

| Need | Use | Do not build |
|---|---|---|
| Packages | NuGet | a new package manager |
| Build | MSBuild / `dotnet` | a new build system |
| Drawing | WebGPU (wgpu-native) with FreeType text | a new rasterizer |
| Windows/input | SDL3 | a new window system |
| Data | SQLite, PostgreSQL, SQL Server drivers | a new database |
| Web | Giraffe, Falco, Saturn, ASP.NET Core | a new web server |
| Testing | Expecto | a new test framework |
| JSON | System.Text.Json (+ FSharp.SystemTextJson) | a new serializer |

Fenix owns exactly two things: the GUI framework and the 2D/3D engine.
The engine is not a separate product with its own UI stack: it shares Fenix's
GPU device, frame, text and tools.

## Engine direction

Fenix treats 2D and 3D as one rendering problem. UI, sprites, meshes and future
scene tools draw into the same `GpuContext`, the same command encoder and the
same submission. The engine lives in `engine/` and depends on Fenix rather than
forking it: engine core owns the scene model and is GPU-free, and the WebGPU
renderer implements `ISceneRenderer`.
Scenes are pure functions of time, which keeps simulation deterministic and
makes every frame reproducible headlessly.

The long-term ambition is high fidelity, high scale and strong tools at the same
time, not a toy renderer. The implementation order stays simple-first: one
obvious way to do each thing, with no ceiling that would block later fidelity,
scale or tooling.

## Product surfaces

| Surface | What it is | Primary users |
|---|---|---|
| Fenix Framework | Flexbox layout, WebGPU rendering, Elmish MVU runtime, DSL, controls | App developers |
| Fenix Engine | Unified 2D/3D scene model, WebGPU renderer, assets, simulation and animation building blocks | Game and app developers |

## Non-goals

- A new general-purpose language. Fenix is an F# toolkit, not a language.
- A new package manager, build system, web framework or database.
- A visual designer, an IDE, an AI layer or a terminal. They were built as
  prototypes and removed (ADR-0026); editors and agents that already exist work
  on Fenix apps because those are ordinary F# projects.
- A hosted service. Fenix is local-first.
- Telemetry. Fenix apps send nothing unless their author writes it.

## Long horizon

| Stage | Meaning |
|---|---|
| Alpha (current) | Framework core works on Linux through SDL/WebGPU; 3D scenes compose with the Fenix UI in one frame; Android runs on hardware |
| Beta | Framework and engine usable end to end for real apps and games; public packages |
| 1.0 | Stable APIs, validated desktop platforms in CI, documented, packaged |
| 2.0 | Additional platforms (macOS depth, iOS), ecosystem depth, accessibility |

Success is measured by outcomes: time to first working window for a new
developer, test coverage, layout/render performance budgets, how few workarounds
FootballEngine carries, and the number of F# applications built with Fenix
outside the repo.

## Decision principles

1. **Project portability wins.** Any feature that would make a Fenix app
   unbuildable without Fenix must be reconsidered.
2. **Determinism over convenience.** Same input, same output, same frame. Tests
   and captures depend on it.
3. **The core stays small.** Capability enters through interfaces. No new
   project unless no existing project can own the responsibility.
4. **Tests are the contract.** A feature without an acceptance test does not
   exist.
5. **Docs describe reality.** Update documentation in the same change that
   changes behavior. A stale doc is a bug.
6. **Simple first.** Simplicity is already hard; complexity must pay rent. Prefer
   the smallest design a newcomer can read in one sitting over a clever one.
7. **Spend rigor where it matters.** Safety, data integrity and hot paths get
   tests, bounds and benchmarks. Everything else ships once it works and is
   simple; iterate instead of polishing.
8. **Real apps drive the toolkit.** When FootballEngine needs something generic
   that the toolkit lacks, the toolkit gains it first, with a test, and the game
   deletes its workaround.
9. **The goal is productive, safe F# every day.** A feature earns its place if
    it makes building real F# apps faster or safer.
