namespace Fenix.Render.WebGPU

#nowarn "9" "51"

open System.IO
open System.Text
open Fenix.Gpu
open Fenix.Render
open Microsoft.FSharp.NativeInterop
open Silk.NET.WebGPU

module CanvasCapture =
    let writePixelsPpm path width height (pixels: byte[]) =
        if
            width <= 0
            || height <= 0
            || int64 pixels.Length <> int64 width * int64 height * 4L
        then
            invalidArg "pixels" "Expected a complete RGBA8 frame."

        use output = File.Create path
        output.Write(Encoding.ASCII.GetBytes(sprintf "P6\n%d %d\n255\n" width height))

        for offset in 0..4 .. pixels.Length - 4 do
            output.Write(pixels, offset, 3)

    /// Writes RGBA8 pixels as PNG, or as PPM when the path ends in .ppm.
    let writePixels (path: string) width height (pixels: byte[]) =
        match Path.GetDirectoryName(Path.GetFullPath path) with
        | null
        | "" -> ()
        | directory -> Directory.CreateDirectory directory |> ignore

        if path.EndsWith(".ppm", System.StringComparison.OrdinalIgnoreCase) then
            writePixelsPpm path width height pixels
        else
            File.WriteAllBytes(path, Png.encode width height pixels)

    /// Renders `paint` offscreen at `scale` device pixels per logical pixel and
    /// returns the RGBA8 pixels (size is the logical size times scale).
    let renderPixels (width: int) (height: int) (scale: float32) background (paint: ICanvas -> unit) =
        let scale = max 1f scale
        let pixelWidth = int (System.MathF.Round(float32 width * scale))
        let pixelHeight = int (System.MathF.Round(float32 height * scale))
        use gpu = GpuDevice.Create()

        use target =
            gpu.CreateTexture(
                pixelWidth,
                pixelHeight,
                TextureFormat.Rgba8UnormSrgb,
                TextureUsage.RenderAttachment ||| TextureUsage.CopySrc,
                "Offscreen capture"
            )

        use renderer = new WebGpuUiRenderer(gpu, TextureFormat.Rgba8UnormSrgb)

        renderer.Supersample <-
            if int64 pixelWidth * int64 pixelHeight <= 4_000_000L then
                2f
            else
                1f

        let mutable descriptor = CommandEncoderDescriptor()
        let encoder = gpu.Api.DeviceCreateCommandEncoder(gpu.DeviceHandle, &descriptor)

        try
            renderer.BeginFrame(scale, pixelWidth, pixelHeight, NativePtr.nullPtr<TextureView>)
            let canvas = renderer :> ICanvas
            canvas.Clear background
            paint canvas
            renderer.Finish(encoder, target.View)

            let mutable commands =
                gpu.Api.CommandEncoderFinish(encoder, NativePtr.nullPtr<CommandBufferDescriptor>)

            try
                gpu.Api.QueueSubmit(gpu.Queue, 1un, &&commands)
            finally
                gpu.Api.CommandBufferRelease commands
        finally
            gpu.Api.CommandEncoderRelease encoder

        gpu.Poll true
        pixelWidth, pixelHeight, gpu.ReadTexture(target, pixelWidth * 4)

    let writeScaled path width height scale background paint =
        let pixelWidth, pixelHeight, pixels =
            renderPixels width height scale background paint

        writePixels path pixelWidth pixelHeight pixels

    let writePpm path width height background (paint: ICanvas -> unit) =
        use gpu = GpuDevice.Create()

        use target =
            gpu.CreateTexture(
                width,
                height,
                TextureFormat.Rgba8UnormSrgb,
                TextureUsage.RenderAttachment ||| TextureUsage.CopySrc,
                "Studio capture"
            )

        use renderer = new WebGpuUiRenderer(gpu, TextureFormat.Rgba8UnormSrgb)
        renderer.Supersample <- if int64 width * int64 height <= 4_000_000L then 2f else 1f
        let mutable descriptor = CommandEncoderDescriptor()
        let encoder = gpu.Api.DeviceCreateCommandEncoder(gpu.DeviceHandle, &descriptor)

        try
            renderer.BeginFrame(1f, width, height, NativePtr.nullPtr<TextureView>)
            let canvas = renderer :> ICanvas
            canvas.Clear background
            paint canvas
            renderer.Finish(encoder, target.View)

            let mutable commands =
                gpu.Api.CommandEncoderFinish(encoder, NativePtr.nullPtr<CommandBufferDescriptor>)

            try
                gpu.Api.QueueSubmit(gpu.Queue, 1un, &&commands)
            finally
                gpu.Api.CommandBufferRelease commands
        finally
            gpu.Api.CommandEncoderRelease encoder

        gpu.Poll true
        let pixels = gpu.ReadTexture(target, width * 4)
        writePixelsPpm path width height pixels
