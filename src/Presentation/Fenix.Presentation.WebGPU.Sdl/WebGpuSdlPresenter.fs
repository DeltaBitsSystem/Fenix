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
    let surfaceSource (window: nativeint) : SurfaceSource =
        let properties = SDL_GetWindowProperties window

        if properties = 0u then
            invalidOp "SDL did not expose window properties; a WebGPU surface cannot be created."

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

        match videoDriver () with
        | "wayland" ->
            wayland ()
            |> Option.defaultWith (fun () ->
                invalidOp "SDL reported the Wayland video driver but did not expose a Wayland display and surface.")
        | "x11" ->
            xlib ()
            |> Option.defaultWith (fun () ->
                invalidOp "SDL reported the X11 video driver but did not expose an X11 display and window.")
        | driver ->
            wayland ()
            |> Option.orElseWith xlib
            |> Option.defaultWith (fun () ->
                invalidOp $"The SDL video driver '{driver}' cannot provide a WebGPU surface.")

type internal FrameState =
    { Encoder: nativeptr<CommandEncoder>
      ColorView: nativeptr<TextureView>
      SurfaceTexture: nativeptr<Texture> }

/// Fenix presenter that renders the engine scene and the Fenix UI with WebGPU into an
/// SDL window. Both share one GpuContext, one command encoder and one frame.
type WebGpuSdlPresenter(window: IWindow, createSceneRenderer: (GpuContext -> ISceneRenderer) option) =
    let nativeWindow =
        match window with
        | :? SdlWindow as sdlWindow -> sdlWindow.NativeHandle
        | _ -> invalidOp "WebGpuSdlPresenter requires an SdlWindow."

    let surface = SdlWindowProperties.surfaceSource nativeWindow
    let gpu = GpuContext.Create(Some surface)
    let sceneRenderer = createSceneRenderer |> Option.map (fun create -> create gpu)
    let mutable width = 0
    let mutable height = 0
    let mutable scale = 1f
    let mutable sceneTexture: GpuTexture option = None
    let mutable uiRenderer: WebGpuUiRenderer option = None
    let mutable frame: FrameState option = None
    let mutable disposed = false

    let ensureResources (metrics: WindowMetrics) =
        let pixelWidth = max 1 metrics.PixelSize.Width
        let pixelHeight = max 1 metrics.PixelSize.Height

        if pixelWidth <> width || pixelHeight <> height then
            width <- pixelWidth
            height <- pixelHeight
            scale <- if metrics.ScaleFactor > 0f then metrics.ScaleFactor else 1f
            gpu.ConfigureSurface(width, height)
            sceneTexture |> Option.iter (fun texture -> (texture :> IDisposable).Dispose())

            sceneTexture <-
                Some(
                    gpu.CreateTexture(
                        width,
                        height,
                        TextureFormat.Rgba8Unorm,
                        TextureUsage.RenderAttachment ||| TextureUsage.TextureBinding,
                        "scene"
                    )
                )

            if uiRenderer.IsNone then
                uiRenderer <- Some(new WebGpuUiRenderer(gpu, gpu.SurfaceFormat))

        uiRenderer.IsSome && sceneTexture.IsSome && width > 0 && height > 0

    let acquireFrame () =
        let mutable current = SurfaceTexture()
        gpu.Api.SurfaceGetCurrentTexture(gpu.Surface.Value, &current)

        match current.Status with
        | SurfaceGetCurrentTextureStatus.Success when NativePtr.toNativeInt current.Texture <> 0n ->
            let mutable descriptor = CommandEncoderDescriptor()
            let encoder = gpu.Api.DeviceCreateCommandEncoder(gpu.Device, &descriptor)

            if NativePtr.toNativeInt encoder = 0n then
                gpu.Api.TextureRelease current.Texture
                None
            else
                let colorView =
                    gpu.Api.TextureCreateView(current.Texture, NativePtr.nullPtr<TextureViewDescriptor>)

                if NativePtr.toNativeInt colorView = 0n then
                    gpu.Api.CommandEncoderRelease encoder
                    gpu.Api.TextureRelease current.Texture
                    None
                else
                    Some
                        { Encoder = encoder
                          ColorView = colorView
                          SurfaceTexture = current.Texture }
        | SurfaceGetCurrentTextureStatus.Outdated
        | SurfaceGetCurrentTextureStatus.Lost ->
            if NativePtr.toNativeInt current.Texture <> 0n then
                gpu.Api.TextureRelease current.Texture

            gpu.ConfigureSurface(width, height)
            None
        | _ ->
            if NativePtr.toNativeInt current.Texture <> 0n then
                gpu.Api.TextureRelease current.Texture

            None

    let releaseFrame (state: FrameState) =
        gpu.Api.TextureViewRelease state.ColorView
        gpu.Api.CommandEncoderRelease state.Encoder
        gpu.Api.TextureRelease state.SurfaceTexture

    member _.Gpu = gpu
    member _.Window = window

    interface IPresenter with
        member _.BeginFrame(info) =
            if not (ensureResources info.Metrics) then
                None
            else
                match acquireFrame () with
                | None ->
                    Logger.debug LogArea.Render (obj ()) "Frame skipped: WebGPU surface unavailable."
                    None
                | Some state ->
                    frame <- Some state
                    let scene = sceneTexture.Value

                    sceneRenderer
                    |> Option.iter (fun renderer ->
                        renderer.Render(
                            { Encoder = state.Encoder
                              Target = scene
                              Width = width
                              Height = height
                              Timestamp = info.Timestamp
                              Elapsed = info.Elapsed }
                        ))

                    let renderer = uiRenderer.Value
                    renderer.BeginFrame(scale, width, height, scene.View)
                    Some(renderer :> ICanvas)

        member _.EndFrame() =
            match frame with
            | None -> ()
            | Some state ->
                frame <- None

                try
                    let renderer = uiRenderer.Value
                    renderer.Finish(state.Encoder, state.ColorView)

                    let mutable commands =
                        gpu.Api.CommandEncoderFinish(state.Encoder, NativePtr.nullPtr<CommandBufferDescriptor>)

                    if NativePtr.toNativeInt commands = 0n then
                        Logger.error LogArea.Render (obj ()) "WebGPU could not finish the frame command buffer."
                    else
                        try
                            gpu.Api.QueueSubmit(gpu.Queue, 1un, &&commands)
                            gpu.Poll false
                            gpu.PresentSurface()
                        finally
                            gpu.Api.CommandBufferRelease commands
                finally
                    releaseFrame state

    interface IDisposable with
        member _.Dispose() =
            if not disposed then
                disposed <- true
                frame |> Option.iter releaseFrame
                frame <- None
                uiRenderer |> Option.iter (fun renderer -> (renderer :> IDisposable).Dispose())

                sceneRenderer
                |> Option.iter (fun renderer ->
                    match renderer with
                    | :? IDisposable as disposable -> disposable.Dispose()
                    | _ -> ())

                sceneTexture |> Option.iter (fun texture -> (texture :> IDisposable).Dispose())
                (gpu :> IDisposable).Dispose()
