#nowarn "9" "51"

namespace Fenix.Presentation.WebGPU.Sdl

open System
open System.Runtime.InteropServices
open Fenix.Core
open Fenix.Gpu
open Fenix.Platform
open Fenix.Platform.Sdl
open Fenix.Presentation
open Fenix.Render
open Fenix.Render.WebGPU
open Microsoft.FSharp.NativeInterop
open Silk.NET.WebGPU

module internal SdlWindowProperties =
    [<Literal>]
    let Library = "SDL3"

    [<Literal>]
    let WaylandDisplay = "SDL.window.wayland.display"

    [<Literal>]
    let WaylandSurface = "SDL.window.wayland.surface"

    [<Literal>]
    let X11Display = "SDL.window.x11.display"

    [<Literal>]
    let X11Window = "SDL.window.x11.window"

    [<Literal>]
    let Win32Hwnd = "SDL.window.win32.hwnd"

    [<Literal>]
    let Win32Instance = "SDL.window.win32.instance"

    [<DllImport(Library, CallingConvention = CallingConvention.Cdecl)>]
    extern nativeint SDL_Metal_CreateView(nativeint window)

    [<DllImport(Library, CallingConvention = CallingConvention.Cdecl)>]
    extern nativeint SDL_Metal_GetLayer(nativeint view)

    [<DllImport(Library, CallingConvention = CallingConvention.Cdecl)>]
    extern uint32 SDL_GetWindowProperties(nativeint window)

    [<DllImport(Library, CallingConvention = CallingConvention.Cdecl)>]
    extern nativeint SDL_GetPointerProperty(uint32 properties, string name, nativeint fallback)

    [<DllImport(Library, CallingConvention = CallingConvention.Cdecl)>]
    extern int64 SDL_GetNumberProperty(uint32 properties, string name, int64 fallback)

    [<DllImport(Library, CallingConvention = CallingConvention.Cdecl)>]
    extern nativeint SDL_GetCurrentVideoDriver()

    let private videoDriver () =
        let pointer = SDL_GetCurrentVideoDriver()

        if pointer = 0n then "" else Marshal.PtrToStringUTF8 pointer

    /// Resolves the native handles SDL exposes for the window. wgpu-native needs the
    /// Wayland display/surface pair or the X11 display/window pair.
    let surfaceSource (window: nativeint) : SurfaceSource option =
        try
            let properties = SDL_GetWindowProperties window

            if properties = 0u then
                None
            else
                let videoDriver () =
                    let raw = SDL_GetCurrentVideoDriver()

                    if raw = 0n then "" else Marshal.PtrToStringUTF8 raw

                let wayland () =
                    let display = SDL_GetPointerProperty(properties, WaylandDisplay, 0n)
                    let surface = SDL_GetPointerProperty(properties, WaylandSurface, 0n)

                    if display <> 0n && surface <> 0n then
                        Some(Wayland(display, surface))
                    else
                        None

                let xlib () =
                    let display = SDL_GetPointerProperty(properties, X11Display, 0n)
                    let windowId = SDL_GetNumberProperty(properties, X11Window, 0L)

                    if display <> 0n && windowId <> 0L then
                        Some(Xlib(display, uint64 windowId))
                    else
                        None

                let win32 () =
                    let hwnd = SDL_GetPointerProperty(properties, Win32Hwnd, 0n)
                    let instance = SDL_GetPointerProperty(properties, Win32Instance, 0n)

                    if hwnd <> 0n then Some(Win32(hwnd, instance)) else None

                let metal () =
                    let view = SDL_Metal_CreateView window
                    let layer = if view = 0n then 0n else SDL_Metal_GetLayer view

                    if layer <> 0n then Some(Metal layer) else None

                match videoDriver () with
                | "wayland" -> wayland ()
                | "x11" -> xlib ()
                | "windows"
                | "win32" -> win32 ()
                | "cocoa" -> metal ()
                | _ -> None
        with _ ->
            None

/// Fenix presenter that renders the engine scene and the Fenix UI with WebGPU into an
/// SDL window. Both share one GpuDevice, one frame encoder and one submission.
type WebGpuSdlPresenter(window: IWindow, createSceneRenderer: (GpuDevice -> ISceneRenderer) option, ?device: GpuDevice)
    =
    let nativeWindow =
        match window with
        | :? SdlWindow as sdlWindow -> sdlWindow.NativeHandle
        | _ -> invalidOp "WebGpuSdlPresenter requires an SdlWindow."

    let ownsDevice = device.IsNone
    let device = defaultArg device (GpuDevice.Create())

    let surface =
        SdlWindowProperties.surfaceSource nativeWindow
        |> Option.map device.CreateSurface

    // UI-only windows blend alpha in sRGB space, like CSS and design tools,
    // so translucent design tokens look the same. Windows that composite a
    // 3D scene keep the linear (sRGB surface) pipeline.
    do
        if createSceneRenderer.IsNone then
            surface |> Option.iter (fun surface -> surface.PreferSrgb <- false)

    let sceneRenderer = createSceneRenderer |> Option.map (fun create -> create device)
    let mutable width = 0
    let mutable height = 0
    let mutable scale = 1f
    let mutable sceneTexture: GpuTexture option = None

    let sceneFormat =
        sceneRenderer
        |> Option.map (fun renderer -> renderer.TargetFormat)
        |> Option.defaultValue TextureFormat.Rgba8Unorm

    let mutable uiRenderer: WebGpuUiRenderer option = None
    let mutable frame: GpuFrame option = None
    let mutable disposed = false
    let mutable capturePath: string option = None
    // Touched only on the window thread: requests are posted there, and EndFrame runs there.
    let captureWaiters =
        Collections.Generic.List<Threading.Tasks.TaskCompletionSource<CapturedFrame>>()

    let presented = Event<int64>()
    let mutable presentedFrames = 0L
    let pacingGate = obj ()
    let pacingBuffer = Array.zeroCreate<float> 240
    let mutable pacingCount = 0
    let mutable pacingHead = 0
    let mutable lastPresentTimestamp = 0L

    let recordPresentInterval () =
        let now = Diagnostics.Stopwatch.GetTimestamp()

        lock pacingGate (fun () ->
            if lastPresentTimestamp <> 0L then
                let intervalMs =
                    Diagnostics.Stopwatch.GetElapsedTime(lastPresentTimestamp, now).TotalMilliseconds

                pacingBuffer[pacingHead] <- intervalMs
                pacingHead <- (pacingHead + 1) % pacingBuffer.Length
                pacingCount <- min pacingBuffer.Length (pacingCount + 1)

            lastPresentTimestamp <- now)

    let pacingSnapshot () =
        lock pacingGate (fun () ->
            if pacingCount = 0 then
                [||]
            else
                let start = (pacingHead - pacingCount + pacingBuffer.Length) % pacingBuffer.Length

                Array.init pacingCount (fun index -> pacingBuffer[(start + index) % pacingBuffer.Length]))

    let ensureResources (metrics: WindowMetrics) =
        let pixelWidth = max 1 metrics.PixelSize.Width
        let pixelHeight = max 1 metrics.PixelSize.Height
        scale <- if metrics.ScaleFactor > 0f then metrics.ScaleFactor else 1f

        if pixelWidth <> width || pixelHeight <> height then
            width <- pixelWidth
            height <- pixelHeight
            surface |> Option.iter (fun surface -> surface.Configure(width, height))
            sceneTexture |> Option.iter (fun texture -> (texture :> IDisposable).Dispose())

            sceneTexture <-
                Some(
                    device.CreateTexture(
                        width,
                        height,
                        sceneFormat,
                        TextureUsage.RenderAttachment ||| TextureUsage.TextureBinding,
                        "scene"
                    )
                )

            let format =
                surface
                |> Option.map (fun surface -> surface.Format)
                |> Option.defaultValue TextureFormat.Rgba8Unorm

            match uiRenderer with
            | Some renderer when renderer.TargetFormat = format -> ()
            | current ->
                current |> Option.iter (fun renderer -> (renderer :> IDisposable).Dispose())
                let renderer = new WebGpuUiRenderer(device, format)

                surface
                |> Option.iter (fun surface -> renderer.PresentMode <- Some(string surface.PresentMode))

                uiRenderer <- Some renderer

        uiRenderer
        |> Option.iter (fun renderer ->
            let area = int64 pixelWidth * int64 pixelHeight

            renderer.Supersample <- if scale <= 1.25f && area <= 4_000_000L then 2f else 1f)

        uiRenderer.IsSome && sceneTexture.IsSome && width > 0 && height > 0

    member _.Gpu = device
    member _.Surface = surface
    member _.Window = window

    member _.Stats =
        match uiRenderer with
        | Some renderer -> renderer.Stats
        | None -> RenderStats.Empty

    member _.RequestCapture(path) =
        let request () =
            capturePath <- Some path
            window.RequestFrame()

        if window.Dispatcher.CheckAccess() then
            request ()
        else
            window.Dispatcher.Post request

    /// Completes with the pixels of the next frame the window presents, UI and scene
    /// together, and asks for that frame. Safe to call from any thread.
    member _.CaptureNextFrame() : Threading.Tasks.Task<CapturedFrame> =
        let waiter =
            Threading.Tasks.TaskCompletionSource<CapturedFrame>(
                Threading.Tasks.TaskCreationOptions.RunContinuationsAsynchronously
            )

        let request () =
            captureWaiters.Add waiter
            window.RequestFrame()

        if window.Dispatcher.CheckAccess() then
            request ()
        else
            window.Dispatcher.Post request

        waiter.Task

    /// Raised on the window thread after each submitted frame, with the count of frames so far.
    member _.Presented = presented.Publish

    member _.AdapterDescription =
        let cap = device.Capabilities

        if String.IsNullOrWhiteSpace cap.DriverDescription then
            sprintf "%s (%s)" cap.AdapterName cap.Backend
        else
            sprintf "%s (%s, %s)" cap.AdapterName cap.Backend cap.DriverDescription

    member _.PacingReport = FramePacing.summarize (pacingSnapshot ())

    member this.Diagnostics: PresenterDiagnostics =
        let cap = device.Capabilities

        { AdapterName = cap.AdapterName
          Backend = cap.Backend
          DriverDescription = cap.DriverDescription
          Pacing = this.PacingReport }

    interface IRenderStatsSource with
        member this.Stats = this.Stats

    interface ICapturePresenter with
        member _.PrepareCapture(path) = capturePath <- Some path

    interface IPresenter with
        member _.BeginFrame(info) =
            if not (ensureResources info.Metrics) then
                None
            else
                match
                    surface
                    |> Option.bind (fun surface -> GpuFrame.Begin(device, surface, info.Timestamp, info.Elapsed))
                with
                | None ->
                    Logger.debug LogArea.Render (obj ()) "Frame skipped: WebGPU surface unavailable."
                    None
                | Some current ->
                    frame <- Some current
                    let scene = sceneTexture.Value

                    sceneRenderer
                    |> Option.iter (fun renderer ->
                        renderer.Render(
                            { Encoder = current.Encoder
                              Target = scene
                              Width = width
                              Height = height
                              Timestamp = info.Timestamp
                              Elapsed = info.Elapsed }
                        ))

                    let renderer = uiRenderer.Value

                    renderer.SceneIsSrgb <-
                        sceneFormat = TextureFormat.Rgba8UnormSrgb
                        || sceneFormat = TextureFormat.Bgra8UnormSrgb

                    renderer.BeginFrame(scale, width, height, scene.View)
                    Some(renderer :> ICanvas)

        member _.EndFrame() =
            match frame with
            | None -> ()
            | Some current ->
                frame <- None
                let capture = capturePath
                capturePath <- None
                let waiters = captureWaiters.ToArray()
                captureWaiters.Clear()
                let wantsPixels = capture.IsSome || waiters.Length > 0
                let mutable captureTarget: GpuTexture option = None

                try
                    captureTarget <-
                        (if wantsPixels then Some() else None)
                        |> Option.map (fun () ->
                            device.CreateTexture(
                                width,
                                height,
                                (surface
                                 |> Option.map (fun surface -> surface.Format)
                                 |> Option.defaultValue TextureFormat.Rgba8Unorm),
                                TextureUsage.RenderAttachment ||| TextureUsage.CopySrc,
                                "window frame capture"
                            ))

                    let renderer = uiRenderer.Value
                    renderer.Finish(current.Encoder, current.ColorView)

                    captureTarget
                    |> Option.iter (fun target -> renderer.Finish(current.Encoder, target.View))

                    if not (current.Submit()) then
                        Logger.error LogArea.Render (obj ()) "WebGPU could not submit the frame command buffer."
                    else
                        match captureTarget with
                        | Some target ->
                            device.Poll true
                            let pixels = device.ReadTexture(target, width * 4)

                            let format =
                                surface
                                |> Option.map (fun surface -> surface.Format)
                                |> Option.defaultValue TextureFormat.Rgba8Unorm

                            if format = TextureFormat.Bgra8Unorm || format = TextureFormat.Bgra8UnormSrgb then
                                for offset in 0..4 .. pixels.Length - 4 do
                                    let red = pixels.[offset + 2]
                                    pixels.[offset + 2] <- pixels.[offset]
                                    pixels.[offset] <- red

                            capture
                            |> Option.iter (fun path -> CanvasCapture.writePixels path width height pixels)

                            let captured =
                                { Width = width
                                  Height = height
                                  Rgba = pixels }

                            for waiter in waiters do
                                waiter.TrySetResult captured |> ignore
                        | None -> ()

                        presentedFrames <- presentedFrames + 1L
                        recordPresentInterval ()
                        presented.Trigger presentedFrames
                finally
                    // A frame that failed before its pixels were read still answers every waiter.
                    for waiter in waiters do
                        waiter.TrySetException(InvalidOperationException "The frame was not captured.")
                        |> ignore

                    captureTarget |> Option.iter (fun target -> (target :> IDisposable).Dispose())
                    (current :> IDisposable).Dispose()

                // A scene that animates drives its own loop, paced by the surface's present mode.
                if sceneRenderer |> Option.exists (fun renderer -> renderer.WantsNextFrame) then
                    window.RequestFrame()

    interface IDisposable with
        member _.Dispose() =
            if not disposed then
                disposed <- true
                frame |> Option.iter (fun current -> (current :> IDisposable).Dispose())
                frame <- None
                uiRenderer |> Option.iter (fun renderer -> (renderer :> IDisposable).Dispose())

                sceneRenderer
                |> Option.iter (fun renderer ->
                    match renderer with
                    | :? IDisposable as disposable -> disposable.Dispose()
                    | _ -> ())

                sceneTexture |> Option.iter (fun texture -> (texture :> IDisposable).Dispose())
                surface |> Option.iter (fun surface -> (surface :> IDisposable).Dispose())

                if ownsDevice then
                    (device :> IDisposable).Dispose()
