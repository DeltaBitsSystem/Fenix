namespace Fenix.Render.WebGPU

open System.IO
open System.Text
open Fenix.Gpu
open Fenix.Render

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

    let private oneDevice = obj ()

    /// Renders `paint` offscreen at `scale` device pixels per logical pixel on a fresh device and
    /// returns the RGBA8 pixels (size is the logical size times scale). Batches of renders should
    /// share one `OffscreenCanvasRenderer` instead. Any thread may call it; renders wait for each other,
    /// because of what `GpuDevice` says about several devices.
    let renderPixels (width: int) (height: int) (scale: float32) background (paint: ICanvas -> unit) =
        lock oneDevice (fun () ->
            use gpu = GpuDevice.Create()
            use offscreen = new OffscreenCanvasRenderer(gpu)
            let image = offscreen.RenderPixels(width, height, scale, background, paint)
            image.Width, image.Height, image.Pixels)

    let writeScaled path width height scale background paint =
        let pixelWidth, pixelHeight, pixels =
            renderPixels width height scale background paint

        writePixels path pixelWidth pixelHeight pixels

    let writePpm path width height background (paint: ICanvas -> unit) =
        let pixelWidth, pixelHeight, pixels = renderPixels width height 1f background paint
        writePixelsPpm path pixelWidth pixelHeight pixels
