module Fenix.Render.Tests.GoldenTests

open System
open Expecto
open Fenix.Core
open Fenix.Gpu
open Fenix.Render
open Fenix.Render.WebGPU
open Silk.NET.WebGPU
open Fenix.Render.Tests.Golden

let private rect x y w h : Rect = { X = x; Y = y; Width = w; Height = h }

let private pt x y : Point = { X = x; Y = y }
let private fill color : FillStyle option = Some { Color = color }

let private stroke width color : StrokeStyle option = Some { Width = width; Color = color }

let private text family size color : TextStyle =
    { FontFamily = family
      Size = size
      Color = color
      Bold = false
      Italic = false }

let private rgb = Color.rgb
let private rgba = Color.rgba

let private tryGpu () =
    try
        Some(GpuDevice.Create())
    with ex ->
        if
            Environment.GetEnvironmentVariable("FENIX_GPU_REQUIRED") = "1"
            || Environment.GetEnvironmentVariable("FENIX_GPU_SMOKE") = "1"
        then
            reraise ()
        else
            printfn "WebGPU is unavailable in this environment: %s" ex.Message
            None

let private renderScene scale width height paint =
    match tryGpu () with
    | None -> None
    | Some gpu ->
        use gpu = gpu
        use renderer = new WebGpuUiRenderer(gpu, TextureFormat.Rgba8Unorm)
        let frame = Golden.render gpu renderer scale width height paint
        Expect.isEmpty (gpu.TakeValidationErrors()) "golden scene must not produce validation errors"
        Some frame

let private scene name tolerance scale width height paint =
    testCase name (fun _ ->
        match renderScene scale width height paint with
        | None -> Expecto.Tests.skiptest "WebGPU is unavailable."
        | Some frame -> Golden.check name tolerance frame)

let private strict = Golden.defaultTolerance
let private loose = { Channel = 16; MaxRatio = 0.02 }

let private pattern width height : ImageData =
    let pixels = Array.zeroCreate (width * height * 4)

    for y in 0 .. height - 1 do
        for x in 0 .. width - 1 do
            let o = (y * width + x) * 4
            let cell = ((x / 4) + (y / 4)) % 2 = 0
            pixels[o] <- byte (x * 255 / (width - 1))
            pixels[o + 1] <- byte (y * 255 / (height - 1))
            pixels[o + 2] <- if cell then 220uy else 40uy
            pixels[o + 3] <- 255uy

    { Width = width
      Height = height
      Pixels = pixels }

let private backdropBands (canvas: ICanvas) width height =
    canvas.Clear(rgb 24uy 28uy 40uy)

    for i in 0..7 do
        let shade = byte (60 + i * 20)

        canvas.DrawRect(
            rect (float32 (i * width / 8)) 0f (float32 (width / 8)) (float32 height),
            fill (rgb shade 90uy 200uy),
            None
        )

let private starPath fillRule =
    let builder = PathBuilder(fillRule)
    builder.MoveTo(50f, 4f)
    builder.LineTo(82f, 96f)
    builder.LineTo(4f, 38f)
    builder.LineTo(96f, 38f)
    builder.LineTo(18f, 96f)
    builder.Close()
    builder.Build()

let private nestedSquares fillRule =
    let builder = PathBuilder(fillRule)
    builder.MoveTo(10f, 10f)
    builder.LineTo(90f, 10f)
    builder.LineTo(90f, 90f)
    builder.LineTo(10f, 90f)
    builder.Close()
    builder.MoveTo(30f, 30f)
    builder.LineTo(70f, 30f)
    builder.LineTo(70f, 70f)
    builder.LineTo(30f, 70f)
    builder.Close()
    builder.Build()

let private zigzag =
    let builder = PathBuilder()
    builder.MoveTo(10f, 60f)
    builder.LineTo(40f, 10f)
    builder.LineTo(70f, 60f)
    builder.LineTo(100f, 10f)
    builder.Build()

let private curve =
    let builder = PathBuilder()
    builder.MoveTo(10f, 80f)
    builder.CubicTo(pt 30f 0f, pt 70f 0f, pt 90f 80f)
    builder.Build()

let private shapes (canvas: ICanvas) =
    canvas.Clear(rgb 245uy 245uy 250uy)
    canvas.DrawRect(rect 10f 10f 80f 50f, fill (rgb 220uy 60uy 60uy), None)
    canvas.DrawRect(rect 100f 10f 80f 50f, None, stroke 4f (rgb 30uy 90uy 200uy))
    canvas.DrawRect(rect 190f 10f 80f 50f, fill (rgb 250uy 220uy 90uy), stroke 3f (rgb 90uy 60uy 0uy))
    canvas.DrawRoundedRect(rect 10f 70f 80f 50f, 12f, fill (rgb 60uy 170uy 100uy), None)
    canvas.DrawRoundedRect(rect 100f 70f 80f 50f, 25f, None, stroke 3f (rgb 120uy 40uy 160uy))

    canvas.DrawRoundedRect(rect 190f 70f 80f 50f, 8f, fill (rgba 20uy 20uy 20uy 128uy), stroke 2f (rgb 0uy 0uy 0uy))

    canvas.DrawLine(pt 10f 135f, pt 270f 135f, { Width = 1f; Color = rgb 0uy 0uy 0uy })

    canvas.DrawLine(
        pt 10f 145f,
        pt 270f 175f,
        { Width = 3f
          Color = rgb 200uy 80uy 0uy }
    )

let private gradientsAndShadows (canvas: ICanvas) =
    canvas.Clear(rgb 235uy 238uy 245uy)

    let g direction a b =
        { Direction = direction
          Stops = [| { Color = a; Offset = 0f }; { Color = b; Offset = 1f } |] }

    canvas.DrawRectGradient(rect 10f 10f 90f 60f, g ToBottom (rgb 255uy 80uy 80uy) (rgb 80uy 80uy 255uy), None)

    canvas.DrawRectGradient(
        rect 110f 10f 90f 60f,
        g ToRight (rgb 20uy 200uy 120uy) (rgb 250uy 240uy 60uy),
        stroke 2f (rgb 0uy 0uy 0uy)
    )

    canvas.DrawRoundedRectGradient(
        rect 210f 10f 90f 60f,
        16f,
        g ToBottomRight (rgb 255uy 255uy 255uy) (rgb 30uy 30uy 90uy),
        None
    )

    let threeStops =
        { Direction = ToRight
          Stops =
            [| { Color = rgb 255uy 0uy 0uy
                 Offset = 0f }
               { Color = rgb 255uy 255uy 0uy
                 Offset = 0.5f }
               { Color = rgb 0uy 0uy 255uy
                 Offset = 1f } |] }

    canvas.DrawRoundedRectGradient(rect 10f 80f 290f 24f, 6f, threeStops, None)

    canvas.DrawRectShadow(
        rect 20f 130f 80f 50f,
        Shadow.Drop(4f, 6f, 12f, rgba 0uy 0uy 0uy 140uy),
        fill Color.White,
        None
    )

    canvas.DrawRoundedRectShadow(
        rect 130f 130f 80f 50f,
        14f,
        Shadow.Drop(0f, 8f, 18f, rgba 30uy 30uy 160uy 160uy),
        fill Color.White,
        None
    )

    canvas.DrawRoundedRectShadow(
        rect 235f 130f 60f 50f,
        10f,
        { Shadow.Drop(0f, 0f, 10f, rgba 220uy 40uy 40uy 200uy) with
            Spread = 4f },
        fill (rgb 250uy 250uy 250uy),
        stroke 1f (rgb 120uy 120uy 120uy)
    )

let private textScene (canvas: ICanvas) =
    canvas.Clear Color.White
    let mutable y = 20f

    for family in [ "Inter"; "JetBrains Mono" ] do
        for size in [ 10f; 12f; 14f; 18f; 24f ] do
            canvas.DrawText($"{family} {size}pt: Fenix 0123 {{}}[]", pt 8f y, text family size (rgb 20uy 20uy 30uy))
            y <- y + size + 6f

    canvas.DrawText("Colored text", pt 8f (y + 10f), text "Inter" 20f (rgb 200uy 40uy 40uy))

    canvas.DrawText(
        "Bold italic",
        pt 160f (y + 10f),
        { text "Inter" 20f (rgb 20uy 100uy 200uy) with
            Bold = true
            Italic = true }
    )

let private imageScene (canvas: ICanvas) =
    canvas.Clear(rgb 40uy 40uy 50uy)
    let image = ImageHandle(pattern 32 16)

    let draw x y w h options =
        canvas.DrawImage(image, rect x y w h, options)

    draw 8f 8f 64f 64f ImageOptions.Default

    draw
        80f
        8f
        64f
        64f
        { ImageOptions.Default with
            Fit = ImageFit.Contain }

    draw
        152f
        8f
        64f
        64f
        { ImageOptions.Default with
            Fit = ImageFit.Cover }

    draw
        224f
        8f
        64f
        64f
        { ImageOptions.Default with
            Fit = ImageFit.ScaleDown }

    draw
        8f
        80f
        64f
        64f
        { ImageOptions.Default with
            Source = Some(rect 0f 0f 16f 8f) }

    draw
        80f
        80f
        64f
        64f
        { ImageOptions.Default with
            CornerRadius = 20f }

    draw
        152f
        80f
        64f
        64f
        { ImageOptions.Default with
            Tint = rgb 255uy 200uy 80uy }

    draw
        224f
        80f
        64f
        64f
        { ImageOptions.Default with
            Opacity = 0.4f }

    draw
        8f
        152f
        64f
        64f
        { ImageOptions.Default with
            Source = Some(rect 8f 4f 16f 8f)
            CornerRadius = 12f
            Fit = ImageFit.Cover }

let private pathScene (canvas: ICanvas) =
    canvas.Clear(rgb 250uy 250uy 245uy)

    let at x y draw =
        canvas.PushTransform(Matrix3x2.CreateTranslation(x, y))
        draw ()
        canvas.PopTransform()

    at 0f 0f (fun () -> canvas.DrawPath(starPath NonZero, fill (rgb 220uy 80uy 60uy), stroke 2f (rgb 60uy 0uy 0uy)))

    at 110f 0f (fun () -> canvas.DrawPath(starPath EvenOdd, fill (rgb 60uy 120uy 220uy), stroke 2f (rgb 0uy 0uy 60uy)))

    at 220f 0f (fun () -> canvas.DrawPath(Path.Circle(pt 50f 50f, 40f), fill (rgb 80uy 190uy 120uy), None))

    at 330f 110f (fun () -> canvas.DrawPath(nestedSquares EvenOdd, fill (rgb 200uy 120uy 20uy), None))

    at 330f 0f (fun () -> canvas.DrawPath(nestedSquares NonZero, fill (rgb 20uy 120uy 200uy), None))

    let dark = rgb 30uy 30uy 40uy
    let joins = [ LineJoin.Miter; LineJoin.Round; LineJoin.Bevel ]
    let caps = [ LineCap.Butt; LineCap.Round; LineCap.Square ]

    for i in 0..2 do
        at (float32 i * 110f) 110f (fun () ->
            CanvasPaths.drawPathStroked
                canvas
                zigzag
                None
                { Width = 12f; Color = dark }
                { PathStrokeOptions.Default with
                    Join = joins[i]
                    Cap = caps[i] })

    at 0f 190f (fun () ->
        CanvasPaths.drawPathStroked
            canvas
            curve
            None
            { Width = 8f
              Color = rgb 200uy 60uy 140uy }
            PathStrokeOptions.Default)

    at 110f 190f (fun () ->
        CanvasPaths.drawPathStroked
            canvas
            zigzag
            None
            { Width = 12f
              Color = rgb 60uy 60uy 200uy }
            { PathStrokeOptions.Default with
                Join = LineJoin.Miter
                Cap = LineCap.Butt
                MiterLimit = 1f })

let private layerScene (canvas: ICanvas) =
    backdropBands canvas 320 240

    let square x y color =
        canvas.DrawRect(rect x y 50f 50f, fill color, None)

    canvas.PushLayer
        { LayerOptions.Default with
            Opacity = 0.5f }

    square 10f 10f (rgb 255uy 60uy 60uy)
    square 40f 30f (rgb 60uy 255uy 60uy)
    canvas.PopLayer()

    canvas.PushLayer
        { LayerOptions.Default with
            Clip = Some(rect 100f 10f 40f 40f) }

    canvas.DrawRoundedRect(rect 95f 5f 70f 70f, 20f, fill (rgb 250uy 200uy 40uy), None)
    canvas.PopLayer()

    canvas.PushLayer
        { LayerOptions.Default with
            BlendMode = Additive }

    square 170f 10f (rgb 200uy 40uy 40uy)
    square 195f 30f (rgb 40uy 200uy 40uy)
    canvas.PopLayer()

    canvas.PushLayer
        { LayerOptions.Default with
            BlendMode = Multiply }

    canvas.DrawRect(rect 10f 90f 75f 70f, fill (rgb 255uy 200uy 100uy), None)
    square 35f 110f (rgb 100uy 200uy 255uy)
    canvas.PopLayer()

    canvas.PushLayer
        { LayerOptions.Default with
            BlendMode = Screen }

    canvas.DrawRect(rect 100f 90f 75f 70f, fill (rgb 200uy 100uy 100uy), None)
    square 125f 110f (rgb 100uy 100uy 200uy)
    canvas.PopLayer()

    canvas.PushLayer
        { LayerOptions.Default with
            BlurRadius = 6f }

    canvas.DrawRoundedRect(rect 190f 90f 60f 60f, 12f, fill (rgb 255uy 255uy 255uy), None)
    canvas.PopLayer()

    canvas.PushLayer
        { LayerOptions.Default with
            BackdropBlur = 8f
            Clip = Some(rect 20f 170f 120f 50f) }

    canvas.PopLayer()

    canvas.DrawRoundedRect(rect 160f 170f 120f 50f, 10f, fill (rgba 255uy 255uy 255uy 90uy), stroke 1f Color.White)

let private dpiScene (canvas: ICanvas) =
    canvas.Clear Color.White
    canvas.DrawRoundedRect(rect 8f 8f 100f 40f, 8f, fill (rgb 60uy 120uy 220uy), stroke 1f (rgb 20uy 40uy 100uy))
    canvas.DrawText("Scale 2x", pt 16f 34f, text "Inter" 14f Color.White)
    canvas.DrawLine(pt 8f 60f, pt 108f 60f, { Width = 1f; Color = Color.Black })

let tests =
    testList
        "Fenix.Render.Golden"
        [ scene "shapes" strict 1f 280 190 shapes
          scene "gradients-shadows" strict 1f 310 190 gradientsAndShadows
          scene "text" loose 1f 320 300 textScene
          scene "images" strict 1f 296 224 imageScene
          scene "paths" loose 1f 440 300 pathScene
          scene "layers" loose 1f 320 240 layerScene
          scene "dpi-2x" strict 2f 232 140 dpiScene

          testCase "Harness detects a one-block mutation and passes an identical frame" (fun _ ->
              match renderScene 1f 280 190 shapes with
              | None -> Expecto.Tests.skiptest "WebGPU is unavailable."
              | Some frame ->
                  let same = Golden.compare strict frame frame
                  Expect.isFalse (Golden.exceeds strict same) "identical frames never exceed tolerance"
                  Expect.equal same.DifferingPixels 0 "no differing pixels"

                  let mutated =
                      { frame with
                          Pixels = Array.copy frame.Pixels }

                  for y in 20..39 do
                      for x in 20..39 do
                          let o = (y * frame.Width + x) * 4
                          mutated.Pixels[o] <- 255uy - mutated.Pixels[o]
                          mutated.Pixels[o + 1] <- 255uy - mutated.Pixels[o + 1]

                  let tight = { Channel = 2; MaxRatio = 0.001 }
                  let result = Golden.compare tight frame mutated
                  Expect.isTrue (Golden.exceeds tight result) "a 20x20 block change exceeds a tight tolerance"
                  Expect.isGreaterThan result.DifferingPixels 300 "block pixels are counted"

                  let faint =
                      { frame with
                          Pixels = Array.copy frame.Pixels }

                  let o = (30 * frame.Width + 30) * 4
                  faint.Pixels[o] <- 255uy - faint.Pixels[o]
                  let zero = { Channel = 2; MaxRatio = 0.0 }

                  Expect.isTrue
                      (Golden.exceeds zero (Golden.compare zero frame faint))
                      "a single pixel is caught at zero ratio")

          testCase "PNG encoding round-trips through the decoder" (fun _ ->
              let frame =
                  { Width = 5
                    Height = 3
                    Pixels = Array.init 60 (fun i -> byte (i * 4)) }

              let decoded = Golden.decodePng (Golden.encodePng frame)
              Expect.equal decoded.Width 5 "width"
              Expect.equal decoded.Pixels frame.Pixels "pixels") ]
