# P8 — Platforms

> Status: planned. Depends on: P1 for desktop validation. Mobile work is
> deliberately after desktop stability; the normative contracts live in
> [architecture.md](../architecture.md) and the migration checklist.

## Goal

Extend validated support beyond the Linux development path, keeping the same
contracts: Windows and macOS desktop depth first, then multi-monitor, native
dialogs, accessibility bridges, and finally the mobile heads defined by the
architecture.

## Exit criteria

- [ ] Windows and macOS builds, tests and smoke runs pass in CI for the desktop
      stack; platform-specific behavior documented in a support matrix.
- [ ] Native file dialogs are available to Studio on all three desktop systems.
- [ ] Multi-monitor and per-monitor DPI changes are handled by metrics,
      layout and presentation.
- [ ] `docs/platforms.md` states exactly what is supported, validated and
      experimental per platform.
- [ ] A public decision (ADR) on Wayland native support and on mobile timing.

## Tasks

| ID | Task | Deliverable and acceptance | Size |
|---|---|---|---|
| P8.T1 | Windows desktop | Validate SDL/Skia path on Windows: DPI awareness and scale changes, IME composition, clipboard formats, font availability, native asset packaging per RID. Fix findings; add smoke to CI. Acceptance: audit checklist plus CI green | L |
| P8.T2 | macOS desktop | Validate on macOS: Retina scale factor, `Cmd` modifier semantics (raw modifiers preserved by Platform; policy maps Cmd/Ctrl above it), menu bar conventions (minimal), font availability, packaging. Acceptance: audit checklist plus CI green | L |
| P8.T3 | Native dialogs | Use SDL3 file dialog APIs for open/save/folder selection; expose through a thin service so in-app fallbacks remain possible; wire into Studio project open/save and designer export. Acceptance: tests with a fake dialog service; manual validation per platform | M |
| P8.T4 | Multi-monitor and DPI | Window moves across monitors update scale and metrics; layout and presentation react without artifacts; document per-monitor behavior. Acceptance: manual validation protocol plus metric tests | M |
| P8.T5 | Accessibility bridges | Continue P7.T5: Windows UIA and macOS NSAccessibility bridges as spikes with ADRs; implement the one that proves feasible. Acceptance: ADR plus spike result | L |
| [x] P8.T6 | Wayland decision | Against `roadmap/integration/wayland-native.md`, decide pursue or defer with an ADR that names the trigger conditions (for example: shell integration demand). If pursued, spike layer-shell with the existing contracts. Acceptance: ADR merged. Done 2026-10-21: ADR-0014 defers native layer-shell; SDL remains the Wayland app-window backend and Wayland stays experimental. Revisit triggers: a Fenix shell/panel/dock product, SDL gaps in layer/exclusive-zone/keyboard/damage behavior, two downstream consumers, and a maintainer able to run a wlroots compositor matrix. If triggered, a spike implements the existing window/presenter contracts over wayland-client + layer-shell + wl_shm without replacing SDL. | M |
| P8.T7 | Mobile heads | Per the migration spec: `Fenix.Platform.Android` + `Fenix.Presentation.Skia.Android`, `Fenix.Platform.iOS` + `Fenix.Presentation.Skia.iOS`, real host/view adapters, lifecycle (activation, suspend/resume), surface loss/restore, density, touch, IME, safe areas, AOT-safety on iOS. Accepted only with workload builds or explicitly reported as environment-unverified. Acceptance: structural completion plus a sample app per head | L |
| [x] P8.T8 | Platform documentation | `docs/platforms.md` support matrix: platform, status (validated, buildable, experimental, planned), services, limitations, validation date and how to reproduce each smoke run. Done 2026-10-21: `docs/platforms.md` defines the status vocabulary, a per-platform matrix (Linux X11 and headless validated; Wayland experimental; Windows/macOS CI-authored but unexecuted; Android/iOS planned), a service matrix, the software-raster rendering scope, a validation log with dates, Linux smoke reproduction, Windows/macOS audit ownership (P8.T1/T2), and the known gaps (dialogs, DPI, accessibility, Wayland, mobile, unexecuted CI). README links the matrix. | S |

## Notes

- No desktop-shaped stubs for mobile. If a workload is unavailable on the
  machine, report the exact unexecuted command and prerequisite, as the
  migration spec requires.
- Every platform fix must land as behavior in the shared layer when possible;
  backend projects only translate native facts into contracts.

## Verification

```bash
# per platform, on that platform
dotnet build Fenix.slnx -c Release
dotnet run --project tests/Fenix.Elmish.Tests
timeout 20s dotnet run --project samples/Sample.Counter
timeout 20s dotnet run --project src/Fenix.IDE
```
