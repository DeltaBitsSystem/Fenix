module Fenix.Render.Tests.GpuRendererTests

#nowarn "9" "51"

open System
open Expecto
open Fenix.Core
open Fenix.Gpu
open Fenix.Render
open Fenix.Render.WebGPU
open Microsoft.FSharp.NativeInterop
open Silk.NET.WebGPU

type private Target =
    { Width: int
      Height: int
      Pixels: byte[] }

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

let private submit (_: GpuDevice) (encoder: GpuEncoder) = encoder.Submit()

let private renderFrameOver
    (gpu: GpuDevice)
    (renderer: WebGpuUiRenderer)
    width
    height
    scale
    (scene: nativeptr<TextureView>)
    (paint: ICanvas -> unit)
    : Target =
    use target =
        gpu.CreateTexture(
            TextureSpec.create
                "test target"
                width
                height
                TextureFormat.Rgba8Unorm
                (TextureUsage.RenderAttachment ||| TextureUsage.CopySrc)
        )

    let encoder = GpuEncoder.Create(gpu, "test frame")

    try
        renderer.BeginFrame(scale, width, height, scene)
        paint (renderer :> ICanvas)
        renderer.Finish(encoder, target.View)
        submit gpu encoder
        gpu.Poll true
        gpu.ThrowIfValidationErrors()

        { Width = width
          Height = height
          Pixels = gpu.ReadTexture(target) }
    finally
        (encoder :> System.IDisposable).Dispose()

let private renderFrame gpu renderer width height paint =
    renderFrameOver gpu renderer width height 1f NativePtr.nullPtr<TextureView> paint

/// One-pixel black and white squares: any resampling turns them grey.
let private onePixelSquares (gpu: GpuDevice) width height =
    let texture =
        gpu.CreateTexture(
            TextureSpec.create
                "one pixel squares"
                width
                height
                TextureFormat.Rgba8Unorm
                (TextureUsage.TextureBinding ||| TextureUsage.CopyDst)
        )

    let pixels =
        Array.init (width * height * 4) (fun index ->
            let texel = index / 4

            if index % 4 = 3 || (texel % width + texel / width) % 2 = 0 then
                255uy
            else
                0uy)

    texture.Write(TextureRegion.rect 0 0 width height, width * 4, ReadOnlySpan pixels)
    texture

let private pixel (target: Target) x y =
    let offset = (y * target.Width + x) * 4
    target.Pixels[offset], target.Pixels[offset + 1], target.Pixels[offset + 2], target.Pixels[offset + 3]

let private near (expected: byte) (actual: byte) tolerance =
    abs (int expected - int actual) <= tolerance

let private expectPixel (target: Target) x y expected tolerance =
    let r, g, b, a = pixel target x y
    let er, eg, eb, ea = expected
    Expect.isTrue (near er r tolerance) $"red at ({x},{y}) was {r}, expected {er}"
    Expect.isTrue (near eg g tolerance) $"green at ({x},{y}) was {g}, expected {eg}"
    Expect.isTrue (near eb b tolerance) $"blue at ({x},{y}) was {b}, expected {eb}"
    Expect.isTrue (near ea a tolerance) $"alpha at ({x},{y}) was {a}, expected {ea}"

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

let private solidImage (r: byte) (g: byte) (b: byte) : ImageData =
    let image: ImageData =
        { Width = 2
          Height = 2
          Pixels = Array.create 16 0uy }

    image
    |> fun image ->
        for index in 0..3 do
            image.Pixels[index * 4] <- r
            image.Pixels[index * 4 + 1] <- g
            image.Pixels[index * 4 + 2] <- b
            image.Pixels[index * 4 + 3] <- 255uy

        image

let private largeImage (r: byte) : ImageData =
    let pixels = Array.create (64 * 64 * 4) 0uy

    for index in 0 .. 64 * 64 - 1 do
        pixels[index * 4] <- r
        pixels[index * 4 + 3] <- 255uy

    { Width = 64
      Height = 64
      Pixels = pixels }

let private clearBlack (canvas: ICanvas) = canvas.Clear(Color.Black)

let tests =
    testList
        "Fenix.Render.Gpu"
        [ testCase "Capabilities and validation errors are observable" (fun _ ->
              match tryGpu () with
              | None -> Expecto.Tests.skiptest "WebGPU is unavailable."
              | Some gpu ->
                  use gpu = gpu
                  let capabilities = gpu.Capabilities
                  Expect.isFalse (String.IsNullOrWhiteSpace capabilities.AdapterName) "adapter name"
                  Expect.isGreaterThan capabilities.Limits.MaxTextureDimension2D 0 "max texture size"
                  Expect.isFalse (String.IsNullOrWhiteSpace capabilities.Backend) "backend"

                  use renderer = new WebGpuUiRenderer(gpu, TextureFormat.Rgba8Unorm)

                  renderFrame gpu renderer 32 32 (fun canvas -> canvas.Clear(Color.rgb 10uy 20uy 30uy))
                  |> ignore

                  let stats = renderer.Stats
                  Expect.equal stats.FrameNumber 1L "first frame number"
                  Expect.isGreaterThan stats.DrawCalls 0 "draw calls"
                  Expect.isGreaterThan stats.Batches 0 "batches"
                  Expect.isTrue (stats.Instances >= 0) "instances"
                  Expect.isTrue (stats.UploadBytes >= 0L) "upload bytes"
                  Expect.isTrue (stats.EstimatedGpuBytes >= 0L) "GPU bytes"
                  Expect.isFalse (String.IsNullOrWhiteSpace stats.TargetFormat) "target format"
                  Expect.isEmpty (gpu.TakeValidationErrors()) "A normal frame must not produce validation errors"
                  Expect.isFalse gpu.IsLost "device is healthy")

          testCase "One device renders two targets and returns to the resource baseline" (fun _ ->
              match tryGpu () with
              | None -> Expecto.Tests.skiptest "WebGPU is unavailable."
              | Some gpu ->
                  use gpu = gpu
                  let baseline = gpu.ResourceCount
                  let rendererA = new WebGpuUiRenderer(gpu, TextureFormat.Rgba8Unorm)
                  let rendererB = new WebGpuUiRenderer(gpu, TextureFormat.Rgba8Unorm)

                  try
                      let first =
                          renderFrame gpu rendererA 24 24 (fun canvas -> canvas.Clear(Color.rgb 255uy 0uy 0uy))

                      let second =
                          renderFrame gpu rendererB 24 24 (fun canvas -> canvas.Clear(Color.rgb 0uy 0uy 255uy))

                      expectPixel first 12 12 (255uy, 0uy, 0uy, 255uy) 1
                      expectPixel second 12 12 (0uy, 0uy, 255uy, 255uy) 1
                  finally
                      (rendererA :> IDisposable).Dispose()
                      (rendererB :> IDisposable).Dispose()

                  Expect.equal
                      gpu.ResourceCount
                      baseline
                      $"all renderer resources are released (baseline={baseline}, actual={gpu.ResourceCount})")

          testCase "Ten resize cycles do not leak resources" (fun _ ->
              match tryGpu () with
              | None -> Expecto.Tests.skiptest "WebGPU is unavailable."
              | Some gpu ->
                  use gpu = gpu
                  let baseline = gpu.ResourceCount
                  let renderer = new WebGpuUiRenderer(gpu, TextureFormat.Rgba8Unorm)

                  try
                      for index in 0..9 do
                          let size = 16 + index * 4

                          renderFrame gpu renderer size size (fun canvas -> canvas.Clear(Color.rgb 0uy 0uy 255uy))
                          |> ignore
                  finally
                      (renderer :> IDisposable).Dispose()

                  Expect.equal
                      gpu.ResourceCount
                      baseline
                      $"resize cycles return to baseline (baseline={baseline}, actual={gpu.ResourceCount})")

          testCase "A scene keeps its exact pixels under a supersampled UI" (fun _ ->
              match tryGpu () with
              | None -> Expecto.Tests.skiptest "WebGPU is unavailable."
              | Some gpu ->
                  use gpu = gpu
                  use renderer = new WebGpuUiRenderer(gpu, TextureFormat.Rgba8Unorm)
                  use scene = onePixelSquares gpu 32 24
                  renderer.Supersample <- 2f

                  let frame =
                      renderFrameOver gpu renderer 32 24 1f scene.View (fun canvas ->
                          canvas.Clear(Color.rgb 0uy 0uy 0uy))

                  for y in 0..23 do
                      for x in 0..31 do
                          let level = if (x + y) % 2 = 0 then 255uy else 0uy
                          expectPixel frame x y (level, level, level, 255uy) 1)

          testCase "A retained UI composed over a new scene matches painting it again" (fun _ ->
              tryGpu ()
              |> Option.iter (fun gpu ->
                  use gpu = gpu
                  use renderer = new WebGpuUiRenderer(gpu, TextureFormat.Rgba8Unorm)
                  renderer.Supersample <- 2f
                  use scene = onePixelSquares gpu 32 24
                  use nextScene = onePixelSquares gpu 32 24
                  nextScene.Write(TextureRegion.rect 0 0 1 1, 4, ReadOnlySpan([| 10uy; 200uy; 30uy; 255uy |]))

                  let paint (canvas: ICanvas) =
                      canvas.Clear Color.Black

                      canvas.DrawRect(
                          { X = 8f
                            Y = 8f
                            Width = 10f
                            Height = 6f },
                          Some { Color = Color.rgba 255uy 0uy 0uy 128uy },
                          None
                      )

                  renderFrameOver gpu renderer 32 24 1f scene.View paint |> ignore
                  Expect.isTrue renderer.CanCompose "a plain UI over a scene is retained"

                  use target =
                      gpu.CreateTexture(
                          TextureSpec.create
                              "composed"
                              32
                              24
                              TextureFormat.Rgba8Unorm
                              (TextureUsage.RenderAttachment ||| TextureUsage.CopySrc)
                      )

                  use encoder = GpuEncoder.Create(gpu, "compose")
                  renderer.Compose(encoder, target.View, nextScene.View)
                  encoder.Submit()
                  let composed = gpu.ReadTexture target
                  let painted = renderFrameOver gpu renderer 32 24 1f nextScene.View paint
                  Expect.sequenceEqual composed painted.Pixels "same picture"
                  gpu.ThrowIfValidationErrors()))

          testCase "A layer that blurs its backdrop is painted with its scene" (fun _ ->
              tryGpu ()
              |> Option.iter (fun gpu ->
                  use gpu = gpu
                  use renderer = new WebGpuUiRenderer(gpu, TextureFormat.Rgba8Unorm)
                  use scene = onePixelSquares gpu 32 24

                  let blurred =
                      renderFrameOver gpu renderer 32 24 1f scene.View (fun canvas ->
                          canvas.Clear Color.Black

                          canvas.PushLayer
                              { LayerOptions.Default with
                                  BackdropBlur = 4f }

                          canvas.PopLayer())

                  Expect.isFalse renderer.CanCompose "the UI depends on the scene behind it"
                  let red, _, _, _ = pixel blurred 16 12
                  Expect.isTrue (near 128uy red 40) $"the squares blur to grey, found {red}"))

          testCase "Present preferences fall back to what the surface offers" (fun _ ->
              let all = [| PresentMode.Fifo; PresentMode.Mailbox; PresentMode.Immediate |]

              Expect.equal (PresentPreference.choose PresentPreference.VSync all) PresentMode.Fifo "vsync"

              Expect.equal
                  (PresentPreference.choose PresentPreference.LowLatency all)
                  PresentMode.Mailbox
                  "low latency"

              Expect.equal (PresentPreference.choose PresentPreference.Immediate all) PresentMode.Immediate "immediate"

              Expect.equal
                  (PresentPreference.choose PresentPreference.LowLatency [| PresentMode.Fifo |])
                  PresentMode.Fifo
                  "fallback"

              Expect.equal (PresentPreference.choose PresentPreference.Immediate [||]) PresentMode.Fifo "no answer")

          testCase "A viewport scene keeps its exact pixels at a fractional position and scale" (fun _ ->
              match tryGpu () with
              | None -> Expecto.Tests.skiptest "WebGPU is unavailable."
              | Some gpu ->
                  use gpu = gpu

                  for supersample, uiScale in [ 2f, 1f; 2f, 1.1f; 1f, 1.5f ] do
                      use renderer = new WebGpuUiRenderer(gpu, TextureFormat.Rgba8Unorm)

                      let rect =
                          { X = 5.3f
                            Y = 4.4f
                            Width = 20.2f
                            Height = 14.3f }

                      let pixels value = int (MathF.Round(value * uiScale))
                      let width, height = pixels rect.Width, pixels rect.Height
                      use scene = onePixelSquares gpu width height
                      renderer.Supersample <- supersample
                      renderer.SetSceneViewportTexture("match", Some scene)

                      let frame =
                          renderFrameOver gpu renderer 48 40 uiScale NativePtr.nullPtr<TextureView> (fun canvas ->
                              canvas.Clear(Color.rgb 0uy 0uy 0uy)
                              (canvas :?> ISceneViewportCanvas).DrawSceneViewport("match", rect, 0f))

                      // The rim is left out: a square corner is still anti-aliased there.
                      for y in 1 .. height - 2 do
                          for x in 1 .. width - 2 do
                              let level = if (x + y) % 2 = 0 then 255uy else 0uy
                              expectPixel frame (pixels rect.X + x) (pixels rect.Y + y) (level, level, level, 255uy) 1)

          testCase "Two targets on one device survive ten resize and recreate cycles" (fun _ ->
              match tryGpu () with
              | None -> Expecto.Tests.skiptest "WebGPU is unavailable."
              | Some gpu ->
                  use gpu = gpu
                  let baseline = gpu.ResourceCount

                  for index in 0..9 do
                      let size = 16 + index * 8
                      use rendererA = new WebGpuUiRenderer(gpu, TextureFormat.Rgba8Unorm)
                      use rendererB = new WebGpuUiRenderer(gpu, TextureFormat.Rgba8Unorm)

                      let first =
                          renderFrame gpu rendererA size size (fun canvas -> canvas.Clear(Color.rgb 255uy 0uy 0uy))

                      let second =
                          renderFrame gpu rendererB (size + 8) (size + 8) (fun canvas ->
                              canvas.Clear(Color.rgb 0uy 255uy 0uy))

                      expectPixel first (size / 2) (size / 2) (255uy, 0uy, 0uy, 255uy) 1
                      expectPixel second ((size + 8) / 2) ((size + 8) / 2) (0uy, 255uy, 0uy, 255uy) 1

                  Expect.isEmpty (gpu.TakeValidationErrors()) "no validation errors across cycles"

                  Expect.equal
                      gpu.ResourceCount
                      baseline
                      $"recreate cycles return to baseline (baseline={baseline}, actual={gpu.ResourceCount})")

          testCase "A text-heavy scene keeps instance upload bytes bounded" (fun _ ->
              match tryGpu () with
              | None -> Expecto.Tests.skiptest "WebGPU is unavailable."
              | Some gpu ->
                  use gpu = gpu
                  use renderer = new WebGpuUiRenderer(gpu, TextureFormat.Rgba8Unorm)

                  let style =
                      { FontFamily = "Inter"
                        Size = 14f
                        Color = Color.White
                        Bold = false
                        Italic = false }

                  let target =
                      renderFrame gpu renderer 640 400 (fun canvas ->
                          canvas.Clear(Color.Black)

                          for row in 0..99 do
                              canvas.DrawText("Fenix: let value = 123", { X = 8f; Y = float32 (row * 4 + 14) }, style))

                  let stats = renderer.Stats
                  Expect.isGreaterThan stats.Instances 1000 "instances"
                  Expect.isLessThan stats.UploadBytes 1_000_000L "upload budget"

                  Expect.isLessThan
                      stats.UploadBytes
                      (int64 stats.Instances * 64L * 3L)
                      "instances use 16 floats, not six expanded vertices"

                  Expect.isLessThan stats.DrawCalls 50 "text batches"
                  Expect.isGreaterThan target.Pixels.Length 0 "pixels")

          testCase "Atlas pages and repeated text runs stay bounded" (fun _ ->
              match tryGpu () with
              | None -> Expecto.Tests.skiptest "WebGPU is unavailable."
              | Some gpu ->
                  use gpu = gpu
                  use renderer = new WebGpuUiRenderer(gpu, TextureFormat.Rgba8Unorm)

                  for family in [ "Inter"; "JetBrains Mono" ] do
                      for size in
                          [ 11f
                            12f
                            13f
                            14f
                            15f
                            16f
                            17f
                            18f
                            19f
                            20f
                            21f
                            22f
                            23f
                            24f
                            25f
                            26f
                            27f
                            28f
                            29f
                            30f ] do
                          let style =
                              { FontFamily = family
                                Size = size
                                Color = Color.White
                                Bold = false
                                Italic = false }

                          renderFrame gpu renderer 320 80 (fun canvas ->
                              canvas.Clear(Color.Black)
                              canvas.DrawText("Fenix 0123456789", { X = 4f; Y = 40f }, style))
                          |> ignore

                  renderFrame gpu renderer 320 80 (fun canvas ->
                      canvas.Clear(Color.Black)

                      canvas.DrawText(
                          "Fenix 0123456789",
                          { X = 4f; Y = 40f },
                          { FontFamily = "Inter"
                            Size = 14f
                            Color = Color.White
                            Bold = false
                            Italic = false }
                      ))
                  |> ignore

                  let stats = renderer.Stats
                  Expect.isLessThanOrEqual stats.GlyphAtlasPages 8 "atlas page budget"
                  Expect.isGreaterThan stats.GlyphEntries 0 "glyph entries"
                  Expect.isGreaterThan stats.TextRunCacheHits 0L "text run cache hits"
                  Expect.isEmpty (gpu.TakeValidationErrors()) "no validation errors")

          testCase "Missing glyphs follow the configured policy" (fun _ ->
              match tryGpu () with
              | None -> Expecto.Tests.skiptest "WebGPU is unavailable."
              | Some gpu ->
                  use gpu = gpu
                  use renderer = new WebGpuUiRenderer(gpu, TextureFormat.Rgba8Unorm)

                  let style =
                      { FontFamily = "Inter"
                        Size = 18f
                        Color = Color.White
                        Bold = false
                        Italic = false }

                  renderFrame gpu renderer 120 60 (fun canvas ->
                      canvas.Clear(Color.Black)
                      canvas.DrawText("\U0001F600", { X = 4f; Y = 36f }, style))
                  |> ignore

                  Expect.isGreaterThan renderer.Stats.MissingGlyphs 0L "missing glyph statistic"

                  use skipRenderer =
                      new WebGpuUiRenderer(gpu, TextureFormat.Rgba8Unorm, missingGlyphPolicy = Skip)

                  renderFrame gpu skipRenderer 120 60 (fun canvas ->
                      canvas.Clear(Color.Black)
                      canvas.DrawText("\U0001F600", { X = 4f; Y = 36f }, style))
                  |> ignore

                  Expect.isGreaterThan skipRenderer.Stats.MissingGlyphs 0L "skip still counts missing glyphs")

          testCase "Image source rectangles, tint, opacity and corner radius are honoured" (fun _ ->
              match tryGpu () with
              | None -> Expecto.Tests.skiptest "WebGPU is unavailable."
              | Some gpu ->
                  use gpu = gpu
                  use renderer = new WebGpuUiRenderer(gpu, TextureFormat.Rgba8Unorm)

                  let target =
                      renderFrame gpu renderer 64 64 (fun canvas ->
                          canvas.Clear(Color.Black)

                          canvas.DrawImage(
                              ImageHandle checkerboard,
                              { X = 0f
                                Y = 0f
                                Width = 32f
                                Height = 32f },
                              { ImageOptions.Default with
                                  Source =
                                      Some
                                          { X = 0f
                                            Y = 0f
                                            Width = 1f
                                            Height = 1f } }
                          )

                          canvas.DrawImage(
                              ImageHandle checkerboard,
                              { X = 32f
                                Y = 0f
                                Width = 32f
                                Height = 32f },
                              { ImageOptions.Default with
                                  Tint = Color.rgb 0uy 255uy 0uy }
                          ))

                  expectPixel target 8 8 (255uy, 0uy, 0uy, 255uy) 2
                  expectPixel target 56 8 (0uy, 255uy, 0uy, 255uy) 2

                  let contained =
                      renderFrame gpu renderer 64 64 (fun canvas ->
                          canvas.Clear(Color.Black)

                          canvas.DrawImage(
                              ImageHandle(solidImage 255uy 0uy 0uy),
                              { X = 0f
                                Y = 0f
                                Width = 64f
                                Height = 32f },
                              { ImageOptions.Default with
                                  Fit = ImageFit.Contain }
                          ))

                  expectPixel contained 24 8 (255uy, 0uy, 0uy, 255uy) 2
                  expectPixel contained 8 8 (0uy, 0uy, 0uy, 255uy) 2

                  let rounded =
                      renderFrame gpu renderer 64 64 (fun canvas ->
                          canvas.Clear(Color.Black)

                          canvas.DrawImage(
                              ImageHandle(solidImage 255uy 0uy 0uy),
                              { X = 0f
                                Y = 0f
                                Width = 64f
                                Height = 64f },
                              { ImageOptions.Default with
                                  CornerRadius = 32f }
                          ))

                  expectPixel rounded 2 2 (0uy, 0uy, 0uy, 255uy) 4
                  expectPixel rounded 32 32 (255uy, 0uy, 0uy, 255uy) 2

                  let translucent =
                      renderFrame gpu renderer 64 64 (fun canvas ->
                          canvas.Clear(Color.Black)

                          canvas.DrawImage(
                              ImageHandle(solidImage 255uy 0uy 0uy),
                              { X = 0f
                                Y = 0f
                                Width = 64f
                                Height = 64f },
                              { ImageOptions.Default with
                                  Opacity = 0.5f }
                          ))

                  expectPixel translucent 32 32 (128uy, 0uy, 0uy, 255uy) 8)

          testCase "Mutating uploaded pixels does not change the cached texture" (fun _ ->
              match tryGpu () with
              | None -> Expecto.Tests.skiptest "WebGPU is unavailable."
              | Some gpu ->
                  use gpu = gpu
                  use renderer = new WebGpuUiRenderer(gpu, TextureFormat.Rgba8Unorm)
                  let image = solidImage 255uy 0uy 0uy

                  let first =
                      renderFrame gpu renderer 32 32 (fun canvas ->
                          canvas.Clear(Color.Black)

                          canvas.DrawImage(
                              ImageHandle image,
                              { X = 0f
                                Y = 0f
                                Width = 32f
                                Height = 32f }
                          ))

                  expectPixel first 16 16 (255uy, 0uy, 0uy, 255uy) 2

                  for index in 0 .. image.Pixels.Length - 1 do
                      image.Pixels[index] <- 0uy

                  let second =
                      renderFrame gpu renderer 32 32 (fun canvas ->
                          canvas.Clear(Color.Black)

                          canvas.DrawImage(
                              ImageHandle image,
                              { X = 0f
                                Y = 0f
                                Width = 32f
                                Height = 32f }
                          ))

                  expectPixel second 16 16 (255uy, 0uy, 0uy, 255uy) 2
                  Expect.isGreaterThan renderer.Stats.ImageCacheHits 0L "image cache hit")

          testCase "An image drawn at an eighth of its size keeps the lines thinner than a pixel" (fun _ ->
              match tryGpu () with
              | None -> ()
              | Some gpu ->
                  use gpu = gpu
                  use renderer = new WebGpuUiRenderer(gpu, TextureFormat.Rgba8Unorm)

                  let image: ImageData =
                      { Width = 64
                        Height = 64
                        Pixels =
                          Array.init (64 * 64 * 4) (fun index ->
                              if index % 4 = 3 || index / 4 % 8 = 0 then 255uy else 0uy) }

                  let target =
                      renderFrameOver
                          gpu
                          renderer
                          8
                          8
                          1f
                          (Microsoft.FSharp.NativeInterop.NativePtr.nullPtr<TextureView>)
                          (fun canvas ->
                              canvas.DrawImage(ImageHandle image, { X = 0f; Y = 0f; Width = 8f; Height = 8f }))

                  let middle = int target.Pixels[(4 * 8 + 4) * 4]
                  // One column in eight is white. Reading a single level finds only the black between them.
                  Expect.isTrue (middle > 24 && middle < 42) $"an eighth of white, not {middle}")

          testCase "A smaller copy of an image ignores the colour of its transparent pixels" (fun _ ->
              let image: ImageData =
                  { Width = 2
                    Height = 1
                    Pixels = [| 200uy; 100uy; 50uy; 255uy; 0uy; 255uy; 0uy; 0uy |] }

              let half = ImageLevels.halve image
              Expect.equal (half.Width, half.Height) (1, 1) "one pixel"
              Expect.equal half.Pixels [| 200uy; 100uy; 50uy; 128uy |] "its colour kept, half as opaque")

          testCase "The GPU image cache evicts old textures under its byte budget" (fun _ ->
              match tryGpu () with
              | None -> Expecto.Tests.skiptest "WebGPU is unavailable."
              | Some gpu ->
                  use gpu = gpu

                  use renderer =
                      new WebGpuUiRenderer(gpu, TextureFormat.Rgba8Unorm, imageCacheBytes = 22_000L)

                  for index in 1..20 do
                      renderFrame gpu renderer 32 32 (fun canvas ->
                          canvas.Clear(Color.Black)

                          canvas.DrawImage(
                              ImageHandle(largeImage (byte index)),
                              { X = 0f
                                Y = 0f
                                Width = 32f
                                Height = 32f }
                          ))
                      |> ignore

                  let stats = renderer.Stats
                  Expect.isGreaterThan stats.ImageCacheEvictions 0L "evictions"
                  Expect.isLessThanOrEqual stats.ImageCacheBytes 22_000L "image byte budget")

          testCase "Filled and stroked paths render through the path pipeline" (fun _ ->
              match tryGpu () with
              | None -> Expecto.Tests.skiptest "WebGPU is unavailable."
              | Some gpu ->
                  use gpu = gpu
                  use renderer = new WebGpuUiRenderer(gpu, TextureFormat.Rgba8Unorm)
                  let triangle = PathBuilder()
                  triangle.MoveTo(0f, 0f)
                  triangle.LineTo(64f, 0f)
                  triangle.LineTo(0f, 64f)
                  triangle.Close()
                  let trianglePath = triangle.Build()

                  let target =
                      renderFrame gpu renderer 64 64 (fun canvas ->
                          canvas.Clear(Color.Black)
                          canvas.DrawPath(trianglePath, Some { Color = Color.rgb 255uy 0uy 0uy }, None))

                  expectPixel target 8 8 (255uy, 0uy, 0uy, 255uy) 2
                  expectPixel target 56 56 (0uy, 0uy, 0uy, 255uy) 2

                  let line = PathBuilder()
                  line.MoveTo(4f, 32f)
                  line.LineTo(60f, 32f)
                  let linePath = line.Build()

                  let stroked =
                      renderFrame gpu renderer 64 64 (fun canvas ->
                          canvas.Clear(Color.Black)

                          canvas.DrawPath(
                              linePath,
                              None,
                              Some
                                  { Width = 6f
                                    Color = Color.rgb 0uy 255uy 0uy }
                          ))

                  expectPixel stroked 32 32 (0uy, 255uy, 0uy, 255uy) 2)

          testCase "Layer opacity and clips composite over the base UI" (fun _ ->
              match tryGpu () with
              | None -> Expecto.Tests.skiptest "WebGPU is unavailable."
              | Some gpu ->
                  use gpu = gpu
                  use renderer = new WebGpuUiRenderer(gpu, TextureFormat.Rgba8Unorm)

                  let target =
                      renderFrame gpu renderer 64 64 (fun canvas ->
                          canvas.Clear(Color.rgb 0uy 0uy 255uy)

                          canvas.PushLayer
                              { LayerOptions.Default with
                                  Opacity = 0.5f }

                          canvas.DrawRect(
                              { X = 0f
                                Y = 0f
                                Width = 64f
                                Height = 64f },
                              Some { Color = Color.rgb 255uy 0uy 0uy },
                              None
                          )

                          canvas.PopLayer())

                  expectPixel target 32 32 (128uy, 0uy, 128uy, 255uy) 8

                  let clipped =
                      renderFrame gpu renderer 64 64 (fun canvas ->
                          canvas.Clear(Color.rgb 0uy 0uy 255uy)

                          canvas.PushLayer
                              { LayerOptions.Default with
                                  Clip =
                                      Some
                                          { X = 0f
                                            Y = 0f
                                            Width = 32f
                                            Height = 64f } }

                          canvas.DrawRect(
                              { X = 0f
                                Y = 0f
                                Width = 64f
                                Height = 64f },
                              Some { Color = Color.rgb 255uy 0uy 0uy },
                              None
                          )

                          canvas.PopLayer())

                  expectPixel clipped 16 32 (255uy, 0uy, 0uy, 255uy) 2
                  expectPixel clipped 48 32 (0uy, 0uy, 255uy, 255uy) 2)

          testCase "Layer blend modes compose additively and multiplicatively" (fun _ ->
              match tryGpu () with
              | None -> Expecto.Tests.skiptest "WebGPU is unavailable."
              | Some gpu ->
                  use gpu = gpu
                  use renderer = new WebGpuUiRenderer(gpu, TextureFormat.Rgba8Unorm)

                  let additive =
                      renderFrame gpu renderer 32 32 (fun canvas ->
                          canvas.Clear(Color.rgb 0uy 0uy 255uy)

                          canvas.PushLayer
                              { LayerOptions.Default with
                                  BlendMode = Additive }

                          canvas.DrawRect(
                              { X = 0f
                                Y = 0f
                                Width = 32f
                                Height = 32f },
                              Some { Color = Color.rgb 0uy 255uy 0uy },
                              None
                          )

                          canvas.PopLayer())

                  expectPixel additive 16 16 (0uy, 255uy, 255uy, 255uy) 4

                  let multiply =
                      renderFrame gpu renderer 32 32 (fun canvas ->
                          canvas.Clear(Color.White)

                          canvas.PushLayer
                              { LayerOptions.Default with
                                  BlendMode = Multiply }

                          canvas.DrawRect(
                              { X = 0f
                                Y = 0f
                                Width = 32f
                                Height = 32f },
                              Some { Color = Color.rgb 0uy 255uy 0uy },
                              None
                          )

                          canvas.PopLayer())

                  expectPixel multiply 16 16 (0uy, 255uy, 0uy, 255uy) 4)

          testCase "Screen blend mode inverts and multiplies the complements" (fun _ ->
              match tryGpu () with
              | None -> Expecto.Tests.skiptest "WebGPU is unavailable."
              | Some gpu ->
                  use gpu = gpu
                  use renderer = new WebGpuUiRenderer(gpu, TextureFormat.Rgba8Unorm)

                  let screen =
                      renderFrame gpu renderer 32 32 (fun canvas ->
                          canvas.Clear(Color.rgb 128uy 128uy 0uy)

                          canvas.PushLayer
                              { LayerOptions.Default with
                                  BlendMode = Screen }

                          canvas.DrawRect(
                              { X = 0f
                                Y = 0f
                                Width = 32f
                                Height = 32f },
                              Some { Color = Color.rgb 128uy 0uy 128uy },
                              None
                          )

                          canvas.PopLayer())

                  expectPixel screen 16 16 (192uy, 128uy, 128uy, 255uy) 4)

          testCase "Layer blur and backdrop blur stay within the transient budget" (fun _ ->
              match tryGpu () with
              | None -> Expecto.Tests.skiptest "WebGPU is unavailable."
              | Some gpu ->
                  use gpu = gpu
                  use renderer = new WebGpuUiRenderer(gpu, TextureFormat.Rgba8Unorm)

                  let target =
                      renderFrame gpu renderer 64 64 (fun canvas ->
                          canvas.Clear(Color.Black)

                          canvas.PushLayer
                              { LayerOptions.Default with
                                  BlurRadius = 8f }

                          canvas.DrawRect(
                              { X = 16f
                                Y = 16f
                                Width = 32f
                                Height = 32f },
                              Some { Color = Color.rgb 255uy 0uy 0uy },
                              None
                          )

                          canvas.PopLayer())

                  expectPixel target 32 32 (255uy, 0uy, 0uy, 255uy) 20
                  Expect.isLessThanOrEqual renderer.Stats.TransientTextures 8 "transient budget"
                  Expect.isEmpty (gpu.TakeValidationErrors()) "no validation errors"

                  let backdrop =
                      renderFrame gpu renderer 64 64 (fun canvas ->
                          canvas.Clear(Color.rgb 0uy 0uy 255uy)

                          canvas.DrawRect(
                              { X = 0f
                                Y = 0f
                                Width = 32f
                                Height = 64f },
                              Some { Color = Color.rgb 255uy 0uy 0uy },
                              None
                          )

                          canvas.PushLayer
                              { LayerOptions.Default with
                                  BackdropBlur = 8f }

                          canvas.PopLayer())

                  Expect.isGreaterThan renderer.Stats.Passes 3 "backdrop blur records extra passes"
                  Expect.isEmpty (gpu.TakeValidationErrors()) "backdrop blur has no validation errors"
                  Expect.isGreaterThan backdrop.Pixels.Length 0 "backdrop output") ]
