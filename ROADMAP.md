# Fenix Roadmap

> Status: authoritative implementation plan. Last updated: 2026-12-21.
> Baseline: [roadmap/audit-2026-10-17.md](roadmap/audit-2026-10-17.md).
> Product intent: [roadmap/vision.md](roadmap/vision.md).

This is the single entry point for planned work. Detailed, task-level plans live
in [roadmap/plan/](roadmap/plan/). Architecture remains normative in
[roadmap/architecture.md](roadmap/architecture.md); the platform migration
checklist remains normative in
[roadmap/integration/platform-v2-migration.md](roadmap/integration/platform-v2-migration.md).

Rendering and engine work is tracked in
[P9 WebGPU runtime and engine](roadmap/plan/09-webgpu-engine.md), with current
backend choices defined in the architecture document. Phases P3 (designer),
P4 (Studio) and P5 (AI layer) were cancelled by ADR-0026; their numbers are not
reused. Improvements requested by the reference consumer are in
[docs/plans/footballengine-driven.md](docs/plans/footballengine-driven.md).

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

Fenix is a native UI toolkit and 3D engine for F#. One Elmish model, one layout
engine and one WebGPU renderer serve desktop and Android, and 3D scenes share the
same device and frame as the UI. Apps stay plain F#/.NET projects with no
lock-in, and the ecosystem (NuGet, MSBuild, WebGPU, SDL, databases, web) is
integrated, not reinvented. See [roadmap/vision.md](roadmap/vision.md).

## Phase index

| Phase | Goal | Depends on | Status |
|---|---|---|---|
| [P0 Build health](roadmap/plan/00-build-health.md) | Root solution green, v1 backend deleted, samples/tests on v2, repo hygiene, CI honest | — | done |
| [P1 Platform runtime](roadmap/plan/01-platform-runtime.md) | Real SDL3 backend, presentation, invalidation runtime, headless contract tests | P0 | done |
| [P2 Interaction and controls](roadmap/plan/02-interaction-controls.md) | Complete input routing, focus model, text editing, interactive controls, text layout | P1 | complete |
| [P6 Ecosystem](roadmap/plan/06-ecosystem.md) | Templates, curated data/web/JSON integration, samples, packages story | P0 | in-progress |
| [P7 Production](roadmap/plan/07-production.md) | CI matrix, packaging, performance budgets, accessibility, docs, releases | P1 | in-progress |
| [P8 Platforms](roadmap/plan/08-platforms.md) | Windows/macOS depth, mobile heads, Wayland research | P1 | in-progress |
| [P9 WebGPU runtime and engine](roadmap/plan/09-webgpu-engine.md) | WebGPU-only UI, packaged text, renderer tests and a self-hosted engine MVP | P1 | in-progress |
| [P10 Renderer foundation and durable GUI](roadmap/plan/10-renderer-and-gui.md) | Renderer device/surface/frame platform, paths, text/images/layers, control state, semantics and verification | P1, P2, P9 baseline | planned |

Parallelism rules:

- P0 is a hard blocker for everything.
- P1 must complete before P2.
- P6 and P7 may run at any time after their dependency, in small slices.
- P8 desktop validation starts after P1; mobile work waits until P7 packages
  exist.
- P10 is the current toolkit focus.

## Milestones

| Milestone | Exit condition |
|---|---|
| M0 Green build | `dotnet build Fenix.slnx` succeeds; all test suites run green; CI honest; baseline committed to a fresh git repository |
| M1 Framework v0.2 | `Sample.Counter` renders interactively on SDL/WebGPU with real input, invalidation-driven frames and GPU dependencies confined to backend projects |
| M2 Interactive UI | Controls listed in P2 respond correctly (drag, dropdown, caret, selection, scroll); text wraps; runtime contract tests pass |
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
dotnet run --project tests/Fenix.Platform.Tests
timeout 20s dotnet run --project samples/Sample.Counter
```

The last one is a smoke gate: the process must reach a healthy event loop; a
timeout kill is acceptable. Once CI supports a virtual display, these gates move
to CI (P7).

Definition of done for every task:

- [ ] Code compiles with zero warnings, `TreatWarningsAsErrors` on.
- [ ] Tests cover the new behavior at the layer that owns it.
- [ ] Layer rules in `roadmap/architecture.md` hold; no new project without an
      explicit roadmap task and an ADR.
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
| `roadmap/phases/*.md` | Historical alpha plans; superseded by `roadmap/plan/` |
| `roadmap/layout/engine-v2.md` | Historical layout design reference |
| `roadmap/integration/wayland-native.md` | Future research input for P8 |

## Top risks

| Risk | Response |
|---|---|
| Git history is gone | P0.T1 re-initializes and commits a baseline before any other work |
| Cross-platform GPU presentation and native packaging | P9 renderer tests and P8 platform validation before support claims |
| Layout invalidation semantics broken at scale | P1.T7 fixes `ExecutePass` with dedicated tests |
| Scope gravity toward tools around the toolkit | ADR-0026: Fenix stays a UI toolkit and an engine |
| Single-maintainer bandwidth | Every phase exits with shippable software; no phase depends on a later one to be useful |
