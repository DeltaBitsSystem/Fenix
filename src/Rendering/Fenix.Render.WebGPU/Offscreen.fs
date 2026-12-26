#nowarn "9"

namespace Fenix.Render.WebGPU

open System
open System.Collections.Generic
open System.Numerics
open Fenix.Core
open Fenix.Gpu
open Fenix.Render
open Microsoft.FSharp.NativeInterop
open Silk.NET.WebGPU

/// Tightly packed, top-down RGBA8 pixels of one offscreen render, with straight alpha: a job on a transparent background
/// comes back with the uncovered pixels clear, ready for a PNG or a window icon.
type OffscreenImage =
    { Width: int
      Height: int
      Pixels: byte[] }

/// One 2D render job: logical size, device-pixel scale, clear color and painter.
type OffscreenJob =
    { Width: int
      Height: int
      Scale: float32
      Background: Fenix.Core.Color
      Paint: ICanvas -> unit }

/// Renders many 2D canvases on one shared `GpuDevice`: sprites, textures, thumbnails, captures.
/// One UI renderer, its glyph atlas and its image cache are reused across jobs, and readback
/// targets are pooled by size. Not thread-safe: use one instance per thread.
[<Sealed>]
type OffscreenCanvasRenderer(gpu: GpuDevice, format: TextureFormat) =
    let renderer = new WebGpuUiRenderer(gpu, format)
    let targets = Dictionary<struct (int * int), GpuTexture>()
    let mutable disposed = false

    let pixelSize (width: int) (scale: float32) =
        max 1 (int (MathF.Round(float32 width * max 1f scale)))

    let target width height =
        let key = struct (width, height)

        match targets.TryGetValue key with
        | true, texture -> texture
        | _ ->
            let texture =
                gpu.CreateTexture(
                    TextureSpec.create
                        $"offscreen {width}x{height}"
                        width
                        height
                        format
                        (TextureUsage.RenderAttachment
                         ||| TextureUsage.CopySrc
                         ||| TextureUsage.TextureBinding)
                )

            targets[key] <- texture
            texture

    new(gpu: GpuDevice) = new OffscreenCanvasRenderer(gpu, TextureFormat.Rgba8Unorm)

    member _.Device = gpu
    member _.Format = format

    /// Supersampling factor for small targets; large targets render at 1x to bound memory.
    member val SupersampleLimitPixels = 4_000_000L with get, set

    /// Renders `paint` into `destination` (a render attachment of this renderer's format) at
    /// `scale` device pixels per logical pixel, and submits. The texture stays on the GPU.
    member this.RenderTo
        (destination: GpuTexture, scale: float32, background: Fenix.Core.Color, paint: ICanvas -> unit)
        =
        if disposed then
            raise (ObjectDisposedException(nameof OffscreenCanvasRenderer))

        if destination.Format <> format then
            invalidArg (nameof destination) $"The target is {destination.Format}; this renderer draws {format}."

        renderer.Supersample <-
            if
                int64 destination.Width * int64 destination.Height
                <= this.SupersampleLimitPixels
            then
                2f
            else
                1f

        use encoder = GpuEncoder.Create(gpu, "offscreen canvas")
        // The painter's own background decides what is opaque; the renderer's default is an opaque black for windows.
        renderer.ClearColor <- Vector4.Zero
        renderer.BeginFrame(max 1f scale, destination.Width, destination.Height, NativePtr.nullPtr<TextureView>)
        let canvas = renderer :> ICanvas
        canvas.Clear background
        paint canvas
        renderer.Finish(encoder, destination.View)
        encoder.Submit()

    /// Renders one job and reads its pixels back.
    member this.Render(job: OffscreenJob) : OffscreenImage =
        let width = pixelSize job.Width job.Scale
        let height = pixelSize job.Height job.Scale
        let texture = target width height
        this.RenderTo(texture, job.Scale, job.Background, job.Paint)
        gpu.Poll true

        let pixels = gpu.ReadTexture texture

        if format = TextureFormat.Bgra8Unorm || format = TextureFormat.Bgra8UnormSrgb then
            for offset in 0..4 .. pixels.Length - 4 do
                let red = pixels[offset + 2]
                pixels[offset + 2] <- pixels[offset]
                pixels[offset] <- red

        // The target holds premultiplied colour, which would darken every soft edge in a file that expects straight alpha.
        for offset in 0..4 .. pixels.Length - 4 do
            let alpha = int pixels[offset + 3]

            if alpha > 0 && alpha < 255 then
                for channel in offset .. offset + 2 do
                    pixels[channel] <- byte (min 255 ((int pixels[channel] * 255 + alpha / 2) / alpha))

        { Width = width
          Height = height
          Pixels = pixels }

    member this.RenderPixels
        (width: int, height: int, scale: float32, background: Fenix.Core.Color, paint: ICanvas -> unit)
        =
        this.Render
            { Width = width
              Height = height
              Scale = scale
              Background = background
              Paint = paint }

    /// Renders every job in order on the shared device.
    member this.RenderBatch(jobs: OffscreenJob seq) : OffscreenImage[] =
        jobs |> Seq.map this.Render |> Seq.toArray

    /// Releases pooled readback targets; the renderer and its caches stay alive.
    member _.TrimTargets() =
        for texture in targets.Values do
            (texture :> IDisposable).Dispose()

        targets.Clear()

    interface IDisposable with
        member this.Dispose() =
            if not disposed then
                disposed <- true
                this.TrimTargets()
                (renderer :> IDisposable).Dispose()
