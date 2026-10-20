# P1 — Platform Runtime

> Status: planned. Depends on: P0. Normative checklist:
> [platform-v2-migration.md](../integration/platform-v2-migration.md).
> Architecture: [architecture.md](../architecture.md).

## Goal

Make the v2 platform path real: an SDL3 desktop backend that pumps events,
publishes them, schedules frames on invalidation, and presents Skia content on
screen; an invalidation-driven Elmish runtime with deterministic ownership; and
headless contract tests that pin all of it.

## Exit criteria

- [ ] `Sample.Counter` renders and responds to clicks and theme toggle on a
      real window (screenshot committed to `screenshots/`).
- [ ] `Sample.TaskTracker` renders its controls; `Sample.TodoApp` accepts typed
      text.
- [ ] Idle applications produce no frames; repeated invalidations coalesce into
      one frame; invalidation during a frame schedules exactly one follow-up.
- [ ] Window metrics track DPI changes; logical and pixel coordinates stay
      distinct.
- [ ] Clipboard, cursor and text-input/IME services are implemented for SDL and
      faked for headless.
- [ ] `LayoutManager.ExecutePass` processes queued invalidations and dedicated
      tests prove it.
- [ ] Runtime contract test list from the migration spec (lines 125–142) is
      green.
- [ ] No `Silk`, `IWindowHost`, `ISurface`, `IRenderBackend`, `SkiaBridge` or
      continuous render callback anywhere in source or project files.

## Tasks

| ID | Task | Deliverable and acceptance | Size |
|---|---|---|---|
| [x] P1.T1 | SDL3 binding decision | Done 2026-10-17: direct minimal P/Invoke chosen; `SdlNative.fs` is the only native surface; `SDL3-CS` removed from the fsproj and `Directory.Packages.props`; rationale and consequences recorded in ADR-0002. | S |
| [x] P1.T2 | Presentation spike and ADR | Prove one technique that puts Skia pixels into an SDL3 window on Linux (candidates: OpenGL context + Skia GL context; `SDL_GetWindowSurface` + software raster fallback; SDL_GPU). Record in ADR-0004 with fallback plan. Acceptance: a throwaway sample changes color over time; screenshot documented. Done 2026-10-17: software raster chosen (`SDL_GetWindowSurface` + `SDL_CreateSurfaceFrom` over a persistent Skia N32 surface, 55.9 fps at 800x600, animated and pixel-verified); screenshot in `screenshots/spike-skia-sdl.png`; ADR-0004 accepted with the verified GL path recorded as the P7 fallback. | M |
| [x] P1.T2b | Skia/SDL software presenter | Done 2026-10-18: `SkiaSdlPresenter` implements the ADR-0004 path — persistent N32 buffer with one persistent Skia surface (recreated only on pixel-size change), per-frame blit via `SDL_CreateSurfaceFrom` into `SDL_GetWindowSurface` + `SDL_UpdateWindowSurface`, exactly one present per begun frame, zero-size frames skip painting, SDL failures raise with `SDL_GetError` context. The canvas applies `WindowMetrics.ScaleFactor` every begin so logical layout coordinates map to physical pixels on HiDPI displays. | M |
| [x] P1.T3 | `SdlApplicationHost` lifecycle | Done 2026-10-17: real SDL3 init (video+events, bool result semantics); single wait-with-timeout pump loop (measured idle CPU 0.0%); Started/ShuttingDown/Shutdown per window; multi-window routing by SDL window id; queued dispatcher with UI-thread affinity; `Shutdown`/`Dispose` stop the loop and free native state deterministically. | M |
| [x] P1.T4 | `SdlWindow` completeness | Done 2026-10-17: metrics from SDL (logical, pixel, display scale, safe area); `MetricsChanged` on resize/pixel-size change; close policy publishes a cancellable `CloseRequested`; focus/visibility/expose/minimize/surface events; title setter; show/hide; coalescing scheduler (two requests, one frame event; idle fires none) verified by an SDL integration harness. | M |
| [x] P1.T5 | Input mapping | Keyboard (physical key, native code preserved, repeat, modifiers), committed text, IME composition start/update/end, mouse/touch/pen pointers with stable IDs and all buttons preserved (never map unknown to primary), wheel deltas, logical-coordinate conversion. Unmapped values expected by tests. Done 2026-10-18: pure `SdlInput` maps SDL3 scancodes, keymods, text/IME composition, mouse/touch/pen pointers (offset stable IDs, full button sets, wheel direction) and window points; unmapped scancodes/buttons/axes stay unknown; 25 mapping tests green. | M |
| [x] P1.T6 | Platform services | Real clipboard text (async, cancellation-aware), cursor service (all `Cursor` cases), `ITextInputService` backed by SDL IME start/stop; headless fakes for all three. Acceptance: service-behavior tests. Done 2026-10-19: `IWindow` exposes `Cursor` and `TextInput`; SDL clipboard uses `SDL_GetClipboardText`/`SDL_SetClipboardText` (cancel-aware `ValueTask`, empty text maps to `None`); cursor service caches `SDL_CreateSystemCursor` handles and hides the cursor for `Hidden`; text input maps to `SDL_StartTextInput`/`SDL_StopTextInput` (start retries are harmless when the window lacks focus); headless services record cursor/start/update/stop; 29 platform tests green; clipboard, cursors and live IME (`TextCommitted`) verified against real SDL with xdotool. | M |
| [x] P1.T7 | Layout invalidation | Done 2026-10-17: queues replaced by flag-driven invalidation (documented in `LayoutManager`); `InvalidateArrange` and `ChildDesiredSizeChanged` wired; `CachedArrange` stored and reused; `Arrange` marks nodes arrange-valid again; six new tests cover dirty-subtree recompute, clean-subtree skips, constraint changes and arrange-only invalidation. | M |
| [x] P1.T8 | Headless runtime tests | New tests covering the migration spec's runtime list: coalescing, idle no-frame, initial frame, model-change invalidation, equal model no rebuild, logical vs pixel, scale invalidation, pointer fidelity, text vs key vs composition, clipboard routing above platform, close cancellation, zero-size skip, `EndFrame` on paint failure, single disposal, multi-window isolation. Place per closest project ownership. Acceptance: all green. Done 2026-10-19: shared `Harness` (recording canvas/presenter, input builders) and 21 `RuntimeTests` cover the full list; `CloseRequested` now carries a cancellable `CloseRequest`; the headless scheduler drains coalesced frames until idle (10000-frame guard); headless close mirrors SDL close/cancel semantics (`IsClosed`); Fenix.Elmish suite 38 green. | L |
| [x] P1.T9 | Elmish runtime rewrite | `Render.run` subscribes once, requests the initial frame, rebuilds view only on model change, rebuilds layout only on element change, recomputes layout on size/scale/theme changes, pairs every `BeginFrame` with exactly one `EndFrame`, propagates errors after cleanup, disposes subscriptions/presenter deterministically. Delete dead state and the parallel `runWithWindow` runtime (or reimplement it as a thin alias with the same semantics, tested). Acceptance: P1.T8 green. Done 2026-10-19: model/view initialize on the window dispatcher; layout cache keys on logical size plus scale; view rebuilt only when the model changes; one `EndFrame` per begun frame; frame failures logged then rethrown after `EndFrame`; subscriptions disposed deterministically; `Program.runWithWindow` and its mutable state deleted; theme is fixed per run (no theme-change path) so nothing else invalidates layout. | L |
| [x] P1.T10 | On-screen validation | Run Counter/TaskTracker/TodoApp and the IDE on the dev machine; fix issues found; commit screenshots; document the exact commands. Done 2026-10-19: all four apps render on XWayland; found and fixed a double-click bug (the runtime fired `OnClick` on both press and release; now only presses dispatch, regression covered); IDE status bar now reports the real backend (`Skia raster (SDL3)`); screenshots: `screenshots/sample-counter.png`, `sample-counter-click.png`, `sample-tasktracker.png`, `sample-todoapp.png`, `ide-on-screen.png`. | M |
| [x] P1.T11 | Migration closure | Delete any remaining v1 artifacts; update README/architecture wording to "SDL3 implemented"; mark migration checklist complete. Acceptance: grep gate from P0 still passes. Done 2026-10-19: no `IWindowHost`, `Fenix.Platform.Silk`, `Silk.NET`, `ISurface`, `IRenderBackend` or `SkiaBridge` remains in source, projects, samples, benchmarks or package management; architecture status/weaknesses and the Silk paragraph updated; the migration checklist carries a filled completion report; the P0 grep gate stays green. | S |

## Notes

- Size `L` tasks (P1.T8/T9) interact: write the tests first against the target
  runtime semantics, then implement.
- Keep SDL types out of `Fenix.Platform` and Skia types out of `Fenix.Platform.Sdl`.
  Presentation is the only composition point.
- Frame scheduling is invalidation-driven: an idle app must not spin. Verify
  with CPU usage documented in P1.T10.
- If the GL path fails on the dev machine, ship the software raster fallback and
  record the GPU path as a P7 optimization with benchmarks — do not block the
  phase.

## Verification

```bash
dotnet build Fenix.slnx -c Debug
for p in Core Layout Dsl Controls Elmish Designer IDE; do dotnet run --project tests/Fenix.$p.Tests; done
timeout 20s dotnet run --project samples/Sample.Counter
timeout 20s dotnet run --project samples/Sample.TaskTracker
timeout 20s dotnet run --project src/Fenix.IDE
grep -ri "silk" src/ tests/ samples/ || true
```

## Running on screen (dev machine)

This session runs on Wayland with XWayland available. SDL picks the X11 driver explicitly.

```bash
# Launch each app (window titles in parentheses)
SDL_VIDEODRIVER=x11 dotnet run --project samples/Sample.Counter      # "Fenix Counter"
SDL_VIDEODRIVER=x11 dotnet run --project samples/Sample.TaskTracker  # "Fenix Task Tracker"
SDL_VIDEODRIVER=x11 dotnet run --project samples/Sample.TodoApp      # "Fenix Todo App"
SDL_VIDEODRIVER=x11 dotnet run --project src/Fenix.IDE               # "Fenix Studio IDE & GUI Designer"

# Screenshot the active window
WID=$(xdotool search --name "Fenix Counter" | head -1)
xdotool windowactivate --sync "$WID"
eval "$(xdotool getwindowgeometry --shell "$WID")"
spectacle -b -n -f -o /tmp/full.png
magick /tmp/full.png -crop "${WIDTH}x${HEIGHT}+${X}+${Y}" +repage screenshots/sample-counter.png

# Synthetic input for interaction checks (XTEST, delivered to the focused window)
xdotool mousemove --window "$WID" 280 245 && xdotool click 1
xdotool key a
```

`xdotool windowclose` destroys the X window and makes the X server raise `BadWindow`; prefer `kill` on the process (or an in-process `SDL_PushEvent` close request) when scripting.
