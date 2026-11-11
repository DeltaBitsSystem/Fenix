module Fenix.Render.Tests.RendererDefectTests

open System
open Expecto
open Fenix.Core
open Fenix.Gpu
open Fenix.Render
open Fenix.Render.WebGPU
open Silk.NET.WebGPU
open Fenix.Render.Tests.Golden

let private rect x y w h : Rect = { X = x; Y = y; Width = w; Height = h }
let private fill color : FillStyle option = Some { Color = color }

let private withFrame width height paint check =
    let gpu =
        try
            Some(GpuDevice.Create())
        with ex ->
            if
                Environment.GetEnvironmentVariable("FENIX_GPU_REQUIRED") = "1"
                || Environment.GetEnvironmentVariable("FENIX_GPU_SMOKE") = "1"
            then
                reraise ()
            else
                None

    match gpu with
    | None -> Expecto.Tests.skiptest "WebGPU is unavailable."
    | Some gpu ->
        use gpu = gpu
        use renderer = new WebGpuUiRenderer(gpu, TextureFormat.Rgba8Unorm)
        let frame = Golden.render gpu renderer 1f width height paint
        Expect.isEmpty (gpu.TakeValidationErrors()) "no validation errors"
        check frame

let private pixel (frame: Frame) x y =
    let o = (y * frame.Width + x) * 4
    int frame.Pixels[o], int frame.Pixels[o + 1], int frame.Pixels[o + 2], int frame.Pixels[o + 3]

let private expectPixel (frame: Frame) x y (er, eg, eb, ea) tolerance =
    let r, g, b, a = pixel frame x y

    let ok =
        abs (r - er) <= tolerance
        && abs (g - eg) <= tolerance
        && abs (b - eb) <= tolerance
        && abs (a - ea) <= tolerance

    Expect.isTrue ok $"pixel ({x},{y}) was ({r},{g},{b},{a}), expected ({er},{eg},{eb},{ea}) +-{tolerance}"

let private solid size r g b : ImageData =
    { Width = size
      Height = size
      Pixels = Array.init (size * size * 4) (fun i -> [| r; g; b; 255uy |][i % 4]) }

let tests =
    testList
        "Fenix.Render.Defects"
        [ testCase "ImageFit.ScaleDown never upscales and Contain does" (fun _ ->
              let image = ImageHandle(solid 8 255uy 0uy 0uy)

              withFrame 64 64 (fun canvas ->
                  canvas.Clear Color.White

                  canvas.DrawImage(
                      image,
                      rect 0f 0f 64f 64f,
                      { ImageOptions.Default with
                          Fit = ScaleDown }
                  ))
              <| fun frame ->
                  expectPixel frame 32 32 (255, 0, 0, 255) 2
                  expectPixel frame 27 27 (255, 255, 255, 255) 2
                  expectPixel frame 36 36 (255, 255, 255, 255) 2
                  expectPixel frame 5 5 (255, 255, 255, 255) 2

              withFrame 64 64 (fun canvas ->
                  canvas.Clear Color.White

                  canvas.DrawImage(
                      image,
                      rect 0f 0f 64f 64f,
                      { ImageOptions.Default with
                          Fit = Contain }
                  ))
              <| fun frame -> expectPixel frame 5 5 (255, 0, 0, 255) 2

              withFrame 64 32 (fun canvas ->
                  canvas.Clear Color.White

                  canvas.DrawImage(
                      ImageHandle(solid 40 0uy 0uy 255uy),
                      rect 0f 0f 64f 32f,
                      { ImageOptions.Default with
                          Fit = ScaleDown }
                  ))
              <| fun frame ->
                  expectPixel frame 32 16 (0, 0, 255, 255) 2
                  expectPixel frame 32 2 (0, 0, 255, 255) 2
                  expectPixel frame 32 29 (0, 0, 255, 255) 2
                  expectPixel frame 5 16 (255, 255, 255, 255) 2
                  expectPixel frame 60 16 (255, 255, 255, 255) 2)

          testCase "Linear gradients are smooth and start at the first stop" (fun _ ->
              let gradient direction stops =
                  { Direction = direction
                    Stops = stops |> Array.map (fun (offset, color) -> { Color = color; Offset = offset }) }

              let red = Color.rgb 255uy 0uy 0uy
              let blue = Color.rgb 0uy 0uy 255uy

              withFrame 64 64 (fun canvas ->
                  canvas.Clear Color.White
                  canvas.DrawRectGradient(rect 0f 0f 64f 64f, gradient ToBottom [| 0f, red; 1f, blue |], None))
              <| fun frame ->
                  let r0, _, b0, _ = pixel frame 32 1
                  let r1, _, b1, _ = pixel frame 32 62
                  Expect.isGreaterThan r0 240 "top is the first stop"
                  Expect.isGreaterThan b1 240 "bottom is the last stop"
                  Expect.isLessThan b0 15 "top has little blue"
                  Expect.isLessThan r1 15 "bottom has little red"

                  let distinct =
                      [ 0..63 ]
                      |> List.map (fun y -> let r, _, _, _ = pixel frame 32 y in r)
                      |> List.distinct

                  Expect.isGreaterThan distinct.Length 40 "a smooth ramp has many distinct levels"

                  let steps =
                      [ 3..61 ]
                      |> List.map (fun y ->
                          let a, _, _, _ = pixel frame 32 (y - 1)
                          let b, _, _, _ = pixel frame 32 y
                          abs (a - b))

                  Expect.isLessThanOrEqual (List.max steps) 8 "neighbouring rows differ by a small step"

              withFrame 64 64 (fun canvas ->
                  canvas.Clear Color.White
                  canvas.DrawRectGradient(rect 0f 0f 64f 64f, gradient ToRight [| 0f, red; 1f, blue |], None))
              <| fun frame ->
                  expectPixel frame 1 32 (252, 0, 3, 255) 8
                  expectPixel frame 62 32 (3, 0, 252, 255) 8

              withFrame 64 64 (fun canvas ->
                  canvas.Clear Color.White
                  canvas.DrawRectGradient(rect 0f 0f 64f 64f, gradient ToTop [| 0f, red; 1f, blue |], None))
              <| fun frame ->
                  expectPixel frame 32 62 (252, 0, 3, 255) 8
                  expectPixel frame 32 1 (3, 0, 252, 255) 8

              withFrame 64 64 (fun canvas ->
                  canvas.Clear Color.White
                  canvas.DrawRectGradient(rect 0f 0f 64f 64f, gradient ToBottomRight [| 0f, red; 1f, blue |], None))
              <| fun frame ->
                  let r0, _, _, _ = pixel frame 2 2
                  let _, _, b1, _ = pixel frame 61 61
                  Expect.isGreaterThan r0 235 "top left is the first stop"
                  Expect.isGreaterThan b1 235 "bottom right is the last stop"

              withFrame 90 20 (fun canvas ->
                  canvas.Clear Color.White

                  canvas.DrawRectGradient(
                      rect 0f 0f 90f 20f,
                      gradient
                          ToRight
                          [| 0f, Color.rgb 255uy 0uy 0uy
                             0.5f, Color.rgb 0uy 255uy 0uy
                             1f, Color.rgb 0uy 0uy 255uy |],
                      None
                  ))
              <| fun frame ->
                  expectPixel frame 45 10 (0, 255, 0, 255) 12
                  expectPixel frame 22 10 (128, 128, 0, 255) 14
                  expectPixel frame 67 10 (0, 128, 128, 255) 14
                  let r, g, b, _ = pixel frame 44 10
                  let r2, g2, b2, _ = pixel frame 46 10
                  Expect.isLessThan (abs (r - r2) + abs (g - g2) + abs (b - b2)) 20 "no seam at the middle stop"

              withFrame 90 20 (fun canvas ->
                  canvas.Clear Color.White

                  canvas.DrawRectGradient(
                      rect 0f 0f 90f 20f,
                      gradient
                          ToRight
                          [| 0f, Color.rgb 255uy 0uy 0uy
                             0.5f, Color.rgb 255uy 0uy 0uy
                             0.5f, Color.rgb 0uy 0uy 255uy
                             1f, Color.rgb 0uy 0uy 255uy |],
                      None
                  ))
              <| fun frame ->
                  expectPixel frame 20 10 (255, 0, 0, 255) 2
                  expectPixel frame 70 10 (0, 0, 255, 255) 2

              withFrame 64 64 (fun canvas ->
                  canvas.Clear Color.White

                  canvas.DrawRoundedRectGradient(
                      rect 0f 0f 64f 64f,
                      24f,
                      gradient ToBottom [| 0f, red; 1f, blue |],
                      None
                  ))
              <| fun frame ->
                  expectPixel frame 0 0 (255, 255, 255, 255) 2
                  expectPixel frame 63 63 (255, 255, 255, 255) 2
                  let r, _, _, _ = pixel frame 32 2
                  Expect.isGreaterThan r 230 "rounded body is filled")

          testCase "Shadows are soft Gaussian falloffs honouring blur, offset and spread" (fun _ ->
              let luma frame x y =
                  let r, _, _, _ = pixel frame x y
                  r

              withFrame 120 100 (fun canvas ->
                  canvas.Clear Color.White

                  canvas.DrawRectShadow(
                      rect 40f 30f 40f 30f,
                      Shadow.Drop(0f, 0f, 16f, Color.rgb 0uy 0uy 0uy),
                      None,
                      None
                  ))
              <| fun frame ->
                  Expect.isLessThan (luma frame 60 45) 30 "inside the box the shadow is nearly opaque"
                  let edge = luma frame 40 45
                  Expect.isTrue (edge > 100 && edge < 160) $"the edge is about half covered, was {edge}"
                  Expect.isGreaterThan (luma frame 4 45) 250 "far outside the blur radius is untouched"

                  let ramp = [ 10..40 ] |> List.map (fun x -> luma frame x 45)
                  Expect.isTrue (List.pairwise ramp |> List.forall (fun (a, b) -> b <= a + 1)) "the ramp is monotonic"
                  Expect.isGreaterThan (ramp |> List.distinct |> List.length) 18 "the ramp has many levels, not bands"

                  let steps = List.pairwise ramp |> List.map (fun (a, b) -> abs (a - b))
                  Expect.isLessThan (List.max steps) 20 "no hard bands"

              withFrame 120 100 (fun canvas ->
                  canvas.Clear Color.White

                  canvas.DrawRectShadow(
                      rect 40f 30f 40f 30f,
                      Shadow.Drop(20f, 0f, 8f, Color.rgb 0uy 0uy 0uy),
                      None,
                      None
                  ))
              <| fun frame ->
                  Expect.isGreaterThan (luma frame 30 45) 235 "an offset shadow leaves the left side clean"
                  Expect.isLessThan (luma frame 85 45) 30 "an offset shadow lands on the right"

              withFrame 120 100 (fun canvas ->
                  canvas.Clear Color.White

                  canvas.DrawRectShadow(
                      rect 40f 30f 40f 30f,
                      { Shadow.Drop(0f, 0f, 4f, Color.rgb 0uy 0uy 0uy) with
                          Spread = 10f },
                      None,
                      None
                  ))
              <| fun frame ->
                  Expect.isLessThan (luma frame 33 45) 30 "spread grows the opaque area"
                  Expect.isGreaterThan (luma frame 20 45) 235 "spread plus blur ends before the margin"

              withFrame 120 100 (fun canvas ->
                  canvas.Clear Color.White

                  canvas.DrawRoundedRectShadow(
                      rect 40f 30f 40f 30f,
                      14f,
                      Shadow.Drop(0f, 0f, 6f, Color.rgb 0uy 0uy 0uy),
                      None,
                      None
                  ))
              <| fun frame ->
                  Expect.isGreaterThan
                      (luma frame 41 31)
                      (luma frame 41 45 + 40)
                      "the rounded corner is lighter than the straight edge"

              withFrame 120 100 (fun canvas ->
                  canvas.Clear Color.White

                  canvas.DrawRectShadow(
                      rect 40f 30f 40f 30f,
                      Shadow.Drop(0f, 0f, 0f, Color.rgb 0uy 0uy 0uy),
                      None,
                      None
                  ))
              <| fun frame ->
                  expectPixel frame 60 45 (0, 0, 0, 255) 2
                  expectPixel frame 36 45 (255, 255, 255, 255) 2) ]
