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
                  canvas.DrawImage(image, rect 0f 0f 64f 64f, { ImageOptions.Default with Fit = ScaleDown }))
              <| fun frame ->
                  expectPixel frame 32 32 (255, 0, 0, 255) 2
                  expectPixel frame 27 27 (255, 255, 255, 255) 2
                  expectPixel frame 36 36 (255, 255, 255, 255) 2
                  expectPixel frame 5 5 (255, 255, 255, 255) 2

              withFrame 64 64 (fun canvas ->
                  canvas.Clear Color.White
                  canvas.DrawImage(image, rect 0f 0f 64f 64f, { ImageOptions.Default with Fit = Contain }))
              <| fun frame -> expectPixel frame 5 5 (255, 0, 0, 255) 2

              withFrame 64 32 (fun canvas ->
                  canvas.Clear Color.White

                  canvas.DrawImage(
                      ImageHandle(solid 40 0uy 0uy 255uy),
                      rect 0f 0f 64f 32f,
                      { ImageOptions.Default with Fit = ScaleDown }
                  ))
              <| fun frame ->
                  expectPixel frame 32 16 (0, 0, 255, 255) 2
                  expectPixel frame 32 2 (0, 0, 255, 255) 2
                  expectPixel frame 32 29 (0, 0, 255, 255) 2
                  expectPixel frame 5 16 (255, 255, 255, 255) 2
                  expectPixel frame 60 16 (255, 255, 255, 255) 2) ]
