# Platform support

This page states what Fenix actually validates today, not what the contracts
are designed to support. A platform moves to **validated** only after the smoke
runs below pass on that platform and the date is recorded here.

## Support matrix

| Platform | Status | Window/input | Renderer | Notes |
|---|---|---|---|---|
| Linux X11 | Validated | SDL3 | Skia software raster | Primary development path; samples and Studio smoke-run here |
| Linux headless | Validated | `Fenix.Platform.Headless` | Fake canvas in tests | Used by the Expecto suites; no display or native assets |
| Linux Wayland | Experimental | SDL3 (SDL-selected backend) | Skia software raster | No native Wayland validation; decision tracked by P8.T6 |
| Windows | CI-authored, not executed | SDL3 | Skia software raster | CI matrix exists but no runner has executed it yet; DPI/IME/clipboard unverified |
| macOS | CI-authored, not executed | SDL3 | Skia software raster | Same caveat; Retina scale and Cmd semantics unverified |
| Android | Planned | P8.T7 | Skia (planned) | Workload and host adapter not started |
| iOS | Planned | P8.T7 | Skia (planned) | AOT and lifecycle requirements not started |

Status meanings:

- **Validated** — build, tests and a real window smoke run passed on that
  platform, with a date.
- **CI-authored, not executed** — the jobs and scripts exist, but nobody has
  seen a green run.
- **Experimental** — the backend can start but native behavior is not covered
  by validation.
- **Planned** — contracts or work items exist, no implementation yet.

## Validation log

| Platform | Date | Evidence |
|---|---|---|
| Linux X11 | 2026-10-21 | All nine suites green; `Sample.Counter`, `Sample.TodoApp`, `Sample.TaskTracker`, `Sample.Http` and Studio smoke-run under X11 |
| Linux headless | 2026-10-21 | All nine Expecto suites, including the headless runtime and interaction suites |
| Linux headless (terminal) | 2026-11-17 | 128 terminal tests, real PTY integration with TTY/size/resize/Ctrl+C/exit, Studio terminal runtime/integration tests and a headless terminal capture |
| Windows | — | CI authored, never executed |
| macOS | — | CI authored, never executed |
| Wayland | — | SDL backend starts, no native validation |
| Android/iOS | — | Not started |

## Services

| Service | Linux X11 | Windows | macOS | Notes |
|---|---|---|---|---|
| Window and lifecycle | Yes | Untested | Untested | `IWindow`, close requests, frame scheduler |
| Pointer and wheel input | Yes | Untested | Untested | Primary/secondary policy lives above the backend |
| Keyboard and text input | Yes | Untested | Untested | IME composition path exists; composition behavior unverified outside Linux |
| Clipboard | Yes | Untested | Untested | Text formats only |
| Cursor changes | Yes | Untested | Untested | `ICursorService` |
| Native file dialogs | Planned | Planned | Planned | P8.T3, SDL3 dialog APIs |
| Accessibility bridge | Planned | Planned | Planned | P7.T5/P8.T5 |
| Embedded terminal (PTY) | Yes (base) | Compile-only | Compile-only | Desktop only; Linux PTY validated, Windows/macOS runtime smoke pending; see [terminal.md](terminal.md) |

## Rendering

The validated path is CPU rasterization through Skia into an SDL window
(`Fenix.Presentation.Skia.Sdl`). GPU surfaces and platform-native presentation
are not validated. Mobile heads will need their own presentation adapters.

## Reproduce the Linux smoke run

```bash
dotnet build Fenix.slnx -c Debug

# Headless test suite
dotnet run --project tests/Fenix.Platform.Tests
dotnet run --project tests/Fenix.Elmish.Tests

# Window smoke under Xvfb
sudo apt-get install -y xvfb libsdl3-0
SDL_VIDEODRIVER=x11 xvfb-run -a timeout 20s dotnet run --project samples/Sample.Counter
```

A successful smoke log contains the renderer's first-frame message and exits
because of the timeout, not because of a crash. `scripts/ci-smoke.sh` wraps this
logic with a log-pattern assertion.

## Windows and macOS

The CI matrix in `.github/workflows/ci.yml` builds and smoke-runs both platforms.
Until a remote exists and the first run is green, treat them as unverified:

- Windows: DPI awareness, IME composition, clipboard formats and native asset
  layout (x64) need a manual audit. P8.T1 owns it.
- macOS: Retina scale factor, `Cmd` modifier mapping, menu-bar conventions and
  dylib packaging need a manual audit. P8.T2 owns it.

Do not mark a platform validated based on a successful cross-build or a YAML
file. Record the date, OS version, run command and observed result.

## Known gaps

- Native open/save/folder dialogs are not implemented (P8.T3).
- The embedded terminal is implemented on Linux; Windows and macOS runtime
  smoke runs are still pending ([terminal.md](terminal.md)).
- Multi-monitor moves and per-monitor DPI are not validated (P8.T4).
- Accessibility semantics are not exposed to platform APIs (P7.T5/P8.T5).
- Wayland native surfaces and layer-shell are a research decision, not a
  supported path (P8.T6).
- Mobile heads are planned after desktop stability (P8.T7).
- CI has not executed on any runner yet because the repository has no remote.

## Related

- `roadmap/architecture.md` — contracts and layering
- `docs/ci.md` — CI matrix and smoke scripts
- `roadmap/plan/08-platforms.md` — platform task plan
