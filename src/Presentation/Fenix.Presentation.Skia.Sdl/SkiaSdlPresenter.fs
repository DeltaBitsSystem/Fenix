namespace Fenix.Presentation.Skia.Sdl

open System
open System.Runtime.InteropServices
open SkiaSharp
open Fenix.Core
open Fenix.Platform
open Fenix.Platform.Sdl
open Fenix.Presentation
open Fenix.Render
open Fenix.Render.Skia

module internal SdlPresentNative =
    [<Literal>]
    let Library = "SDL3"

    // SDL_PIXELFORMAT_BGRA32 aliases ARGB8888 on little-endian (memory order B,G,R,A),
    // which matches Skia's Bgra8888 pixel layout.
    [<Literal>]
    let PixelFormatBgra32 = 0x16362004u

    [<DllImport(Library, CallingConvention = CallingConvention.Cdecl)>]
    extern nativeint SDL_GetWindowSurface(nativeint window)

    [<DllImport(Library, CallingConvention = CallingConvention.Cdecl)>]
    extern nativeint SDL_CreateSurfaceFrom(int width, int height, uint32 format, nativeint pixels, int pitch)

    [<DllImport(Library, CallingConvention = CallingConvention.Cdecl)>]
    [<return: MarshalAs(UnmanagedType.I1)>]
    extern bool SDL_BlitSurfaceScaled(nativeint src, nativeint srcRect, nativeint dst, nativeint dstRect, int scaleMode)

    [<DllImport(Library, CallingConvention = CallingConvention.Cdecl)>]
    [<return: MarshalAs(UnmanagedType.I1)>]
    extern bool SDL_UpdateWindowSurface(nativeint window)

    [<DllImport(Library, CallingConvention = CallingConvention.Cdecl)>]
    extern void SDL_DestroySurface(nativeint surface)

    [<DllImport(Library, CallingConvention = CallingConvention.Cdecl)>]
    extern string SDL_GetError()

type SkiaSdlPresenter(window: IWindow) =
    let nativeWindow =
        match window with
        | :? SdlWindow as sdlWindow -> sdlWindow.NativeHandle
        | _ -> nativeint 0

    let mutable pixelBuffer = nativeint 0
    let mutable surface: SKSurface option = None
    let mutable bufferWidth = 0
    let mutable bufferHeight = 0
    let mutable begun = false

    let releaseBuffers () =
        surface |> Option.iter (fun value -> value.Dispose())
        surface <- None

        if pixelBuffer <> nativeint 0 then
            Marshal.FreeHGlobal pixelBuffer
            pixelBuffer <- nativeint 0

        bufferWidth <- 0
        bufferHeight <- 0

    let ensureBuffers (metrics: WindowMetrics) =
        let width = metrics.PixelSize.Width
        let height = metrics.PixelSize.Height

        if width <> bufferWidth || height <> bufferHeight then
            releaseBuffers ()

            if width > 0 && height > 0 then
                bufferWidth <- width
                bufferHeight <- height
                pixelBuffer <- Marshal.AllocHGlobal(width * height * 4)

                surface <-
                    Some(
                        SKSurface.Create(
                            SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul),
                            pixelBuffer,
                            width * 4
                        )
                    )

    let windowSurface () =
        if nativeWindow = nativeint 0 then
            nativeint 0
        else
            SdlPresentNative.SDL_GetWindowSurface nativeWindow

    let present () =
        match surface with
        | None -> ()
        | Some value ->
            value.Canvas.Flush()
            let target = windowSurface ()

            if target = nativeint 0 then
                failwithf "SDL presentation failed: window surface unavailable: %s" (SdlPresentNative.SDL_GetError())

            let source =
                SdlPresentNative.SDL_CreateSurfaceFrom(
                    bufferWidth,
                    bufferHeight,
                    SdlPresentNative.PixelFormatBgra32,
                    pixelBuffer,
                    bufferWidth * 4
                )

            if source = nativeint 0 then
                failwithf
                    "SDL presentation failed: surface wrapper creation failed: %s"
                    (SdlPresentNative.SDL_GetError())

            let blitted =
                SdlPresentNative.SDL_BlitSurfaceScaled(source, nativeint 0, target, nativeint 0, 1)

            SdlPresentNative.SDL_DestroySurface source

            if not blitted then
                failwithf "SDL presentation failed: blit failed: %s" (SdlPresentNative.SDL_GetError())

            if not (SdlPresentNative.SDL_UpdateWindowSurface nativeWindow) then
                failwithf "SDL presentation failed: window update failed: %s" (SdlPresentNative.SDL_GetError())

    interface IPresenter with
        member _.BeginFrame(info) =
            ensureBuffers info.Metrics

            match surface with
            | Some value when windowSurface () <> nativeint 0 ->
                let canvas = value.Canvas

                let scale =
                    if info.Metrics.ScaleFactor > 0f then
                        info.Metrics.ScaleFactor
                    else
                        1f

                canvas.ResetMatrix()
                canvas.Scale scale
                begun <- true
                Some(SkiaCanvas(canvas) :> ICanvas)
            | _ ->
                Logger.debug LogArea.Render (obj ()) "Frame skipped: presentation surface unavailable"
                None

        member _.EndFrame() =
            if begun then
                begun <- false
                present ()

        member _.Dispose() =
            begun <- false
            releaseBuffers ()
