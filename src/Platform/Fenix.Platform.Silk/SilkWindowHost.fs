namespace Fenix.Platform.Silk

open System
open System.Reactive.Subjects
open Silk.NET.Windowing
open Silk.NET.Input
open Silk.NET.OpenGL
open SkiaSharp
open Fenix.Core
open Fenix.Platform
open Fenix.Render
open Fenix.Render.Skia

type SilkWindowHost(options: WindowOptions) =
    let window = Window.Create(options)
    let eventSubject = new Subject<InputEvent>()
    let mutable grContext: GRContext option = None
    let mutable skSurfaceRef: SKSurface option = None
    let mutable onFrame: (ICanvas -> unit) option = None
    let mutable glApi: GL option = None
    let mutable lastMousePos: Point = { X = 0f; Y = 0f }
    let clipboard = SilkClipboard() :> IClipboard

    let ensureGrContext () =
        match grContext with
        | Some ctx -> ctx
        | None ->
            Logger.info LogArea.Platform (obj ()) "Creating GRContext (Skia GL)"
            let gl = GL.GetApi(window)
            glApi <- Some gl

            let ctx =
                SkiaBridge.createGrContext (fun name ->
                    match gl.Context.TryGetProcAddress(name) with
                    | true, ptr -> ptr
                    | false, _ -> nativeint 0)

            grContext <- Some ctx
            ctx

    let recreateSurface (width: int) (height: int) =
        skSurfaceRef |> Option.iter (fun s -> (s :> IDisposable).Dispose())
        let ctx = ensureGrContext ()
        let surface = SkiaBridge.createSurfaceForWindow ctx width height
        skSurfaceRef <- Some surface
        surface

    do
        window.add_Load (fun () ->
            try
                Logger.info
                    LogArea.Platform
                    (obj ())
                    (sprintf "Load event. Window size: %dx%d" window.Size.X window.Size.Y)

                let input = window.CreateInput()

                for kb in input.Keyboards do
                    kb.add_KeyDown (fun _ key modifiers ->
                        let mapped = Interop.mapKey key
                        let mods = Interop.currentModifiers kb

                        if mods.Ctrl then
                            match mapped with
                            | KeyC -> eventSubject.OnNext(Copy)
                            | KeyX -> eventSubject.OnNext(Cut)
                            | KeyV -> eventSubject.OnNext(Paste(clipboard.GetText() |> Option.defaultValue ""))
                            | _ -> ()

                        eventSubject.OnNext(KeyDown(mapped, mods)))

                    kb.add_KeyUp (fun _ key _ ->
                        eventSubject.OnNext(KeyUp(Interop.mapKey key, Interop.currentModifiers kb)))

                    kb.add_KeyChar (fun _ c -> eventSubject.OnNext(TextInput(string c)))

                for mouse in input.Mice do
                    mouse.add_MouseMove (fun _ pos ->
                        lastMousePos <- { X = pos.X; Y = pos.Y }
                        eventSubject.OnNext(MouseMove lastMousePos))

                    mouse.add_MouseDown (fun _ button ->
                        eventSubject.OnNext(MouseDown(Interop.mapMouseButton button, lastMousePos)))

                    mouse.add_MouseUp (fun _ button ->
                        eventSubject.OnNext(MouseUp(Interop.mapMouseButton button, lastMousePos)))

                FontCache.clear ()
                Logger.debug LogArea.Platform (obj ()) "FontCache cleared"
                recreateSurface window.Size.X window.Size.Y |> ignore
                Logger.info LogArea.Platform (obj ()) (sprintf "Surface created: %dx%d" window.Size.X window.Size.Y)
            with ex ->
                Logger.error LogArea.Platform (obj ()) (sprintf "Load error: %s" ex.Message))

        window.add_Resize (fun size ->
            try
                eventSubject.OnNext(
                    Resize
                        { Width = float32 size.X
                          Height = float32 size.Y }
                )

                recreateSurface size.X size.Y |> ignore
                Logger.debug LogArea.Platform (obj ()) (sprintf "Resize: %dx%d" size.X size.Y)
            with ex ->
                Logger.error LogArea.Platform (obj ()) (sprintf "Resize error: %s" ex.Message))

        window.add_Render (fun _ ->
            Logger.debug LogArea.Render (obj ()) "Silk.NET render callback invoked"

            match onFrame, skSurfaceRef with
            | Some frameFn, Some surface ->
                try
                    let canvas = SkiaCanvas(surface.Canvas) :> ICanvas
                    frameFn canvas
                    grContext |> Option.iter (fun ctx -> ctx.Flush())
                with ex ->
                    Logger.error LogArea.Render (obj ()) (sprintf "Render error: %s\n%s" ex.Message ex.StackTrace)
            | onFr, surf ->
                Logger.warn
                    LogArea.Render
                    (obj ())
                    (sprintf "Render skipped: onFrame=%b skSurface=%b" onFr.IsSome surf.IsSome))

    member _.OnRenderFrame(fn: ICanvas -> unit) = onFrame <- Some fn

    interface IWindowHost with
        member _.Size =
            { Width = float32 window.Size.X
              Height = float32 window.Size.Y }

        member _.Title
            with get () = window.Title
            and set v = window.Title <- v

        member _.Events = eventSubject :> IObservable<InputEvent>
        member _.Clipboard = clipboard

        member _.RequestFrame(callback) =
            window.add_Update (fun delta -> callback (float32 delta))

        member _.OnRender(fn) = onFrame <- Some fn
        member _.Invalidate() = ()
        member _.Run() = window.Run()
        member _.Close() = window.Close()

    interface IDisposable with
        member _.Dispose() =
            skSurfaceRef |> Option.iter (fun s -> (s :> IDisposable).Dispose())
            grContext |> Option.iter (fun c -> c.Dispose())
            eventSubject.Dispose()
