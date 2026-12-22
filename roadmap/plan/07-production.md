# P7 — Production

> Status: planned. Depends on: P1 (desktop validation).
> May run in slices starting after P1.

## Goal

Fenix becomes a product instead of a checkout: packages on NuGet, CI that
validates every supported desktop platform, enforced performance budgets,
accessibility baseline, generated documentation and a release process.

## Exit criteria

- [ ] CI green on Linux, Windows and macOS for build, all tests and smoke
      runs; NuGet and tool caches enabled.
- [ ] Every library published as a versioned NuGet package with symbols;
      external samples build against packages only.
- [ ] Performance budgets enforced in CI with BenchmarkDotNet regression
      thresholds.
- [ ] Accessibility baseline: keyboard-only operability of every stock control,
      semantic names for controls, contrast check, one platform bridge prototyped.
- [ ] API documentation generated from XML docs; guides published.
- [x] Release checklist, CHANGELOG, semver policy and third-party notices in
      place. (2026-11-11: `docs/release-checklist.md`, `CHANGELOG.md`, `THIRD-PARTY-NOTICES.md`.
      The release script and dry run remain open under P7.T8.)

## Tasks

| ID | Task | Deliverable and acceptance | Size |
|---|---|---|---|
| [~] P7.T1 | CI matrix | Linux, Windows and macOS jobs: restore with cache, build solution, run all 7 suites, run IDE and sample smoke. Linux smoke uses xvfb (or SDL dummy driver with the software presenter); Windows/macOS smoke uses a short timeout window. Acceptance: all jobs green; failures block merge. Done 2026-10-21: authored `.github/workflows/ci.yml` (three-OS matrix, NuGet cache, Debug build, 9 suites, IDE/sample smoke), `scripts/ci-smoke.sh` and `docs/ci.md`; YAML, shell syntax and project paths validated locally. Blocked: repository has no remote, jobs not executed yet, and required status checks are not configured. | L |
| [~] P7.T2 | NuGet packaging | Pack every library (`Fenix.*`) with metadata, XML docs, symbols and deterministic versions; local feed verification; publish pre-release packages to nuget.org or GitHub Packages. Acceptance: `dotnet pack` produces the full set; a scratch consumer restores them. Local slice done 2026-12-04: `scripts/pack-local.sh [--verify]` packs `Fenix.Packages.slnf` (16 packages plus symbols) into `~/.fenix/packages` with a unique `0.1.0-dev.<timestamp>` version and builds a clean `Fenix.Desktop` consumer; see `docs/packages.md`. Open: XML docs, source link, public feed publishing | L |
| [~] P7.T3 | Samples on packages | Switch `samples/` to package references; delete the checkout-coupling logic (`ToolkitRootPath` usage) from generated projects; keep a repo-local override for development. Acceptance: samples build in a clean directory with only packages. Studio slice done 2026-12-04: new desktop projects reference `Fenix.Desktop 0.1.0-dev.*` plus a `nuget.config` when the local feed exists, falling back to `ToolkitRootPath` otherwise; samples still use project references | M |
| [x] P7.T4 | Performance budgets | BenchmarkDotNet suite run in CI (nightly if too slow): layout pass, ToLayout, hit test, paint, frame allocations. Define budgets and a regression threshold; failure guidance documented. Acceptance: budget report in CI artifacts. Done 2026-10-25: Release ShortRun suite covers DSL, ToLayout, LayoutCompute, HitTest, Paint and the full frame pipeline; 24 checked budgets in `benchmarks/Fenix.Benchmarks/budgets.json` at +35% time and +15% allocation margins; `--report` mode emits Markdown and JSON and exits nonzero on regression; `.github/workflows/benchmarks.yml` runs nightly and on dispatch with artifact upload; `docs/performance.md` documents budgets and failures. Local calibration and a reduced `Paint` smoke passed. Blocked: repository has no remote, so the workflow has not executed and the CI-artifact acceptance remains unverified. | M |
| P7.T5 | Accessibility baseline | Semantics on controls (accessible name, role, state) through props and state; keyboard-only audit of every stock control with fixes; contrast pass against the default themes; prototype one OS bridge (AT-SPI on Linux) as a spike with ADR. Acceptance: keyboard audit checklist complete; spike documented | L |
| [x] P7.T6 | Internationalization groundwork | Framework text stays localizable: no hardcoded user-visible strings in controls beyond defaults; document the app-side string table approach; RTL support recorded as future work with an ADR decision. Done 2026-10-27: audited controls and removed the remaining Spanish `Buscar...`/`Reemplazar...` literals; `SearchPanelLabels` (English defaults) plus `createWithLabels` expose every built-in label; `TextInput` publishes its placeholder as `ElementKeys.Placeholder` for semantics/tests; `docs/i18n.md` documents the app-owned string-table pattern, culture-aware formatting and the audit; ADR-0015 defers RTL/bidi with explicit triggers. 2 Controls tests added (suite 363 green). | S |
| P7.T7 | Documentation generation | XML docs on all public APIs; docs site generated (for example `fsdocs`) with guides, samples and API reference; broken-link check in CI. Acceptance: site builds in CI; no broken links | M |
| P7.T8 | Release process | `CHANGELOG.md`, semver policy, breaking-change policy, release checklist script (`scripts/release.sh`), version bump procedure, third-party license notice generation. Acceptance: dry-run release produces packages, notes and tag | M |
| P7.T9 | App diagnostics | Opt-in bounded log file and crash report with environment info and log path for apps built on `Fenix.Desktop`; nothing is shared automatically. Acceptance: simulated crash produces a report | S |
| P7.T10 | Long-run validation | Hour-long run of samples with fixed workloads: memory growth bounded (PaintPool, FontCache, subscriptions, documents); leaks fixed. Acceptance: report with before/after numbers | M |
| P7.T11 | Security review | Asset, image, font and path parsing audit on untrusted input; native interop bounds; document the threat model (`docs/security.md`). Acceptance: review checklist against `Fenix.Render`, `Fenix.Engine.Core` and the native bindings | M |
| P7.T12 | Public API review | Freeze review of public APIs in `Core`, `Layout`, `Dsl`, `Elmish`, `Controls`, `Presentation`, `Platform`: naming, signatures, XML docs, `internal` where possible. Acceptance: API review checklist signed off in the ADR log | M |

## Notes

- A package that cannot be consumed in a clean directory is not packaged.
- Budgets must be enforced by the CI job, not by convention; quote the failing
  benchmark in the failure message.
- Accessibility is a baseline, not a full certification: keyboard plus
  semantics plus one bridge proves the architecture, the rest is tracked work.

## Verification

```bash
dotnet build Fenix.slnx -c Release
dotnet pack Fenix.slnx -c Release
dotnet run --project benchmarks/Fenix.Benchmarks -c Release
ls artifacts/packages
```
