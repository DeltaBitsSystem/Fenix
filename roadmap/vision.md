# Fenix Product Vision

> Status: living document. Last updated: 2026-10-30.

Fenix is a native desktop toolkit and integrated environment for F#, built so that
human developers and AI agents are equal first-class users of the same project,
the same operations and the same guarantees.

This document defines what Fenix is, what it deliberately is not, and the
principles that settle disagreements during implementation. The implementation
plan is [ROADMAP.md](../ROADMAP.md); detailed phases live in [plan/](plan/).

---

## Why Fenix exists

F# has a productive, safe language and a mature .NET ecosystem, but the desktop
story is fragmented:

- GUI options are C#-first (WPF, WinForms, Avalonia, Uno). F# works through
  adapters, not through its idioms.
- No current F# toolkit ships a visual designer whose primary workflow is F#
  code you can read and own.
- AI tooling lives outside the editor. Agents compensate for tools that were
  never designed for them.
- A working toolchain is assembled from unrelated applications with different
  models of the same project.

Fenix removes that fragmentation for the desktop-application scenario: one
toolkit, one designer, one IDE, one agent layer, all F#-native, all operating on
plain F# source and plain .NET projects.

## Product pillars

### 1. F#-native

All first-party source is F#. The API surface speaks F#: records, discriminated
unions, immutable updates, `Prop = Element -> Element` composition, Elmish MVU.
No XAML, CSS, JavaScript or C# in first-party source.

Third-party .NET dependencies are allowed, but only behind F#-facing
abstractions, and only in backend projects that implement framework interfaces
(WebGPU, FreeType, SDL, FSharp.Compiler.Service, database drivers, HTTP libraries).

### 2. Human and AI parity: the dual-interface principle

Every capability is reachable in two ways:

- a GUI interaction for humans;
- a deterministic machine interface for agents: CLI commands, JSON in/out,
  stable exit codes, no hidden state.

Both paths call the same validated operations. Neither is a second-class path.
Agent actions are inspectable, reviewable and reversible exactly like human
actions. A feature that exists only in the GUI, or only in scripts, is
unfinished by definition.

### 3. Provider-neutral BYOK

The AI layer never bundles or resells model billing. Users bring:

- API keys for any provider, including any OpenAI-compatible endpoint;
- local models (Ollama, llama.cpp server, vLLM, and similar);
- subscription allowances where the provider officially supports third-party
  apps, starting with OpenAI's Sign in with ChatGPT plan usage, available to
  open-source, locally hosted apps (targeted by P5.T17).

Keys and tokens are stored in the OS credential store, never in project files.
Context, permissions, transcripts and cost visibility stay under the user's
control. Local-only workflows must remain fully supported.

Consumer subscriptions are not API credentials. They are supported only through
the provider's own official integration path (for example, Sign in with
ChatGPT plan usage, or a first-party CLI driven as an external agent in
P5.T16). The roadmap must not depend on undocumented token reuse.

### 4. No lock-in

Applications built with Fenix are ordinary F#/.NET projects: `.fsproj`, NuGet,
`dotnet` CLI. UI designs are versioned JSON documents plus generated F# that can
be read, diffed, regenerated and edited. Generated code is never the only copy
of user intent. Removing Fenix from a project must leave a buildable app.

### 5. Curated ecosystem, not a reinvented one

Fenix integrates the standard .NET ecosystem instead of replacing it:

| Need | Use | Do not build |
|---|---|---|
| Packages | NuGet | a new package manager |
| Build | MSBuild / `dotnet` | a new build system |
| Compilation | FSharp.Compiler.Service | a new compiler |
| Drawing | WebGPU (wgpu-native) with FreeType text | a new rasterizer |
| Windows/input | SDL3 | a new window system |
| Data | SQLite, PostgreSQL, SQL Server drivers | a new database |
| Web | Giraffe, Falco, Saturn, ASP.NET Core | a new web server |
| Testing | Expecto | a new test framework |
| JSON | System.Text.Json (+ FSharp.SystemTextJson) | a new serializer |

Fenix owns exactly six things: the GUI framework, the 2D/3D engine, the visual
designer, the IDE, the AI layer, and the machine interface that unifies them.
The engine is not a separate product with its own UI stack: it shares Fenix's
GPU device, frame, text and tools.

## Engine direction

Fenix treats 2D and 3D as one rendering problem. UI, sprites, meshes and future
scene tools draw into the same `GpuContext`, the same command encoder and the
same submission. The engine lives in `engine/` and depends on Fenix rather than
forking it: engine core owns the scene model and is GPU-free, the WebGPU
renderer implements `ISceneRenderer`, and the editor is a Fenix application.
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
| Fenix Engine | Unified 2D/3D scene model, WebGPU renderer, assets and tools, editor built with Fenix | Game and app developers |
| Fenix Designer | Visual composition producing versioned JSON + F# code | Humans and agents |
| Fenix Studio | F# IDE: editor, projects, build/run, diagnostics | Humans |
| Fenix AI | BYOK agent layer operating the same project through the same commands | Humans and agents |
| Fenix CLI | The machine interface: every IDE/designer operation as a command | Agents, scripts, CI |

## Non-goals

- A new general-purpose language. Fenix is an F# toolkit, not a language.
- A new package manager, build system, web framework or database.
- A general-purpose editor for every language; Fenix is F#-first, with plain
  text handling for other files.
- A cloud IDE or hosted service. Fenix is local-first.
- Bundling, reselling or proxying AI subscriptions.
- Telemetry by default. The IDE must work fully offline.

## Long horizon

| Stage | Meaning |
|---|---|
| Alpha (current) | Framework core works on Linux through SDL/WebGPU; a first 3D scene composes with the Fenix UI in one frame; designer and studio are prototypes |
| Beta | Framework, designer, studio and agent layer usable end to end for real desktop apps; public packages |
| 1.0 | Stable APIs, validated desktop platforms in CI, documented, packaged |
| 2.0 | Additional platforms (macOS depth, mobile heads), ecosystem depth, accessibility |

Success is measured by outcomes: time to first working window for a new
developer, share of IDE operations available headlessly, agent task success
rate on the evaluation suite, test coverage, layout/render performance budgets,
and the number of F# desktop applications built with Fenix outside the repo.

## Decision principles

1. **Project portability wins.** Any feature that would make a Fenix app
   unbuildable without Fenix must be reconsidered.
2. **Determinism over convenience.** Same input, same output, same JSON. Agents
   and tests depend on it.
3. **Small validated operations over big gestures.** Designer and agent actions
   are transactions; one gesture is one undo step.
4. **The core stays small.** Capability enters through interfaces. No new
   project unless no existing project can own the responsibility.
5. **Tests are the contract.** A feature without an acceptance test does not
   exist for agents.
6. **Docs describe reality.** Update documentation in the same change that
   changes behavior. A stale doc is a bug.
7. **Simple first.** Simplicity is already hard; complexity must pay rent. Prefer
   the smallest design a newcomer can read in one sitting over a clever one.
8. **Spend rigor where it matters.** Safety, data integrity and hot paths get
   tests, bounds and benchmarks. Everything else ships once it works and is
   simple; iterate instead of polishing.
9. **Framework and Studio move together.** When Studio needs something the
   toolkit lacks, the toolkit gains it in the same change. Studio is the first
   and harshest app built with Fenix.
10. **The goal is productive, safe F# every day.** A feature earns its place if
    it makes building real F# apps faster or safer for a person working with a
    modern AI agent.
