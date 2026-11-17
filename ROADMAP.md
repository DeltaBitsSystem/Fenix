# Fenix Roadmap

> Status: authoritative implementation plan. Last updated: 2026-11-09.
> Baseline: [roadmap/audit-2026-10-17.md](roadmap/audit-2026-10-17.md).
> Product intent: [roadmap/vision.md](roadmap/vision.md).

This is the single entry point for planned work. Detailed, task-level plans live
in [roadmap/plan/](roadmap/plan/). Architecture remains normative in
[roadmap/architecture.md](roadmap/architecture.md); the platform migration
checklist remains normative in
[roadmap/integration/platform-v2-migration.md](roadmap/integration/platform-v2-migration.md).

Rendering and engine work is tracked in
[P9 WebGPU runtime and engine](roadmap/plan/09-webgpu-engine.md), with current
backend choices defined in the architecture document. The Studio daily-driver
and self-improvement design is in
[docs/studio-agent-workspace.md](docs/studio-agent-workspace.md).

## How an AI agent implements this roadmap

1. Read this file, then the phase doc of the earliest phase with
   `Status: planned` or `Status: in-progress`.
2. Pick the first unchecked task whose dependencies are satisfied. Tasks are
   sized S (one focused session), M (a few sessions), L (week-scale; split
   before starting if possible).
3. Make the smallest durable change that satisfies the task. Respect
   `AGENTS.md` conventions: F# only, no comments, layer rules, Expecto via
   `dotnet run`.
4. Run the phase gates (below) plus any task-specific acceptance command.
5. Update the task checkbox with the date and a one-line outcome; update
   affected docs in the same change.
6. One task, one commit. Do not start a second phase before the current phase's
   exit criteria pass, unless the phase doc explicitly allows parallelism.

If a task cannot be completed, do not silently skip it: write a `Blocked:`
note under the task with the exact reason and command that failed.

## Vision in one paragraph

Fenix is a native desktop toolkit and integrated environment for F#, where
humans and AI agents are equal first-class users. Everything is F#-native; every
capability is reachable both through the GUI and through a deterministic CLI/JSON
machine interface; every AI model is BYOK; projects stay plain F#/.NET with no
lock-in; the ecosystem (NuGet, MSBuild, FCS, WebGPU, SDL, databases, web) is
integrated, not reinvented. See [roadmap/vision.md](roadmap/vision.md).

## Phase index

| Phase | Goal | Depends on | Status |
|---|---|---|---|
| [P0 Build health](roadmap/plan/00-build-health.md) | Root solution green, v1 backend deleted, samples/tests on v2, repo hygiene, CI honest | — | done |
| [P1 Platform runtime](roadmap/plan/01-platform-runtime.md) | Real SDL3 backend, presentation, invalidation runtime, headless contract tests | P0 | done |
| [P2 Interaction and controls](roadmap/plan/02-interaction-controls.md) | Complete input routing, focus model, text editing, interactive controls, text layout | P1 | complete |
| [P3 Designer](roadmap/plan/03-designer.md) | Drag/drop, resize, multi-select, guides, typed inspector, full control catalog | P2 | in-progress |
| [P4 Studio](roadmap/plan/04-studio.md) | Commands interface, real project system, build/run with diagnostics, editor-grade editing, IntelliSense | P2 | in-progress |
| [P5 AI layer](roadmap/plan/05-ai-layer.md) | BYOK providers, ChatGPT plan usage (Sign in with ChatGPT), external subscription-backed agent CLIs, agent runtime over validated commands, reviewable edits, headless agent mode | P4 (fast slices may start after P0) | in-progress |
| [P6 Ecosystem](roadmap/plan/06-ecosystem.md) | Templates, curated data/web/JSON integration, samples, packages story | P0 | in-progress |
| [P7 Production](roadmap/plan/07-production.md) | CI matrix, packaging, performance budgets, accessibility, docs, releases | P1 | in-progress |
| [P8 Platforms](roadmap/plan/08-platforms.md) | Windows/macOS depth, mobile heads, Wayland research | P1 | in-progress |
| [P9 WebGPU runtime and engine](roadmap/plan/09-webgpu-engine.md) | WebGPU-only UI, packaged text, renderer tests and a self-hosted engine MVP | P1 | in-progress |
| [P10 Renderer foundation and durable GUI](roadmap/plan/10-renderer-and-gui.md) | Renderer device/surface/frame platform, paths, text/images/layers, control state, semantics and verification | P1, P2, P9 baseline | planned |

Parallelism rules:

- P0 is a hard blocker for everything.
- P1 must complete before P2; P2 before P3 and P4.
- P3 and P4 may run in parallel once P2 exits.
- P5 provider plumbing (P5.T1–T4) may start after P0; everything else waits for
  P4's command interface.
- P6 and P7 may run at any time after their dependency, in small slices.
- P8 desktop validation starts after P1; mobile work waits until P7 packages
  exist.
- P10 is the current toolkit focus. P3 and P4 pause until P10.1 and P10.2 exit;
  P10.1 and P10.2 run before more designer/IDE surface work.

## Milestones

Studio local (2026-11-06): rework y evidencia actual en
[docs/studio-local.md](docs/studio-local.md). Gates normales/GPU verdes, 948 tests
y recorrido SDL/WebGPU de 41 pasos. P3/P4 no se cierran: catálogo completo,
guías y FCS/IntelliSense mantienen su alcance propio; IA sigue diferida en este
rework local.

Design-first Studio (2026-11-13): `DesignRuntime` renders one document for both
the application and the designer preview; `Sample.Counter` and the Studio shell
are migrated. `src/Fenix.IDE/Studio.fenix.json` hosts the shell and the IDE
supplies live slots. See [docs/design-first-studio.md](docs/design-first-studio.md).
The next step is splitting the runtime into a lighter assembly and migrating
additional samples.

AI-native loop (2026-11-15, implemented base): close the agent loop so DeepSeek can
inspect any Fenix app, edit designs through a typed schema and the command
registry, verify build/tests/semantic tree, and be evaluated repeatably. Design:
[docs/ai-native-loop.md](docs/ai-native-loop.md); tasks P5.T18-P5.T24 in
[roadmap/plan/05-ai-layer.md](roadmap/plan/05-ai-layer.md); decision ADR-0020.

Embedded terminal (2026-11-17, implemented base): a real PTY terminal component
inside the Studio bottom panel, with an F# VT emulator and a bundled Zig PTY
helper built through Vezel.Zig.Sdk. Linux is validated end to end; Windows and
macOS are compile-verified but still need runtime smoke runs. The agent chat is
a separate right panel and can be collapsed with the toolbar button, its header
button or Ctrl+Shift+A without affecting the terminal. Design and gates:
[docs/terminal.md](docs/terminal.md); decisions ADR-0021 and ADR-0022.

| Milestone | Exit condition |
|---|---|
| M0 Green build | `dotnet build Fenix.slnx` succeeds; all 10 test suites run green; CI honest; baseline committed to a fresh git repository |
| M1 Framework v0.2 | `Sample.Counter` renders interactively on SDL/WebGPU with real input, invalidation-driven frames and GPU dependencies confined to backend projects |
| M2 Interactive UI | Controls listed in P2 respond correctly (drag, dropdown, caret, selection, scroll); text wraps; runtime contract tests pass |
| M3 Designer usable | A design can be composed, moved, resized, multi-selected, undone and exported entirely through validated operations; no unexportable control is reachable |
| M4 Studio usable | Create/open project, edit with completion and diagnostics, build and run, error list navigates, every operation available as a command |
| M5 AI-native | BYOK chat/agent edits files and designs through the same commands, with permissions, reviewable diffs and headless mode; ChatGPT plan usage works through the official Sign in with ChatGPT flow |
| M6 Public beta | NuGet packages, CI matrix green, external sample apps build against packages, docs complete |
| M7 1.0 | Stable public APIs, validated platforms, performance budgets enforced, accessibility baseline |
| M8 Expansion | Mobile heads, ecosystem depth, Wayland research items decided |

## Gates (run before every commit)

```bash
dotnet fantomas --check src/ tests/ samples/
dotnet build Fenix.slnx -c Debug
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
timeout 20s dotnet run --project src/Fenix.IDE
timeout 20s dotnet run --project samples/Sample.Counter
```

The last two are smoke gates: the process must reach a healthy event loop; a
timeout kill is acceptable. Once CI supports a virtual display, these gates move
to CI (P7).

Definition of done for every task:

- [ ] Code compiles with zero warnings, `TreatWarningsAsErrors` on.
- [ ] Tests cover the new behavior at the layer that owns it.
- [ ] Layer rules in `roadmap/architecture.md` hold; no new project without an
      explicit roadmap task and an ADR.
- [ ] If behavior is user-visible, the machine interface exposes it or the task
      states why not (dual-interface principle).
- [ ] Docs updated: phase task checkbox, affected README/AGENTS/roadmap text.
- [ ] Commands run and results recorded in the commit message.

## Conventions

- Sizes: `S` one focused session, `M` a few sessions, `L` week-scale.
- Status per task: `[ ]` planned, `[~]` in progress, `[x]` done, `Blocked:` note
  when blocked. Agents update these in place.
- Status per phase doc header: `planned`, `in-progress`, `done`.
- Commit messages: imperative, under 72 characters, reference the task ID, for
  example `P1.T3 Map SDL keyboard and text events`.
- New decisions get an entry in
  [roadmap/decisions/architecture-decisions.md](roadmap/decisions/architecture-decisions.md).

## Documentation map

| Document | Role |
|---|---|
| `ROADMAP.md` (this file) | Master plan, milestones, gates |
| `roadmap/vision.md` | Product intent and principles |
| `roadmap/audit-2026-10-17.md` | Audited baseline and findings |
| `roadmap/plan/*.md` | Task-level phase plans (the implementation surface) |
| `roadmap/architecture.md` | Normative architecture (v2) |
| `roadmap/decisions/architecture-decisions.md` | ADR log |
| `roadmap/integration/platform-v2-migration.md` | Normative migration checklist for P1 |
| `roadmap/testing.md` | Test strategy and current counts |
| `roadmap/ide-hardening.md` | Historical increment record; superseded by P3/P4 |
| `roadmap/phases/*.md` | Historical alpha plans; superseded by `roadmap/plan/` |
| `roadmap/layout/engine-v2.md` | Historical layout design reference |
| `roadmap/integration/wayland-native.md` | Future research input for P8 |

## Top risks

| Risk | Response |
|---|---|
| Git history is gone | P0.T1 re-initializes and commits a baseline before any other work |
| Cross-platform GPU presentation and native packaging | P9 renderer tests and P8 platform validation before support claims |
| Layout invalidation semantics broken at scale | P1.T7 fixes `ExecutePass` with dedicated tests |
| Designer is the largest greenfield surface | P3 geometry-first; one gesture is one transaction |
| FCS integration risk | P4.T5 spike with explicit fallback to `dotnet build` parsing |
| AI scope gravity | P5 gates: tools only through validated commands; parity tests |
| Single-maintainer bandwidth | Every phase exits with shippable software; no phase depends on a later one to be useful |
