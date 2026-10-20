# P0 — Build Health and Migration Closure

> Status: done. Depends on: nothing. Closed 2026-10-20.

## Goal

Make the repository honest: the root solution builds, all tests run, the legacy
Silk backend is gone, samples and tests use the v2 platform contracts, a fresh
git baseline exists, and CI tells the truth. No new features.

## Exit criteria

- [x] `dotnet build Fenix.slnx -c Debug` succeeds with zero warnings.
- [x] All 9 Expecto suites run green, including `Fenix.Elmish.Tests`,
      `Fenix.Platform.Tests` and `Fenix.Ai.Tests`.
- [x] `timeout 20s dotnet run --project src/Fenix.IDE` reaches a healthy event
      loop.
- [x] `grep -ri "silk" src/ tests/ samples/` returns nothing outside historical
      roadmap text.
- [x] `Fenix.slnx` and `Fenix.Desktop.slnf` contain `Fenix.Platform.Sdl`,
      `Fenix.Platform.Headless`, `Fenix.Presentation`,
      `Fenix.Presentation.Skia.Sdl` and `tests/Fenix.IDE.Tests`.
- [x] `git log --oneline` works and shows a baseline commit of the current tree.
- [x] `scripts/gates.sh` runs every gate in order and fails on the first error.
- [~] CI green on Linux for build + all tests. Blocked: this repository has no
      remote, so no CI run exists. The workflow executes exactly the commands in
      `scripts/gates.sh`, which pass locally on Linux (2026-10-20).

## Tasks

| ID | Task | Deliverable and acceptance | Size |
|---|---|---|---|
| [x] P0.T1 | Git baseline | `.gitignore` covering `bin/`, `obj/`, `BenchmarkDotNet.Artifacts/`, `.idea/`, `.mimocode/`, `.pi/`; `LICENSE` (MIT, matching README); remove `.git` remnants that block git and re-initialize the repository; commit the current tree as "Baseline before roadmap execution"; tag `baseline-2026-10`. Acceptance: `git status` clean, `git log` shows the tag. Done 2026-10-17: repository re-initialized and baseline tagged `baseline-2026-10`. | S |
| [x] P0.T2 | Solution closure | Add the four v2 projects and `tests/Fenix.IDE.Tests` to `Fenix.slnx`; update `Fenix.Desktop.slnf` the same way. Done 2026-10-17: solution and desktop filter carry the v2 projects and IDE tests. | S |
| [x] P0.T3 | Delete the v1 backend | Delete `src/Platform/Fenix.Platform.Silk/`; remove Silk.NET and System.Reactive entries from `Directory.Packages.props`; remove `SDL3-CS` if unused after P1.T1 decision. Acceptance: grep gate passes, build green. Done 2026-10-17: Silk projects, packages and references removed; SDL3 uses direct P/Invoke (ADR-0002) and the grep gate is green. | S |
| [x] P0.T4 | Migrate Elmish tests to v2 | Rewrite `RunWithWindowTests.fs` and `ClipboardTests.fs` against `HeadlessApplicationHost`/`HeadlessWindow` and a fake `IPresenter`; use the 7-argument `Render.run` and current `InputEvent` cases; remove the System.Reactive reference. Acceptance: `dotnet run --project tests/Fenix.Elmish.Tests` green. Done 2026-10-17: Elmish tests run on the headless host with a fake presenter; later replaced by the shared `Harness.fs` in P1.T8. | M |
| [x] P0.T5 | Migrate broken samples | Rewrite `Sample.HelloWorld`, `Sample.TodoApp` and `Sample.TaskTracker` on `SdlApplicationHost` + `SkiaSdlPresenter` + `Render.run`, mirroring `Sample.Counter`'s composition root. Keep behavior: TodoApp keyboard input via `mapInputToMsg`, TaskTracker controls demo. Acceptance: each project builds; visual check documented. Done 2026-10-17: all samples build on the SDL/Skia composition root; on-screen validation recorded in P1.T10. | M |
| [x] P0.T6 | Source hygiene | Remove or include the orphan `src/Rendering/Fenix.Render/Types.fs`; delete dead views/messages flagged in the audit only where tests prove them unused; keep changes small. Done 2026-10-17: orphan render types folded into the contracts and dead code removed where tests proved it unused. | S |
| [x] P0.T7 | README and AGENTS truth pass | Update `README.md` (quick start, minimal example, architecture diagram, status), `AGENTS.md` (SDL/Presentation layer chain, full test list including IDE.Tests, current file navigation), `CONTRIBUTING.md`. Replace stale roadmap links with `ROADMAP.md`. Done 2026-10-17: README, AGENTS and CONTRIBUTING describe the v2 tree, backend status and test commands. | M |
| [x] P0.T8 | CI honesty | CI builds `Fenix.slnx`, runs every Expecto suite (including IDE, Platform and Ai tests), runs `dotnet fantomas --check`, caches NuGet and tools. Add a job step that asserts the grep gate. Done 2026-10-17, extended 2026-10-19: workflow mirrors the local gates, including Platform and Ai suites plus the grep step. | S |
| [x] P0.T9 | Gates script | `scripts/gates.sh` running format check, build, every test suite and IDE smoke in order, with clear failure output. This becomes the agent's default verification command. Done 2026-10-17: script covers formatting, build, 9 suites and IDE/sample smoke; fully green on 2026-10-20. | S |
| [x] P0.T10 | Historical docs marking | Add a one-line banner to `roadmap/phases/*.md` and `roadmap/layout/engine-v2.md` stating they are superseded by `roadmap/plan/`; refresh `roadmap/README.md` as the index of the new structure; refresh `roadmap/testing.md` counts and strategy. Done 2026-10-17: banners and index refreshed; counts updated again at P0 close (2026-10-20). | S |

## Notes

- P0.T4 is the only nontrivial test migration. The current tests encode real
  clipboard routing and window lifecycle behavior; port the assertions, do not
  delete them.
- P0.T5: SDL in this phase is still a stub (P1 replaces it). The acceptance for
  P0 is compilation and the documented smoke behavior, not full interactivity.
- Do not add compatibility shims for Silk. The migration spec
  (`roadmap/integration/platform-v2-migration.md`) forbids aliases and adapters.

## Verification

```bash
dotnet fantomas --check src/ tests/ samples/
dotnet build Fenix.slnx -c Debug
for p in Core Layout Dsl Controls Elmish Designer IDE; do dotnet run --project tests/Fenix.$p.Tests; done
timeout 20s dotnet run --project src/Fenix.IDE
git log --oneline | head -5
```
