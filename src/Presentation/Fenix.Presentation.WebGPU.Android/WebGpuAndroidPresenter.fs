namespace Fenix.Presentation.WebGPU.Android

open System
open Fenix.Core
open Fenix.Gpu
open Fenix.Platform
open Fenix.Platform.Android
open Fenix.Presentation
open Fenix.Render
open Fenix.Render.WebGPU
open Silk.NET.WebGPU

type WebGpuAndroidPresenter(window: AndroidWindow, ?device: GpuDevice) =
    let ownsDevice = device.IsNone
    let device = defaultArg device (GpuDevice.Create())
    let mutable nativeWindow: AndroidNativeWindowHandle option = None
    let mutable surface: GpuSurface option = None
    let mutable width = 0
    let mutable height = 0
    let mutable scale = 1f
    let mutable sceneTexture: GpuTexture option = None
    let mutable uiRenderer: WebGpuUiRenderer option = None
    let mutable frame: GpuFrame option = None
    let mutable disposed = false

    let releaseSurface () =
        frame |> Option.iter (fun current -> (current :> IDisposable).Dispose())
        frame <- None
        surface |> Option.iter (fun current -> (current :> IDisposable).Dispose())
        surface <- None
        nativeWindow |> Option.iter (fun current -> (current :> IDisposable).Dispose())
        nativeWindow <- None

    let attachSurface () =
        releaseSurface ()

        match window.NativeSurface |> Option.bind AndroidNativeWindowHandle.TryFromSurface with
        | None -> ()
        | Some handle ->
            nativeWindow <- Some handle
            let created = device.CreateSurface(SurfaceSource.AndroidNativeWindow handle.Handle)
            created.PreferSrgb <- false
            surface <- Some created

            if width > 0 && height > 0 then
                created.Configure(width, height)

    let ensureResources (metrics: WindowMetrics) =
        let pixelWidth = metrics.PixelSize.Width
        let pixelHeight = metrics.PixelSize.Height

        if pixelWidth <= 0 || pixelHeight <= 0 then
            false
        else
            scale <- if metrics.ScaleFactor > 0f then metrics.ScaleFactor else 1f
            let sizeChanged = pixelWidth <> width || pixelHeight <> height

            if sizeChanged then
                width <- pixelWidth
                height <- pixelHeight
                surface |> Option.iter (fun current -> current.Configure(width, height))
                sceneTexture |> Option.iter (fun texture -> (texture :> IDisposable).Dispose())

                sceneTexture <-
                    Some(
                        device.CreateTexture(
                            TextureSpec.create
                                "android-scene"
                                width
                                height
                                TextureFormat.Rgba8Unorm
                                (TextureUsage.RenderAttachment ||| TextureUsage.TextureBinding)
                        )
                    )

            let format =
                surface
                |> Option.map (fun current -> current.Format)
                |> Option.defaultValue TextureFormat.Rgba8Unorm

            match uiRenderer with
            | Some renderer when renderer.TargetFormat = format -> ()
            | current ->
                current |> Option.iter (fun renderer -> (renderer :> IDisposable).Dispose())
                let renderer = new WebGpuUiRenderer(device, format)
                renderer.Supersample <- 1f

                surface
                |> Option.iter (fun s -> renderer.PresentMode <- Some(string s.PresentMode))

                uiRenderer <- Some renderer

            surface.IsSome && uiRenderer.IsSome && sceneTexture.IsSome

    let windowEventsSubscription =
        (window :> IWindow)
            .WindowEvents.Subscribe(fun evt ->
                match evt with
                | SurfaceChanged SurfaceAvailable -> attachSurface ()
                | SurfaceChanged SurfaceUnavailable -> releaseSurface ()
                | _ -> ())

    do attachSurface ()

    member _.Gpu = device
    member _.Surface = surface
    member _.Window = window

    member _.Stats =
        match uiRenderer with
        | Some renderer -> renderer.Stats
        | None -> RenderStats.Empty

    interface IRenderStatsSource with
        member this.Stats = this.Stats

    interface IPresenter with
        member _.BeginFrame(info) =
            if surface.IsNone || not (ensureResources info.Metrics) then
                None
            else
                match
                    surface
                    |> Option.bind (fun currentSurface ->
                        GpuFrame.Begin(device, currentSurface, info.Timestamp, info.Elapsed))
                with
                | None ->
                    Logger.debug LogArea.Render (obj ()) "Frame skipped: Android WebGPU surface unavailable."
                    None
                | Some current ->
                    frame <- Some current
                    let scene = sceneTexture.Value
                    let renderer = uiRenderer.Value
                    renderer.BeginFrame(scale, width, height, scene.View)
                    Some(renderer :> ICanvas)

        member _.EndFrame() =
            match frame with
            | None -> ()
            | Some current ->
                frame <- None

                try
                    let renderer = uiRenderer.Value
                    renderer.Finish(current.Encoder, current.ColorView)

                    if not (current.Submit()) then
                        Logger.error LogArea.Render (obj ()) "WebGPU could not submit the Android frame command buffer."
                finally
                    (current :> IDisposable).Dispose()

    interface IDisposable with
        member _.Dispose() =
            if not disposed then
                disposed <- true
                windowEventsSubscription.Dispose()
                releaseSurface ()
                uiRenderer |> Option.iter (fun renderer -> (renderer :> IDisposable).Dispose())
                uiRenderer <- None
                sceneTexture |> Option.iter (fun texture -> (texture :> IDisposable).Dispose())
                sceneTexture <- None

                if ownsDevice then
                    (device :> IDisposable).Dispose()
