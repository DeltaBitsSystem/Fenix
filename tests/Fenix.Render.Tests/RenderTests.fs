module Fenix.Render.Tests.RenderTests

#nowarn "9" "51"

open Expecto
open Fenix.Core
open Fenix.Dsl
open Fenix.Dsl.Leaves
open Fenix.Dsl.Props
open Fenix.Gpu
open Fenix.Layout
open Fenix.Render
open Fenix.Render.WebGPU

type private RenderTarget =
    { Width: int
      Height: int
      Pixels: byte[] }

let private tryGpu () =
    try
        Some(GpuDevice.Create())
    with ex ->
        if
            System.Environment.GetEnvironmentVariable("FENIX_GPU_REQUIRED") = "1"
            || System.Environment.GetEnvironmentVariable("FENIX_GPU_SMOKE") = "1"
        then
            reraise ()
        else
            printfn "WebGPU is unavailable in this environment: %s" ex.Message
            None

let private createTarget (gpu: GpuDevice) width height =
    gpu.CreateTexture(
        TextureSpec.create
            "render test target"
            width
            height
            TextureFormat.RGBA8Unorm
            (TextureUsage.RenderAttachment ||| TextureUsage.CopySrc)
    )

let private submit (_: GpuDevice) (encoder: GpuEncoder) = encoder.Submit()

let private renderWithFormat (gpu: GpuDevice) format scale width height (paint: ICanvas -> unit) : RenderTarget =
    use target =
        gpu.CreateTexture(
            TextureSpec.create
                "render test target"
                width
                height
                format
                (TextureUsage.RenderAttachment ||| TextureUsage.CopySrc)
        )

    let encoder = GpuEncoder.Create(gpu, "test frame")

    try
        let renderer = new WebGpuUiRenderer(gpu, format)

        try
            renderer.BeginFrame(scale, width, height, ValueNone)
            let canvas = renderer :> ICanvas
            canvas.Clear(Color.rgba 0uy 0uy 0uy 5uy)
            paint canvas
            renderer.Finish(encoder, target.View)
            submit gpu encoder
            gpu.Poll true
            gpu.ThrowIfValidationErrors()

            { Width = width
              Height = height
              Pixels = gpu.ReadTexture(target) }
        finally
            (renderer :> System.IDisposable).Dispose()
    finally
        (encoder :> System.IDisposable).Dispose()

let private renderAtScale gpu scale width height paint =
    renderWithFormat gpu TextureFormat.RGBA8Unorm scale width height paint

let private render gpu width height paint = renderAtScale gpu 1f width height paint

let private pixel (target: RenderTarget) x y =
    let offset = (y * target.Width + x) * 4
    target.Pixels[offset], target.Pixels[offset + 1], target.Pixels[offset + 2], target.Pixels[offset + 3]

let private near (expected: byte) (actual: byte) tolerance =
    abs (int expected - int actual) <= tolerance

let private expectPixel (target: RenderTarget) x y expected tolerance =
    let r, g, b, a = pixel target x y
    let er, eg, eb, ea = expected
    Expect.isTrue (near er r tolerance) $"red at ({x},{y}) was {r}, expected {er}"
    Expect.isTrue (near eg g tolerance) $"green at ({x},{y}) was {g}, expected {eg}"
    Expect.isTrue (near eb b tolerance) $"blue at ({x},{y}) was {b}, expected {eb}"
    Expect.isTrue (near ea a tolerance) $"alpha at ({x},{y}) was {a}, expected {ea}"

let private textStyle family size color bold : TextStyle =
    { FontFamily = family
      Size = size
      Color = color
      Bold = bold
      Italic = false }

let private white = Color.White

let private countVisible (target: RenderTarget) =
    let mutable count = 0

    for offset in 0..4 .. target.Pixels.Length - 4 do
        if
            target.Pixels[offset] > 24uy
            || target.Pixels[offset + 1] > 24uy
            || target.Pixels[offset + 2] > 24uy
        then
            count <- count + 1

    count

let private checkerboard: ImageData =
    { Width = 2
      Height = 2
      Pixels =
        [| 255uy
           0uy
           0uy
           255uy
           0uy
           255uy
           0uy
           255uy
           0uy
           0uy
           255uy
           255uy
           255uy
           255uy
           255uy
           255uy |] }

let tests =
    testList
        "Fenix.Render"
        [ testCase "Text antialiasing blends in linear light on sRGB targets at every font size" (fun _ ->
              match tryGpu () with
              | None -> Expecto.Tests.skiptest "WebGPU is unavailable."
              | Some gpu ->
                  use gpu = gpu

                  for family in [ "Inter"; "JetBrains Mono" ] do
                      for size in [ 12f; 14f; 16f ] do
                          let style = textStyle family size white false

                          let draw format =
                              renderWithFormat gpu format 1f 240 60 (fun canvas ->
                                  canvas.DrawText("Fenix: let value = 123", { X = 12f; Y = 40f }, style))

                          let coverage = draw TextureFormat.RGBA8Unorm
                          let srgb = draw TextureFormat.RGBA8UnormSrgb
                          let mutable edgePixels = 0

                          for offset in 0..4 .. coverage.Pixels.Length - 4 do
                              let value = float coverage.Pixels[offset] / 255.0

                              let encoded =
                                  if value <= 0.0031308 then
                                      12.92 * value
                                  else
                                      1.055 * System.Math.Pow(value, 1.0 / 2.4) - 0.055

                              let expected = int (System.Math.Round(encoded * 255.0))
                              let actual = int srgb.Pixels[offset]
                              Expect.isTrue (abs (expected - actual) <= 2) $"Linear coverage for {family} at {size}px"

                              if value > 0.1 && value < 0.9 then
                                  edgePixels <- edgePixels + 1

                          Expect.isGreaterThan edgePixels 20 "Each face and size must retain grayscale antialiasing")

          testCase "Text stays pixel aligned at fractional layout positions and DPI scales" (fun _ ->
              match tryGpu () with
              | None -> Expecto.Tests.skiptest "WebGPU is unavailable."
              | Some gpu ->
                  use gpu = gpu

                  for scale in [ 1f; 1.25f; 1.5f; 2f ] do
                      for family in [ "Inter"; "JetBrains Mono" ] do
                          let style = textStyle family 14f white false

                          let draw offset =
                              renderAtScale gpu scale 320 100 (fun canvas ->
                                  canvas.DrawText(
                                      "Fenix: let value = 123",
                                      { X = (12f + offset) / scale
                                        Y = (40f + offset) / scale },
                                      style
                                  ))

                          let aligned = draw 0f
                          let fractional = draw 0.25f
                          Expect.isGreaterThan (countVisible aligned) 50 "The comparison must contain text"
                          Expect.isTrue (fractional.Pixels = aligned.Pixels) $"Pixel alignment at {scale}x ({family})")

          testCase "Text alignment includes fractional canvas translations" (fun _ ->
              match tryGpu () with
              | None -> Expecto.Tests.skiptest "WebGPU is unavailable."
              | Some gpu ->
                  use gpu = gpu
                  let style = textStyle "Inter" 14f white false

                  let draw translated =
                      render gpu 240 80 (fun canvas ->
                          if translated then
                              canvas.PushTransform(System.Numerics.Matrix3x2.CreateTranslation(0.25f, 0.25f))

                          canvas.DrawText("Explorer / Build / Run", { X = 12f; Y = 40f }, style)

                          if translated then
                              canvas.PopTransform())

                  let aligned = draw false
                  let translated = draw true
                  Expect.isTrue (translated.Pixels = aligned.Pixels) "Translation must not soften glyphs")

          testCase "A transform applies inside the one in place" (fun _ ->
              match tryGpu () with
              | None -> Expecto.Tests.skiptest "WebGPU is unavailable."
              | Some gpu ->
                  use gpu = gpu

                  let square x y size (canvas: ICanvas) =
                      canvas.DrawRect(
                          { X = x
                            Y = y
                            Width = size
                            Height = size },
                          Some { Color = white },
                          None
                      )

                  let nested =
                      render gpu 80 80 (fun canvas ->
                          canvas.PushTransform(System.Numerics.Matrix3x2.CreateScale 2f)
                          canvas.PushTransform(System.Numerics.Matrix3x2.CreateTranslation(10f, 10f))
                          square 0f 0f 10f canvas
                          canvas.PopTransform()
                          canvas.PopTransform())

                  let expected = render gpu 80 80 (square 20f 20f 20f)
                  Expect.isTrue (nested.Pixels = expected.Pixels) "The translation is scaled too")

          testCase "DrawText rasterizes bundled Inter glyphs" (fun _ ->
              match tryGpu () with
              | None -> Expecto.Tests.skiptest "WebGPU is unavailable."
              | Some gpu ->
                  use gpu = gpu
                  let mutable metrics = Unchecked.defaultof<TextMetrics>
                  let style = textStyle "Arial" 24f white true

                  let target =
                      render gpu 240 80 (fun canvas ->
                          metrics <- canvas.MeasureText("Fenix", style)
                          canvas.DrawText("Fenix", { X = 8f; Y = 52f }, style))

                  Expect.isGreaterThan metrics.Width 20f "Text width should be measured"
                  Expect.isGreaterThan metrics.Height 10f "Text height should be measured"
                  Expect.isGreaterThan (countVisible target) 100 "Glyphs should cover pixels")

          testCase "A comma-separated family list selects the bundled monospace face" (fun _ ->
              match tryGpu () with
              | None -> Expecto.Tests.skiptest "WebGPU is unavailable."
              | Some gpu ->
                  use gpu = gpu
                  let mono = textStyle "Consolas, Courier New, monospace" 16f white false
                  let proportional = textStyle "Inter" 16f white false
                  let mutable monoNarrow = 0f
                  let mutable monoWide = 0f
                  let mutable proportionalNarrow = 0f
                  let mutable proportionalWide = 0f

                  render gpu 8 8 (fun canvas ->
                      monoNarrow <- (canvas.MeasureText("iiii", mono)).Width
                      monoWide <- (canvas.MeasureText("mmmm", mono)).Width
                      proportionalNarrow <- (canvas.MeasureText("iiii", proportional)).Width
                      proportionalWide <- (canvas.MeasureText("mmmm", proportional)).Width)
                  |> ignore

                  Expect.equal monoNarrow monoWide "Monospace glyphs should have equal advances"

                  Expect.notEqual
                      proportionalNarrow
                      proportionalWide
                      "The proportional fallback should not be monospaced")

          testCase "DrawImage uploads RGBA pixels" (fun _ ->
              match tryGpu () with
              | None -> Expecto.Tests.skiptest "WebGPU is unavailable."
              | Some gpu ->
                  use gpu = gpu

                  let target =
                      render gpu 64 64 (fun canvas ->
                          canvas.DrawImage(
                              ImageHandle checkerboard,
                              { X = 0f
                                Y = 0f
                                Width = 64f
                                Height = 64f }
                          ))

                  expectPixel target 8 8 (255uy, 0uy, 0uy, 255uy) 2
                  expectPixel target 56 8 (0uy, 255uy, 0uy, 255uy) 2
                  expectPixel target 8 56 (0uy, 0uy, 255uy, 255uy) 2
                  expectPixel target 56 56 (255uy, 255uy, 255uy, 255uy) 2)

          testCase "Image elements paint through the DSL" (fun _ ->
              match tryGpu () with
              | None -> Expecto.Tests.skiptest "WebGPU is unavailable."
              | Some gpu ->
                  use gpu = gpu

                  let target =
                      render gpu 64 64 (fun canvas ->
                          let measure text style = canvas.MeasureText(text, style)
                          let tree = image (ImageHandle checkerboard) [ width 64f; height 64f ]
                          let node = ToLayout.toLayoutNode measure tree

                          let result = LayoutCompute.compute { Width = 64f; Height = 64f } node

                          Paint.paint measure canvas tree result)

                  expectPixel target 8 8 (255uy, 0uy, 0uy, 255uy) 2
                  expectPixel target 56 56 (255uy, 255uy, 255uy, 255uy) 2)

          testCase "Invalid image data is skipped" (fun _ ->
              match tryGpu () with
              | None -> Expecto.Tests.skiptest "WebGPU is unavailable."
              | Some gpu ->
                  use gpu = gpu

                  let invalid: ImageData =
                      { Width = 16
                        Height = 16
                        Pixels = Array.empty<byte> }

                  let target =
                      render gpu 32 32 (fun canvas ->
                          canvas.DrawImage(
                              ImageHandle invalid,
                              { X = 0f
                                Y = 0f
                                Width = 32f
                                Height = 32f }
                          ))

                  Expect.equal (countVisible target) 0 "Invalid images should leave the target untouched")

          testCase "The renderer keeps working across a resize" (fun _ ->
              match tryGpu () with
              | None -> Expecto.Tests.skiptest "WebGPU is unavailable."
              | Some gpu ->
                  use gpu = gpu
                  use first = createTarget gpu 16 16
                  use second = createTarget gpu 48 32
                  let renderer = new WebGpuUiRenderer(gpu, TextureFormat.RGBA8Unorm)

                  try
                      let draw (target: GpuTexture) width height color =
                          let encoder = GpuEncoder.Create(gpu, "test frame")

                          try
                              renderer.BeginFrame(1f, width, height, ValueNone)
                              let canvas = renderer :> ICanvas
                              canvas.Clear(color)
                              renderer.Finish(encoder, target.View)
                              submit gpu encoder
                          finally
                              (encoder :> System.IDisposable).Dispose()

                      draw first 16 16 (Color.rgb 255uy 0uy 0uy)
                      gpu.Poll true
                      let firstPixels = gpu.ReadTexture(first)

                      draw second 48 32 (Color.rgb 0uy 0uy 255uy)
                      gpu.Poll true
                      let secondPixels = gpu.ReadTexture(second)

                      let firstTarget =
                          { Width = 16
                            Height = 16
                            Pixels = firstPixels }

                      let secondTarget =
                          { Width = 48
                            Height = 32
                            Pixels = secondPixels }

                      expectPixel firstTarget 8 8 (255uy, 0uy, 0uy, 255uy) 1
                      expectPixel secondTarget 40 24 (0uy, 0uy, 255uy, 255uy) 1
                  finally
                      (renderer :> System.IDisposable).Dispose()) ]
