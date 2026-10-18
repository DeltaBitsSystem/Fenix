# P0 — Build Health and Migration Closure

> Status: planned. Depends on: nothing. This phase blocks all other phases.

## Goal

Make the repository honest: the root solution builds, all tests run, the legacy
Silk backend is gone, samples and tests use the v2 platform contracts, a fresh
git baseline exists, and CI tells the truth. No new features.

## Exit criteria

- [ ] `dotnet build Fenix.slnx -c Debug` succeeds with zero warnings.
- [ ] All 7 Expecto suites run green, including `Fenix.Elmish.Tests`.
- [ ] `timeout 20s dotnet run --project src/Fenix.IDE` reaches a healthy event
      loop.
- [ ] `grep -ri "silk" src/ tests/ samples/` returns nothing outside historical
      roadmap text.
- [ ] `Fenix.slnx` and `Fenix.Desktop.slnf` contain `Fenix.Platform.Sdl`,
      `Fenix.Platform.Headless`, `Fenix.Presentation`,
      `Fenix.Presentation.Skia.Sdl` and `tests/Fenix.IDE.Tests`.
- [ ] `git log --oneline` works and shows a baseline commit of the current tree.
- [ ] `scripts/gates.sh` runs every gate in order and fails on the first error.
- [ ] CI green on Linux for build + all tests.

## Tasks

| ID | Task | Deliverable and acceptance | Size |
|---|---|---|---|
| P0.T1 | Git baseline | `.gitignore` covering `bin/`, `obj/`, `BenchmarkDotNet.Artifacts/`, `.idea/`, `.mimocode/`, `.pi/`; `LICENSE` (MIT, matching README); remove `.git` remnants that block git and re-initialize the repository; commit the current tree as "Baseline before roadmap execution"; tag `baseline-2026-10`. Acceptance: `git status` clean, `git log` shows the tag | S |
| P0.T2 | Solution closure | Add the four v2 projects and `tests/Fenix.IDE.Tests` to `Fenix.slnx`; update `Fenix.Desktop.slnf` the same way | S |
| P0.T3 | Delete the v1 backend | Delete `src/Platform/Fenix.Platform.Silk/`; remove Silk.NET and System.Reactive entries from `Directory.Packages.props`; remove `SDL3-CS` if unused after P1.T1 decision. Acceptance: grep gate passes, build green | S |
| P0.T4 | Migrate Elmish tests to v2 | Rewrite `RunWithWindowTests.fs` and `ClipboardTests.fs` against `HeadlessApplicationHost`/`HeadlessWindow` and a fake `IPresenter`; use the 7-argument `Render.run` and current `InputEvent` cases; remove the System.Reactive reference. Acceptance: `dotnet run --project tests/Fenix.Elmish.Tests` green | M |
| P0.T5 | Migrate broken samples | Rewrite `Sample.HelloWorld`, `Sample.TodoApp` and `Sample.TaskTracker` on `SdlApplicationHost` + `SkiaSdlPresenter` + `Render.run`, mirroring `Sample.Counter`'s composition root. Keep behavior: TodoApp keyboard input via `mapInputToMsg`, TaskTracker controls demo. Acceptance: each project builds; visual check documented | M |
| P0.T6 | Source hygiene | Remove or include the orphan `src/Rendering/Fenix.Render/Types.fs`; delete dead views/messages flagged in the audit only where tests prove them unused; keep changes small | S |
| P0.T7 | README and AGENTS truth pass | Update `README.md` (quick start, minimal example, architecture diagram, status), `AGENTS.md` (SDL/Presentation layer chain, full test list including IDE.Tests, current file navigation), `CONTRIBUTING.md`. Replace stale roadmap links with `ROADMAP.md` | M |
| P0.T8 | CI honesty | CI builds `Fenix.slnx`, runs all 7 suites (including IDE.Tests), runs `dotnet fantomas --check`, caches NuGet and tools. Add a job step that asserts the grep gate | S |
| P0.T9 | Gates script | `scripts/gates.sh` running format check, build, every test suite and IDE smoke in order, with clear failure output. This becomes the agent's default verification command | S |
| P0.T10 | Historical docs marking | Add a one-line banner to `roadmap/phases/*.md` and `roadmap/layout/engine-v2.md` stating they are superseded by `roadmap/plan/`; refresh `roadmap/README.md` as the index of the new structure; refresh `roadmap/testing.md` counts and strategy | S |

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
