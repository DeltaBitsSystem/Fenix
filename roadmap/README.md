# Fenix Roadmap Index

> Last updated: 2026-12-21. Master plan: [ROADMAP.md](../ROADMAP.md).

Fenix is a native UI toolkit and 3D engine for F#. The plan is organized as a
master roadmap plus task-level phase documents. Phases P3, P4 and P5 (designer,
Studio, AI layer) were cancelled by ADR-0026.

## Start here

| Document | Role |
|---|---|
| [ROADMAP.md](../ROADMAP.md) | Master plan: milestones, gates, conventions, phase index |
| [vision.md](vision.md) | What Fenix is, pillars, non-goals, decision principles |
| [audit-2026-10-17.md](audit-2026-10-17.md) | Audited baseline: build/test results, findings F-01..F-40 |

## Phase plans (implementation surface)

| Phase | Goal | Status |
|---|---|---|
| [plan/00-build-health.md](plan/00-build-health.md) | Root solution green, Silk deleted, samples/tests on v2, git baseline, CI honest | done |
| [plan/01-platform-runtime.md](plan/01-platform-runtime.md) | Real SDL3 backend and presentation, invalidation runtime, contract tests | done |
| [plan/02-interaction-controls.md](plan/02-interaction-controls.md) | Input routing, focus, text editing, text layout, interactive controls | complete |
| [plan/06-ecosystem.md](plan/06-ecosystem.md) | Templates, data, web, JSON/logging/HTTP conventions | planned |
| [plan/07-production.md](plan/07-production.md) | CI matrix, packaging, performance budgets, accessibility, docs, releases | planned |
| [plan/08-platforms.md](plan/08-platforms.md) | Windows/macOS depth, dialogs, multi-monitor, mobile heads | planned |
| [plan/09-webgpu-engine.md](plan/09-webgpu-engine.md) | WebGPU runtime, packaged text, renderer verification and engine MVP | in-progress |
| [plan/10-renderer-and-gui.md](plan/10-renderer-and-gui.md) | Renderer device/surface platform, paths, text/images/layers, durable GUI, verification | planned |

## Normative references

| Document | Role |
|---|---|
| [architecture.md](architecture.md) | Platform architecture v2 (contracts, layers, ownership) |
| [decisions/architecture-decisions.md](decisions/architecture-decisions.md) | Accepted architecture decisions, ADR-0001 through ADR-0026 |
| [integration/platform-v2-migration.md](integration/platform-v2-migration.md) | Migration checklist executed by P0/P1 |
| [testing.md](testing.md) | Test strategy and current counts |

## Historical documents

Superseded by `roadmap/plan/`; kept for context only. Do not implement tasks
from these files.

| Document | Note |
|---|---|
| `phases/*.md` | Alpha plans, partially implemented; superseded |
| `layout/engine-v2.md` | Historical layout design reference; engine v2 is implemented |
| `integration/wayland-native.md` | Research input for P8.T6 |

## Audited baseline (2026-10-17)

Full evidence and findings: [audit-2026-10-17.md](audit-2026-10-17.md).
