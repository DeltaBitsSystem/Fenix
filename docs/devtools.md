# Developer tools

Every app that starts with `App.run` (package `Fenix.Desktop`) gets these
tools without extra code. They are designed for a tight loop: change code,
see every state of the UI in a second, without clicking through a window.

```fsharp
open Fenix.Elmish
open Fenix.Desktop

let scenes =
    [ Scene.afterMessages "empty" []
      Scene.afterMessages "streaming" [ Connect "10.0.0.2"; StartStream ]
      Scene.ofModel "error" { initial with Error = Some "Port busy" }
      |> Scene.withSize 480f 320f ]

[<EntryPoint>]
let main _ =
    Program.mkProgram init update view
    |> Program.withSubscription subscribe
    |> App.create "AuroraMic"
    |> App.withSize 960f 640f
    |> App.withTheme (fun model -> model.Theme)
    |> App.withScenes scenes
    |> App.run
```

## Interface scale

`App.withScale (fun model -> model.Scale)` draws the whole UI larger or smaller:
at `1.25f` text, spacing and hit areas grow by a quarter together and stay sharp,
because layout runs in a smaller logical size and the presenter draws it at more
pixels. Values are kept between 0.5 and 3. Viewport scenes keep rendering at the
pixels they cover.

## 3D scene behind the UI

`App.withScene create sync` puts an `ISceneRenderer` behind the window. `create`
receives the window's `GpuDevice`; `sync` receives every new model, on the thread
that renders, so it can bind state to the scene directly. While the scene reports
`WantsNextFrame`, the presenter keeps requesting frames. Snapshots stay UI-only;
to check an animated window, run it with `FENIX_CAPTURE_AT=seconds` and
`FENIX_CAPTURE_PATH=file.png` (and `FENIX_QUIT_AFTER` to close it).

## Scenes and snapshots

A scene is a named model, either given directly (`Scene.ofModel`) or reached by
replaying messages through `update` from `init` (`Scene.afterMessages`;
commands are not run, so scenes are deterministic).

| Command | Effect |
|---|---|
| `dotnet run -- --fenix-snapshots shots` | Render every scene offscreen to `shots/<scene>.png` (2x by default) plus `<scene>.semantics.json` |
| `... --fenix-scale 3` | Device pixels per logical pixel (1-4) |
| `... --fenix-scene stream` | Only scenes whose name contains the text |
| `... --fenix-check` | Compare with the PNGs already in the directory; writes `<scene>.actual.png` and `<scene>.diff.png` (changes in red) and exits 1 on any difference |
| `... --fenix-tolerance 4` | Per-channel difference ignored by `--fenix-check` (default 2) |
| `dotnet run -- --fenix-scenes` | List scene names |

Snapshots use the same measure, layout and paint path as the window, on the
GPU, without SDL or a display server, so they also run in CI and in agent
loops. The semantics JSON lists every element with its role, label, key and
bounds, which is what an AI agent or a test reads instead of pixels.

**Visual regression in CI:** commit `shots/*.png`, then run
`dotnet run -- --fenix-snapshots shots --fenix-check` as a test step.

**Fast iteration loop:** `dotnet watch` rebuilds and reruns on save, so this
re-renders every scene after each edit:

```bash
dotnet watch run -- --fenix-snapshots shots
```

Open the PNGs in any image viewer that reloads on change.

## Live window

| Key / variable | Effect |
|---|---|
| `F12` | Capture the window at device resolution to `captures/<title>-<time>.png` (`FENIX_CAPTURE_DIR` changes the folder) |
| `F3` | Toggle the debug overlay (FPS, frame count, layout time, element count) |
| `FENIX_LOG=info` | Log level: `debug`, `info`, `warn` (default), `error`, `off`; restrict areas with `FENIX_LOG=debug:Layout,Render` |
| `FENIX_QUIT_AFTER=5` | Close the window after 5 seconds (scripted runs, profiling) |
| `FENIX_GPU_ADAPTER=vulkan` | Force a WebGPU backend: `vulkan`, `d3d12`, `metal`, `opengl`. Without it, Windows uses Direct3D 12 when there is one and the rest whatever the runtime prefers |

## Profiling

```bash
FENIX_PROFILE=trace.json FENIX_QUIT_AFTER=10 dotnet run -c Release
```

On exit the app prints p50/p95/max per frame phase (`frame`, `view`,
`toLayout`, `layout`, `paint`, `present`) and the messages with the most
update time, and writes `trace.json` in Chrome trace event format. Open it in
<https://ui.perfetto.dev> to see each frame and each `update` on a timeline.

## Semantic inspection

`dotnet run -- --fenix-inspect report.json [--fenix-size 1280x800]` writes the
semantic tree of the initial state (see `Fenix.Elmish.Inspection`). Prefer
`--fenix-snapshots`, which covers every scene and includes the image.
