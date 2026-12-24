module Fenix.Render.Tests.CanvasContractTests

open System
open Expecto
open Fenix.Core
open Fenix.Render
open Fenix.Render.Testing
open Fenix.Render.WebGPU

let private style size =
    { FontFamily = "Inter"
      Size = size
      Color = Color.rgb 0uy 0uy 0uy
      Bold = false
      Italic = false }

let private line (x0: float32) (y0: float32) (x1: float32) (y1: float32) =
    let builder = PathBuilder()
    builder.MoveTo(x0, y0)
    builder.LineTo(x1, y1)
    builder.Build()

let private runLength (run: Point[]) =
    let mutable total = 0f

    for index in 1 .. run.Length - 1 do
        let dx = run[index].X - run[index - 1].X
        let dy = run[index].Y - run[index - 1].Y
        total <- total + sqrt (dx * dx + dy * dy)

    total

let private gpuEnabled () =
    Environment.GetEnvironmentVariable("FENIX_GPU_REQUIRED") = "1"
    || Environment.GetEnvironmentVariable("FENIX_GPU_SMOKE") = "1"

/// Rows holding at least one dark pixel, top to bottom.
let private inkRows width height (pixels: byte[]) =
    [ for y in 0 .. height - 1 do
          let mutable dark = false

          for x in 0 .. width - 1 do
              if pixels[(y * width + x) * 4] < 128uy then
                  dark <- true

          if dark then
              y ]

let private textTests =
    testList
        "DrawText contract"
        [ test "the recorded origin is the baseline" {
              let canvas = RecordingCanvas()
              (canvas :> ICanvas).DrawText("Hi", { X = 4f; Y = 30f }, style 20f)

              match canvas.Ops with
              | [ OpText("Hi", origin, _) ] -> Expect.equal origin { X = 4f; Y = 30f } "the origin is kept as given"
              | other -> failtestf "Expected one text op, got %A" other
          }

          test "drawTopLeft offsets the top of the line box by the measured baseline" {
              let canvas = RecordingCanvas()
              CanvasText.drawTopLeft canvas "Hi" { X = 4f; Y = 10f } (style 20f)

              match canvas.Ops with
              | [ OpText(_, origin, _) ] -> Expect.equal origin { X = 4f; Y = 10f + 16f } "top + 0.8 * size"
              | other -> failtestf "Expected one text op, got %A" other
          }

          test "drawCentered centers the line box in the bounds" {
              let canvas = RecordingCanvas()

              CanvasText.drawCentered
                  canvas
                  "Hi"
                  { X = 0f
                    Y = 0f
                    Width = 100f
                    Height = 40f }
                  (style 20f)

              match canvas.Ops with
              | [ OpText(_, origin, _) ] ->
                  Expect.floatClose Accuracy.medium (float origin.X) 38.0 "(100 - 24) / 2"
                  Expect.floatClose Accuracy.medium (float origin.Y) 26.0 "(40 - 20) / 2 + 16"
              | other -> failtestf "Expected one text op, got %A" other
          }

          test "the WebGPU renderer sits glyph ink on the baseline" {
              if not (gpuEnabled ()) then
                  Tests.skiptest "Set FENIX_GPU_SMOKE=1 to check the GPU text contract."

              let width, height, pixels =
                  CanvasCapture.renderPixels 64 48 1f (Color.rgb 255uy 255uy 255uy) (fun canvas ->
                      canvas.DrawText("H", { X = 8f; Y = 30f }, style 20f))

              let rows = inkRows width height pixels
              Expect.isNonEmpty rows "the glyph drew"
              Expect.isTrue (abs (List.max rows - 29) <= 1) $"ink ends on the baseline row, got {List.max rows}"
              Expect.isTrue (List.min rows >= 10 && List.min rows < 20) $"a capital rises above it, got {List.min rows}"
          }

          test "a picture on a transparent background keeps it, with straight colour in what shows through" {
              if not (gpuEnabled ()) then
                  Tests.skiptest "Set FENIX_GPU_SMOKE=1 to check offscreen transparency."

              let width, _, pixels =
                  CanvasCapture.renderPixels 32 16 1f Color.Transparent (fun canvas ->
                      let left: Rect =
                          { X = 0f
                            Y = 0f
                            Width = 8f
                            Height = 16f }

                      canvas.DrawRect(left, Some { Color = Color.rgb 200uy 100uy 50uy }, None)

                      canvas.DrawRect(
                          { left with X = 12f },
                          Some { Color = (Color.rgb 200uy 100uy 50uy).WithOpacity 0.5f },
                          None
                      ))

              let at x channel =
                  int pixels[(8 * width + x) * 4 + channel]

              Expect.equal (at 28 3) 0 "nothing was drawn there"
              Expect.equal (at 4 3) 255 "a solid fill is solid"
              Expect.isTrue (abs (at 16 3 - 128) <= 2) $"half covered, got {at 16 3}"

              for channel, expected in [ 0, 200; 1, 100; 2, 50 ] do
                  Expect.isTrue (abs (at 16 channel - expected) <= 3) $"its colour is not darkened, got {at 16 channel}"
          }

          test "drawTopLeft keeps WebGPU ink inside the line box" {
              if not (gpuEnabled ()) then
                  Tests.skiptest "Set FENIX_GPU_SMOKE=1 to check the GPU text contract."

              let mutable metrics = Unchecked.defaultof<TextMetrics>

              let width, height, pixels =
                  CanvasCapture.renderPixels 64 48 1f (Color.rgb 255uy 255uy 255uy) (fun canvas ->
                      metrics <- canvas.MeasureText("Hg", style 20f)
                      CanvasText.drawTopLeft canvas "Hg" { X = 8f; Y = 6f } (style 20f))

              let rows = inkRows width height pixels
              Expect.isTrue (List.min rows >= 6) "nothing above the box top"
              Expect.isTrue (float32 (List.max rows) <= 6f + metrics.Height) "descenders stay inside the box"
          } ]

let private dashTests =
    testList
        "Dashed strokes"
        [ test "an even pattern splits a line into on runs" {
              let points = [| { X = 0f; Y = 0f }; { X = 100f; Y = 0f } |]
              let runs = PathTessellator.dashRuns points false [| 10f; 5f |] 0f |> Option.get
              Expect.hasLength runs 7 "0-10, 15-25 ... 90-100"
              Expect.equal runs[0] [| { X = 0f; Y = 0f }; { X = 10f; Y = 0f } |] "the first dash"
              Expect.equal runs[6].[0] { X = 90f; Y = 0f } "the last dash starts at 90"
          }

          test "the offset shifts the pattern start" {
              let points = [| { X = 0f; Y = 0f }; { X = 100f; Y = 0f } |]
              let runs = PathTessellator.dashRuns points false [| 10f; 5f |] 5f |> Option.get
              Expect.floatClose Accuracy.medium (float (runLength runs[0])) 5.0 "the first dash is half used"
          }

          test "an odd pattern repeats once" {
              let points = [| { X = 0f; Y = 0f }; { X = 100f; Y = 0f } |]
              let runs = PathTessellator.dashRuns points false [| 10f |] 0f |> Option.get
              Expect.hasLength runs 5 "10 on, 10 off"
          }

          test "a pattern without length draws the plain stroke" {
              let points = [| { X = 0f; Y = 0f }; { X = 100f; Y = 0f } |]
              Expect.isNone (PathTessellator.dashRuns points false [| 0f; 0f |] 0f) "nothing to dash"
              Expect.isNone (PathTessellator.dashRuns points false [| 5f; -1f |] 0f) "negative lengths are rejected"
          }

          test "dashes cross corners and wrap around closed contours" {
              let square =
                  [| { X = 0f; Y = 0f }
                     { X = 100f; Y = 0f }
                     { X = 100f; Y = 100f }
                     { X = 0f; Y = 100f } |]

              let runs = PathTessellator.dashRuns square true [| 25f; 25f |] 10f |> Option.get
              Expect.hasLength runs 8 "the wrapped dash joins the first"

              for run in runs do
                  Expect.floatClose Accuracy.medium (float (runLength run)) 25.0 "every dash is whole"

              Expect.isTrue (runs |> List.exists (fun run -> run.Length = 3)) "a dash bends around a corner"
          }

          test "a dashed stroke leaves the gaps empty" {
              let options = PathStrokeOptions.Dashed [| 10f; 10f |]
              let mesh = PathTessellator.strokeWith options (line 0f 0f 100f 0f) 4f 0.25f

              Expect.equal mesh.TriangleCount 10 "five butt-capped quads"

              Expect.isFalse
                  (mesh.Vertices |> Array.exists (fun v -> v.Px > 10.01f && v.Px < 19.99f))
                  "no geometry in the first gap"
          }

          test "the recording canvas keeps stroke options" {
              let canvas = RecordingCanvas()
              let options = PathStrokeOptions.Dashed [| 4f; 2f |]

              CanvasPaths.drawPathStroked
                  canvas
                  (line 0f 0f 10f 0f)
                  None
                  { Width = 1f
                    Color = Color.rgb 0uy 0uy 0uy }
                  options

              Expect.equal canvas.StrokeOptions [ options ] "the dash pattern is recorded"
              Expect.hasLength canvas.Paths 1 "it still counts as a path"
          }

          test "the WebGPU renderer draws dashes with gaps" {
              if not (gpuEnabled ()) then
                  Tests.skiptest "Set FENIX_GPU_SMOKE=1 to check GPU dashes."

              let width, _, pixels =
                  CanvasCapture.renderPixels 64 16 1f (Color.rgb 255uy 255uy 255uy) (fun canvas ->
                      CanvasPaths.drawPathStroked
                          canvas
                          (line 2f 8f 62f 8f)
                          None
                          { Width = 4f
                            Color = Color.rgb 0uy 0uy 0uy }
                          (PathStrokeOptions.Dashed [| 10f; 10f |]))

              let dark x = pixels[(8 * width + x) * 4] < 128uy
              Expect.isTrue (dark 6) "inside the first dash"
              Expect.isFalse (dark 17) "inside the first gap"
              Expect.isTrue (dark 27) "inside the second dash"
          } ]

let tests = testList "Canvas contracts" [ textTests; dashTests ]
