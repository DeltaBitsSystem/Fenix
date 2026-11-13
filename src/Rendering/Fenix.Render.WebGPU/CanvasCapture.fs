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
