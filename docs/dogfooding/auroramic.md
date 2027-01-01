# Dogfooding: AuroraMic on Fenix

AuroraMic (phone as a wireless microphone; desktop server + Android client) is
rebuilt from scratch in `~/Projects/AuroraMicFenix`, consuming Fenix only
through packages and building it with Studio. The Avalonia version in
`~/Projects/AuroraMic` stays the shipping product until this one is better.

Each entry: what happened, why it matters, what changed. Friction that is not
fixed yet stays in **Open**.

## Plan

1. Desktop server on Linux: status, level meter, settings, virtual mic, WAV
   recording. Reuse the UI-free logic (audio, protocol, jitter buffer).
2. Tray icon on Linux.
3. Server on Windows (first real P8.T1 run).
4. Android client (P8.T7 mobile head).

## Log

### 2026-12-04 — Fenix as a library

- Packaging did not exist. Added `scripts/pack-local.sh` and the local feed
  (`docs/packages.md`).
- First clean consumer failed twice:
  - `Fenix.Controls` depends on `Fenix.Terminal` (for `TerminalView`), which
    was not packable. Fixed by publishing `Fenix.Terminal`.
  - Packages required FSharp.Core 10.1.403, newer than the installed SDK's
    implicit 10.1.302, so every new app hit NU1605. Fixed: packages declare
    10.1.300.
- Studio's new desktop project referenced the checkout by absolute path. It now
  references `Fenix.Desktop 0.1.0-dev.*` and writes a `nuget.config`.
- Created the AuroraMic project with
  `Fenix.IDE command project.createDesktop`; it builds in ~3 s and its window
  reaches a healthy event loop from packages (SDL3, wgpu, FreeType, fonts).

### 2026-12-04 — Controls AuroraMic needs

- Elmish had no subscriptions or timers; added `Sub` and `Program.withSubscription`
  (docs/async.md). Runtime dispatch is now thread-safe.
- Added snapshot scenes, `--fenix-check`, F12 capture and `FENIX_PROFILE`
  traces (docs/devtools.md) to iterate on the UI without clicking around.
- Added `Toggle`, `LevelMeter`, vector `Icon`s and SVG path parsing.
- Writing the gallery exposed three gaps, now fixed:
  - Styling text meant building a whole `TextStyle` record. Added partial,
    theme-aware text props.
  - Theme colors in `background`/`border` required the theme in the model.
    Added `themed`.
  - Custom controls could not size themselves (only built-in kinds were
    special-cased in layout). Added `Drawing.withMeasure`.
- Every control test file had its own fake canvas; added `RecordingCanvas`.
- Fantomas 6 could not parse `_.Member`; updated to 7.0.3.

### 2026-12-04 — Desktop server UI ported

- The server logic compiled unchanged after `open Elmish` → `open Fenix.Elmish`
  once Fenix gained Elmish-compatible `Cmd.ofEffect`/`OfAsync`/`OfTask`.
- Nine scenes (first run, waiting, streaming, recording, stalled, settings,
  errors and toasts, no driver, compact window) render in ~1.2 s and match the
  Avalonia screenshots closely.
- Fixed along the way: alpha blended in linear light (translucent tokens came
  out too bright), overlays received no clicks, buttons ignored the theme
  radius, no clipboard/shell commands, no hex colors, stale package restores.
- A token named `background` shadowed the `background` prop; app tokens
  should not reuse prop names.

## Open

- `--fenix-snapshots` should also write a contact sheet of all scenes.
- Tray icon (AuroraMic's `SystemTray` is a stub).

- `project.create` makes a bare console project without Fenix, while
  `project.createDesktop` makes a Fenix app. As a user I picked the wrong one
  first; the plain name should create the Fenix app.
- Every app pulls in the VT emulator because `TerminalView` lives in
  `Fenix.Controls`. Move it next to the terminal or into its own package.
- The generated `Program.fs` hardcodes the title "Fenix App" and 800x600.
- The template writes a minimal `.gitignore` and no git repository.
- SDL3 is a system dependency on Linux and not packaged for Windows/macOS.
- `borderTop`/`borderBottom`/`borderLeft`/`borderRight` set the whole border;
  per-side borders are not supported by paint.
- Built-in controls (`Checkbox`, `Slider`, ...) take the theme as a parameter
  instead of reading the injected one, unlike `Toggle`/`LevelMeter`/`Icon`.
- `Checkbox` draws its mark as an "x" glyph; it should use the check icon.
- Studio icons (`StudioIcon`) are bitmaps; they could move to `Icons`.
- Tray icon: `App.withTray`, not tried on Linux yet.
