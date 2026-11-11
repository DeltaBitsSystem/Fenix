module Sample.Football.Program

#nowarn "9" "51"

open System
open Fenix.Core
open Fenix.Dsl
open Fenix.Gpu
open Fenix.Platform
open Fenix.Platform.Sdl
open Fenix.Presentation.WebGPU.Sdl
open Fenix.Render
open Fenix.Render.WebGPU
open Fenix.Elmish
open Fenix.Layout
open Fenix.Engine.Render.WebGPU
open Microsoft.FSharp.NativeInterop
open Silk.NET.WebGPU

let private optionValue (name: string) (argv: string[]) =
    argv
    |> Array.tryFindIndex ((=) name)
    |> Option.bind (fun index ->
        if index + 1 < argv.Length && not (argv[index + 1].StartsWith "--") then
            Some argv[index + 1]
        else
            None)

let private intOption (name: string) (fallback: int) (argv: string[]) =
    optionValue name argv
    |> Option.bind (fun value ->
        match Int32.TryParse value with
        | true, parsed when parsed > 0 -> Some parsed
        | _ -> None)
    |> Option.defaultValue fallback

/// Renders one deterministic frame offscreen, composites the Fenix HUD over it
/// and writes the result as a PNG. This path touches no window and no surface.
let private capture (width: int) (height: int) (elapsed: TimeSpan) (path: string) =
    use gpu = GpuDevice.Create()

    use sceneTarget =
        gpu.CreateTexture(
            width,
            height,
            TextureFormat.Rgba8Unorm,
            TextureUsage.RenderAttachment ||| TextureUsage.TextureBinding,
            "football scene capture"
        )

    use target =
        gpu.CreateTexture(
            width,
            height,
            TextureFormat.Rgba8Unorm,
            TextureUsage.RenderAttachment ||| TextureUsage.CopySrc,
            "football frame capture"
        )

    use sceneRenderer = new WebGpuSceneRenderer(gpu, Demo.sceneAt)

    let mutable descriptor = CommandEncoderDescriptor()
    let encoder = gpu.Api.DeviceCreateCommandEncoder(gpu.DeviceHandle, &descriptor)

    if NativePtr.toNativeInt encoder = 0n then
        invalidOp "WebGPU could not create the capture command encoder."

    try
        (sceneRenderer :> ISceneRenderer)
            .Render(
                { Encoder = encoder
                  Target = sceneTarget
                  Width = width
                  Height = height
                  Timestamp = 0L
                  Elapsed = elapsed }
            )

        use uiRenderer = new WebGpuUiRenderer(gpu, TextureFormat.Rgba8Unorm)
        uiRenderer.BeginFrame(1f, width, height, sceneTarget.View)
        let canvas = uiRenderer :> ICanvas
        canvas.Clear(Color.Black)

        let model, _ = Demo.init ()
        let ui = Demo.view model ignore
        let measureText text textStyle = canvas.MeasureText(text, textStyle)
        let layoutNode = ToLayout.toLayoutNode measureText ui

        let result =
            LayoutCompute.compute
                { Width = float32 width
                  Height = float32 height }
                layoutNode

        Paint.paint measureText canvas ui result
        uiRenderer.Finish(encoder, target.View)

        let mutable commands =
            gpu.Api.CommandEncoderFinish(encoder, NativePtr.nullPtr<CommandBufferDescriptor>)

        if NativePtr.toNativeInt commands = 0n then
            invalidOp "WebGPU could not finish the capture command buffer."

        try
            gpu.Api.QueueSubmit(gpu.Queue, 1un, &&commands)
        finally
            gpu.Api.CommandBufferRelease commands
    finally
        gpu.Api.CommandEncoderRelease encoder

    gpu.Poll true
    let pixels = gpu.ReadTexture(target, width * 4)
    Png.write path width height pixels
    printfn "captured %s (%dx%d, t=%.2fs)" path width height elapsed.TotalSeconds

let private runWindow () =
    let program = Program.mkProgram Demo.init Demo.update Demo.view
    use application = new SdlApplicationHost()

    let window =
        (application :> IApplicationHost)
            .CreateWindow("Fenix Football · Match Viewer", { Width = 1280f; Height = 720f })

    use presenter =
        new WebGpuSdlPresenter(window, Some(fun gpu -> new WebGpuSceneRenderer(gpu, Demo.sceneAt) :> ISceneRenderer))

    // The static snapshot still renders continuously so resizes and HUD input are
    // responsive; Fifo presentation paces the loop.
    use animation =
        window.Scheduler.FrameRequested.Subscribe(fun _ -> window.RequestFrame())

    Render.run window presenter (Color.rgb 7uy 10uy 18uy) Demo.theme Demo.mapInputToMsg Demo.view program

[<EntryPoint>]
let main argv =
    Logger.setSink (StdErrSink(LogLevel.Information, []) :> ILogSink)
    Logger.info LogArea.Platform (obj ()) "Football sample starting"

    match argv |> Array.tryFindIndex ((=) "--capture") with
    | Some _ ->
        let path =
            optionValue "--capture" argv |> Option.defaultValue "/tmp/opencode/football.png"

        let seconds =
            optionValue "--time" argv
            |> Option.bind (fun value ->
                match Double.TryParse value with
                | true, parsed -> Some parsed
                | _ -> None)
            |> Option.defaultValue 0.0

        let width = intOption "--width" 1600 argv
        let height = intOption "--height" 900 argv
        capture width height (TimeSpan.FromSeconds seconds) path
    | None -> runWindow ()

    0
