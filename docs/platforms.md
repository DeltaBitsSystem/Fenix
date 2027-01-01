# Platform support

This page states what Fenix actually validates today, not what the contracts
are designed to support. A platform moves to **validated** only after the smoke
runs below pass on that platform and the date is recorded here.

## Support matrix

| Platform | Status | Window/input | Renderer | Notes |
|---|---|---|---|---|
| Linux X11 | Validated | SDL3 | WebGPU (wgpu) | Primary development path; samples smoke-run here |
| Linux headless | Validated | `Fenix.Platform.Headless` | Fake canvas in tests | Used by the Expecto suites; no display or native assets |
| Linux Wayland | Experimental | SDL3 (SDL-selected backend) | WebGPU (wgpu) | No native Wayland validation; decision tracked by P8.T6 |
| Windows | CI-authored, not executed | SDL3 | WebGPU (wgpu) | CI matrix exists but no runner has executed it yet; DPI/IME/clipboard unverified |
| macOS | CI-authored, not executed | SDL3 | WebGPU (wgpu) | Same caveat; Retina scale and Cmd semantics unverified |
| Android | Validated (arm64-v8a) | `Fenix.Platform.Android` (`SurfaceView` + `Choreographer`) | WebGPU Vulkan (`Fenix.Presentation.WebGPU.Android`) | Validated on `realme RMX5020` (Android 16): Vulkan rendering, FreeType text, touch/fling scroll, `SafeArea` insets, and background/foreground surface recreation |
| iOS | Planned | P8.T7 | WebGPU (planned) | AOT and lifecycle requirements not started |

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
| Linux X11 | 2026-10-21 | All nine suites green; `Sample.Counter`, `Sample.TodoApp`, `Sample.TaskTracker` and `Sample.Http` smoke-run under X11 |
| Linux headless | 2026-10-21 | All nine Expecto suites, including the headless runtime and interaction suites |
| Windows | — | CI authored, never executed |
| macOS | — | CI authored, never executed |
| Wayland | — | SDL backend starts, no native validation |
| Android | 2026-12-10 | `Fenix.Android.slnx` built with 0 warnings/0 errors on `.NET 11.0.100` (API 37); `Sample.Counter.Android` deployed over wireless `adb` and validated live on `realme RMX5020` (Android 16, `arm64-v8a`) with WebGPU Vulkan (`wgpu-native` commit `33133da4` matching `Silk.NET.WebGPU` 2.23.0), FreeType, `Choreographer`, `SafeArea`, touch taps, scrolling, and background/foreground resume |
| Web | 2026-12-26 | `Sample.Counter.Web` published and used in a Chromium browser: clicks, typing with accents, deleting, themes ([web.md](web.md)). No other browser, no phone |
| iOS | — | Not started |

## Services

| Service | Linux X11 | Windows | macOS | Notes |
|---|---|---|---|---|
| Window and lifecycle | Yes | Untested | Untested | `IWindow`, close requests, frame scheduler |
| Pointer and wheel input | Yes | Untested | Untested | Primary/secondary policy lives above the backend |
| Keyboard and text input | Yes | Untested | Untested | IME composition path exists; composition behavior unverified outside Linux |
| Clipboard | Text, HTML, images | Untested | Untested | Text and HTML |
| Cursor changes | Yes | Untested | Untested | `ICursorService` |
| Native file dialogs | Untested | Untested | Untested | `IFileDialogs` over SDL3, `FileDialog` commands; on Linux SDL needs the desktop portal or `zenity`. Android copies the chosen file into the app and saves there (builds, not tried on a device) |
| Tray icon | Untested | Creation tested | Untested | `ITrayHost`, `App.withTray`; clicking it and its menu is not covered by tests |
| Files dropped on the window | Untested | Untested | Untested | `FileDropped`, `App.withDroppedFile` |
| Accessibility bridge | Planned | Planned | Planned | P7.T5/P8.T5 |

## Rendering

The validated path is WebGPU (wgpu-native) presenting into an SDL3 window
(`Fenix.Presentation.WebGPU.Sdl`). Other platforms' surfaces are not validated.
Mobile heads use dedicated presenters (`Fenix.Presentation.WebGPU.Android`).

## Android build and wireless debugging

Android projects live in `Fenix.Android.slnx` so desktop builds (`Fenix.slnx`)
stay isolated from the Android workload.

Prerequisites:

1. Install the `.NET 11` Android workload (`sudo dotnet workload install android`
   or `dotnet workload restore Fenix.Android.slnx` where writeable).
2. Ensure `ANDROID_HOME` points to your Android SDK (for example
   `$HOME/Android/Sdk`) with platform API 36 and NDK installed.
3. Fetch `libwgpu_native.so` (the release pinned in `native/webgpu`) and build `libfreetype.so` for `arm64-v8a` / `x86_64` (requires the Android NDK):

```bash
./scripts/fetch-android-natives.sh
# Or single-ABI for faster device iteration:
ANDROID_ABIS=arm64-v8a ./scripts/fetch-android-natives.sh
```

Build and deploy to a device connected via USB or `adb` wireless debugging:

```bash
export ANDROID_HOME="$HOME/Android/Sdk"
export PATH="$ANDROID_HOME/platform-tools:$PATH"

# Wireless debugging (once paired via `adb pair <ip>:<pair-port>`)
adb connect <ip>:<port>

# Build, install, and run Sample.Counter.Android
dotnet build Fenix.Android.slnx -c Release
dotnet build samples/Sample.Counter.Android/Sample.Counter.Android.fsproj -t:Run -c Release
```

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

- File dialogs on Android build but have not run on a device; saving to a place the user picks is missing.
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
