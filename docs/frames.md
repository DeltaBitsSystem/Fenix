# Frames: describe, run, capture, replay

A game describes its frame as a list of passes. Fenix checks the list, makes the textures, runs the passes and times
them. A frame can then be saved to a file and drawn again without the game.

## Describe

```fsharp
type FrameKey = { Width: int; Height: int }

let describe key =
    let targets = SceneTargets.create key.Width key.Height 4
    let picture = FrameTexture.output format key.Width key.Height

    FrameGraph.Create
        [ yield! shadow.Passes drawCasters
          SceneTargets.draw "scene" targets (0.0, 0.0, 0.0) drawScene
          |> FramePass.reading shadow.Received
          yield! output.Prepare(targets.Resolved, targets.Depth)
          output.Present(targets.Resolved, targets.Depth, picture, fun _ _ -> ()) ]

use frames = new FrameRenderer<FrameKey, Picture>(gpu, describe)
frames.Run(encoder, key, target, picture)
```

- The **key** holds what changes the shape of the frame: sizes, optional passes, formats. The frame is described again
  only when the key changes.
- The **frame value** (`Picture` here) is what the passes draw. It is new every frame and costs nothing to pass.
- A pass names what it reads and writes. Attachments count as reads and writes on their own; add
  `FramePass.reading` and `FramePass.writing` for the rest, and `FramePass.binding` to have Fenix build a bind group
  over textures of the frame.

Choose a texture by how long its contents live:

| `FrameTexture` | Contents | Who owns it |
|---|---|---|
| `Transient` | This frame only. Fenix makes it and shares its memory with others that do not overlap | Fenix |
| `Redrawn` | Drawn whole by this frame before anything reads it | you |
| `Kept` | Survive from one frame to the next, so a pass may skip drawing it (`FramePass.onlyWhen`) | you |
| `Output` | The picture of the frame | whoever calls `Run` |

`FrameGraph.Create` answers a `FrameGraphError` for a pass that reads what nobody wrote, reads what it is drawing,
draws something nobody uses, or skips a texture that does not survive. A pass that only draws over what is already
there may always be skipped. `graph.Explain()` prints the passes, the
textures and what is stored. `frames.Stages` has the CPU and GPU time of every stage.

## Draw only what the picture can show

A mesh of three thousand triangles drawn thirty pixels tall costs more than its picture can hold, and multisampling
makes every small triangle dearer. Two functions of `Fenix.Engine.Core` keep a scene near a pixel of detail:

```fsharp
let errors = [| 0f; 0.004f; 0.015f; 0.04f |]
let levels = Array.append [| indices |] (MeshSimplifier.levels positions indices errors[1..])

let scale = DetailLevel.pixelsPerMetre picture.Height camera.FieldOfView distance
let level = levels[DetailLevel.choose 1f errors scale]
```

`MeshSimplifier.levels` answers index buffers over the vertices the mesh already has, so skinning and per-vertex data
need no copy. Texture seams, material borders and open edges stay closed. Errors are in the units of the positions.

## Capture

```bash
FENIX_GPU_CAPTURE=/tmp/frame.fenixframe FENIX_GPU_CAPTURE_FRAME=300 dotnet run --project MyGame
```

Any window drawn by `WebGpuSdlPresenter` answers to these variables; without a number it takes frame 60. From code,
`FrameCapture.next gpu path` takes the next frame shown and `FrameCapture.save path encoder` an offscreen one.

The file is a zip: `frame.json` with the passes, pipelines and draws, `shaders/*.wgsl` as text, and `data/` with what
buffers and textures held before the frame. It contains the game's assets, so treat it like them. A frame of
FootballEngine is about 240 MB and one of StrikeSharp 12 MB. The game stops while the file is written.

## Replay

```bash
dotnet run --project tools/Fenix.Replay -- info frame.fenixframe
```

```bash
dotnet run --project tools/Fenix.Replay -- replay frame.fenixframe out.png --step 7
```

```bash
dotnet run --project tools/Fenix.Replay -- time frame.fenixframe
```

`--step` stops after one step and saves what it drew, depth included.

To try a shader without building the game, unzip the capture, copy a `shaders/*.wgsl` to a folder of its own keeping
that path, edit it, and put `--with` before the command. Files of that folder replace the capture's, so one capture
answers how much each part of a shader costs:

```bash
dotnet run --project tools/Fenix.Replay -- --with changes time frame.fenixframe --frames 60
```

`FrameReplay` does the same from code, for a test that holds a picture or a time.

Limits: contents of multisampled textures and of depth formats with stencil cannot be read back. When a frame depends
on those from an earlier frame, the capture lists them as missing and the replay starts them empty. A capture is read
only by the format version that wrote it.
