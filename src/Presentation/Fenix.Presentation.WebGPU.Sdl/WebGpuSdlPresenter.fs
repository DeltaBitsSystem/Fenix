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
        |> Option.defaultValue TextureFormat.RGBA8Unorm

    let mutable uiRenderer: WebGpuUiRenderer option = None
    let mutable frame: GpuFrame option = None
    let mutable disposed = false
    let mutable capturePath: string option = None
    // Touched only on the window thread: requests are posted there, and EndFrame runs there.
    let captureWaiters =
        Collections.Generic.List<Threading.Tasks.TaskCompletionSource<CapturedFrame>>()

    let presented = Event<int64>()
    let mutable presentedFrames = 0L

    let requestedCapture =
        match Environment.GetEnvironmentVariable "FENIX_GPU_CAPTURE" with
        | null
        | "" -> ValueNone
        | path ->
            match Int64.TryParse(Environment.GetEnvironmentVariable "FENIX_GPU_CAPTURE_FRAME") with
            | true, number -> ValueSome struct (path, max 1L number)
            | _ -> ValueSome struct (path, 60L)

    let viewportSync = obj ()

    let viewportFactories =
        Collections.Generic.Dictionary<string, GpuDevice -> ISceneRenderer>()

    let viewportScenes = Collections.Generic.Dictionary<string, ISceneRenderer>()
    let viewportTextures = Collections.Generic.Dictionary<string, GpuTexture>()
    let mutable viewportSource: (unit -> (string * Rect) list) = fun () -> []
    let mutable lastActiveViewports: (string * Rect) list = []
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
                        TextureSpec.create
                            "scene"
                            width
                            height
                            sceneFormat
                            (TextureUsage.RenderAttachment ||| TextureUsage.TextureBinding)
                    )
                )

            let format =
                surface
                |> Option.map (fun surface -> surface.Format)
                |> Option.defaultValue TextureFormat.RGBA8Unorm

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

    let sceneFrames =
        match window with
        | :? ISceneFrames as frames -> Some frames
        | _ -> None

    // A scene that animates drives its own loop, paced by the present mode and the frame limit.
    let continueScene () =
        let anyViewportWantsFrame =
            not lastActiveViewports.IsEmpty
            && lock viewportSync (fun () ->
                lastActiveViewports
                |> List.exists (fun (key, _) ->
                    match viewportScenes.TryGetValue key with
                    | true, vpScene -> vpScene.WantsNextFrame
                    | false, _ -> false))

        let wantsFrame =
            match sceneRenderer with
            | Some renderer -> renderer.WantsNextFrame || anyViewportWantsFrame
            | None -> anyViewportWantsFrame

        if wantsFrame then
            match sceneFrames with
            | Some frames -> frames.RequestSceneFrame()
            | None -> window.RequestFrame()

    let beginGpuFrame (info: FrameInfo) =
        match
            surface
            |> Option.bind (fun surface -> GpuFrame.Begin(device, surface, info.Timestamp, info.Elapsed))
        with
        | Some current -> Some current
        | None ->
            Logger.debug LogArea.Render (obj ()) "Frame skipped: WebGPU surface unavailable."
            continueScene ()
            None

    let renderScene (current: GpuFrame) (info: FrameInfo) (target: GpuTexture) =
        match sceneRenderer with
        | Some renderer ->
            renderer.Render
                { Device = device
                  Encoder = current.Encoder
                  Target = target
                  Width = width
                  Height = height
                  Timestamp = info.Timestamp
                  Elapsed = info.Elapsed }
        | None -> ()

    let captureOnRequest () =
        match requestedCapture with
        | ValueSome struct (path, number) when presentedFrames + 1L = number ->
            (FrameCapture.next device path)
                .ContinueWith(fun (finished: Threading.Tasks.Task) ->
                    match finished.Exception with
                    | null -> Logger.info LogArea.Render (obj ()) $"Frame {number} captured in {path}."
                    | error -> Logger.error LogArea.Render (obj ()) $"Frame capture failed: {error.InnerException}")
            |> ignore
        | _ -> ()

    let submit (current: GpuFrame) =
        captureOnRequest ()
        current.Submit()
        presentedFrames <- presentedFrames + 1L
        recordPresentInterval ()

    member _.Gpu = device

    /// How frames reach the screen; the surface is configured again when it changes.
    member _.PresentPreference
        with get () =
            surface
            |> Option.map (fun surface -> surface.PresentPreference)
            |> Option.defaultValue PresentPreference.VSync
        and set value =
            match surface with
            | Some surface when surface.PresentPreference <> value ->
                surface.PresentPreference <- value

                if width > 0 && height > 0 then
                    surface.Configure(width, height)

                    uiRenderer
                    |> Option.iter (fun renderer -> renderer.PresentMode <- Some(string surface.PresentMode))
            | _ -> ()

    member _.Surface = surface
    member _.Window = window
    member _.SceneRenderer: ISceneRenderer option = sceneRenderer

    member _.RegisterViewportScene(key: string, create: GpuDevice -> ISceneRenderer) =
        lock viewportSync (fun () -> viewportFactories[key] <- create)

    member _.SetViewportSource(source: unit -> (string * Rect) list) =
        lock viewportSync (fun () -> viewportSource <- source)

    member _.TryViewportScene(key: string) : ISceneRenderer option =
        lock viewportSync (fun () ->
            match viewportScenes.TryGetValue key with
            | true, renderer -> Some renderer
            | false, _ -> None)

    member _.ActiveViewports: (string * Rect) list =
        lock viewportSync (fun () -> lastActiveViewports)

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
                match beginGpuFrame info with
                | None -> None
                | Some current ->
                    frame <- Some current
                    let scene = sceneTexture.Value
                    renderScene current info scene
                    let renderer = uiRenderer.Value

                    let sourceFn = lock viewportSync (fun () -> viewportSource)
                    let viewports = sourceFn ()
                    lock viewportSync (fun () -> lastActiveViewports <- viewports)

                    for (key, rect) in viewports do
                        if rect.Width > 0f && rect.Height > 0f then
                            let sceneOpt =
                                lock viewportSync (fun () ->
                                    match viewportScenes.TryGetValue key with
                                    | true, existing -> Some existing
                                    | false, _ ->
                                        match viewportFactories.TryGetValue key with
                                        | true, create ->
                                            let created = create device
                                            viewportScenes[key] <- created
                                            Some created
                                        | false, _ -> None)

                            sceneOpt
                            |> Option.iter (fun vpScene ->
                                let vw = max 1 (int (MathF.Round(rect.Width * scale)))
                                let vh = max 1 (int (MathF.Round(rect.Height * scale)))
                                let targetFormat = vpScene.TargetFormat

                                let tex =
                                    match viewportTextures.TryGetValue key with
                                    | true, existing when
                                        existing.Width = vw && existing.Height = vh && existing.Format = targetFormat
                                        ->
                                        existing
                                    | true, existing ->
                                        (existing :> IDisposable).Dispose()

                                        let created =
                                            device.CreateTexture(
                                                TextureSpec.create
                                                    ("viewport:" + key)
                                                    vw
                                                    vh
                                                    targetFormat
                                                    (TextureUsage.RenderAttachment ||| TextureUsage.TextureBinding)
                                            )

                                        viewportTextures[key] <- created
                                        created
                                    | false, _ ->
                                        let created =
                                            device.CreateTexture(
                                                TextureSpec.create
                                                    ("viewport:" + key)
                                                    vw
                                                    vh
                                                    targetFormat
                                                    (TextureUsage.RenderAttachment ||| TextureUsage.TextureBinding)
                                            )

                                        viewportTextures[key] <- created
                                        created

                                vpScene.Render
                                    { Device = device
                                      Encoder = current.Encoder
                                      Target = tex
                                      Width = vw
                                      Height = vh
                                      Timestamp = info.Timestamp
                                      Elapsed = info.Elapsed }

                                renderer.SetSceneViewportTexture(key, Some tex))

                    renderer.SceneIsSrgb <-
                        sceneFormat = TextureFormat.RGBA8UnormSrgb
                        || sceneFormat = TextureFormat.BGRA8UnormSrgb

                    renderer.BeginFrame(scale, width, height, ValueSome scene.View)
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
                                TextureSpec.create
                                    "window frame capture"
                                    width
                                    height
                                    (surface
                                     |> Option.map (fun surface -> surface.Format)
                                     |> Option.defaultValue TextureFormat.RGBA8Unorm)
                                    (TextureUsage.RenderAttachment ||| TextureUsage.CopySrc)
                            ))

                    let renderer = uiRenderer.Value
                    renderer.Finish(current.Encoder, current.ColorView)

                    captureTarget
                    |> Option.iter (fun target ->
                        if renderer.CanCompose then
                            renderer.Compose(current.Encoder, target.View, sceneTexture.Value.View)
                        else
                            renderer.Finish(current.Encoder, target.View))

                    submit current

                    match captureTarget with
                    | Some target ->
                        device.Poll true
                        let pixels = device.ReadTexture(target)

                        let format =
                            surface
                            |> Option.map (fun surface -> surface.Format)
                            |> Option.defaultValue TextureFormat.RGBA8Unorm

                        if format = TextureFormat.BGRA8Unorm || format = TextureFormat.BGRA8UnormSrgb then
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

                    presented.Trigger presentedFrames
                finally
                    // A frame that failed before its pixels were read still answers every waiter.
                    for waiter in waiters do
                        waiter.TrySetException(InvalidOperationException "The frame was not captured.")
                        |> ignore

                    captureTarget |> Option.iter (fun target -> (target :> IDisposable).Dispose())
                    (current :> IDisposable).Dispose()

                continueScene ()

    interface IRetainedPresenter with
        member _.TryPresentRetained(info) =
            let unchanged =
                info.Metrics.PixelSize.Width = width
                && info.Metrics.PixelSize.Height = height
                && info.Metrics.ScaleFactor = scale

            match sceneFrames, uiRenderer, sceneTexture with
            | Some frames, Some renderer, Some scene when
                frames.FrameIsSceneOnly
                && unchanged
                && renderer.CanCompose
                && lastActiveViewports.IsEmpty
                && capturePath.IsNone
                && captureWaiters.Count = 0
                ->
                match beginGpuFrame info with
                | None -> true
                | Some current ->
                    try
                        renderScene current info scene
                        renderer.Compose(current.Encoder, current.ColorView, scene.View)

                        submit current
                        presented.Trigger presentedFrames
                    finally
                        (current :> IDisposable).Dispose()

                    continueScene ()
                    true
            | _ -> false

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

                lock viewportSync (fun () ->
                    for vpScene in viewportScenes.Values do
                        match vpScene with
                        | :? IDisposable as disposable -> disposable.Dispose()
                        | _ -> ()

                    viewportScenes.Clear()

                    for tex in viewportTextures.Values do
                        (tex :> IDisposable).Dispose()

                    viewportTextures.Clear())

                sceneTexture |> Option.iter (fun texture -> (texture :> IDisposable).Dispose())
                surface |> Option.iter (fun surface -> (surface :> IDisposable).Dispose())

                if ownsDevice then
                    (device :> IDisposable).Dispose()
