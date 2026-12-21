module Sample.Scene3D.Program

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

/// Renders one deterministic frame offscreen, composites the Fenix UI over it and
/// writes the result as a PNG. This path touches no window and no surface.
let private capture (width: int) (height: int) (elapsed: TimeSpan) (path: string) =
    use gpu = GpuDevice.Create()

    use sceneTarget =
        gpu.CreateTexture(
            TextureSpec.create
                "scene capture"
                width
                height
                TextureFormat.Rgba8Unorm
                (TextureUsage.RenderAttachment ||| TextureUsage.TextureBinding)
        )

    use target =
        gpu.CreateTexture(
            TextureSpec.create
                "frame capture"
                width
                height
                TextureFormat.Rgba8Unorm
                (TextureUsage.RenderAttachment ||| TextureUsage.CopySrc)
        )

    use sceneRenderer = new WebGpuSceneRenderer(gpu, Demo.sceneAt)
    use uiRenderer = new WebGpuUiRenderer(gpu, TextureFormat.Rgba8Unorm)
    use encoder = GpuEncoder.Create(gpu, "scene capture")
    sceneRenderer.Record(encoder, sceneTarget, Demo.sceneAt elapsed)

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
    encoder.Submit()

    gpu.Poll true
    let pixels = gpu.ReadTexture(target)

    IO.Directory.CreateDirectory(IO.Path.GetDirectoryName(IO.Path.GetFullPath path))
    |> ignore

    IO.File.WriteAllBytes(path, Png.encode width height pixels)
    printfn "captured %s (%dx%d, t=%.2fs)" path width height elapsed.TotalSeconds

let private runWindow () =
    let program = Program.mkProgram Demo.init Demo.update Demo.view
    use application = new SdlApplicationHost()

    let window =
        (application :> IApplicationHost).CreateWindow("Fenix Engine · Scene 3D", { Width = 1280f; Height = 720f })

    use presenter =
        new WebGpuSdlPresenter(window, Some(fun gpu -> new WebGpuSceneRenderer(gpu, Demo.sceneAt) :> ISceneRenderer))


    Render.run window presenter (Color.rgb 7uy 10uy 18uy) Demo.theme Demo.mapInputToMsg Demo.view program

[<EntryPoint>]
let main argv =
    Logger.setSink (StdErrSink(LogLevel.Information, []) :> ILogSink)
    Logger.info LogArea.Platform (obj ()) "Scene 3D sample starting"

    match argv |> Array.tryFindIndex ((=) "--capture") with
    | Some _ ->
        let path =
            optionValue "--capture" argv |> Option.defaultValue "/tmp/opencode/scene3d.png"

        let seconds =
            optionValue "--time" argv
            |> Option.bind (fun value ->
                match Double.TryParse value with
                | true, parsed -> Some parsed
                | _ -> None)
            |> Option.defaultValue 2.0

        let width = intOption "--width" 1280 argv
        let height = intOption "--height" 720 argv
        capture width height (TimeSpan.FromSeconds seconds) path
    | None -> runWindow ()

    0
