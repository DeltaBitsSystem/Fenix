namespace Fenix.Platform.Sdl

open Fenix.Core
open Fenix.Platform

type SdlApplicationHost() =
    let loop = SdlEventLoop()
    let dispatcher = SdlDispatcher(loop.Wake)
    let mutable windows: IWindow list = []
    let mutable trays: ITrayIcon list = []
    let mutable stopped = false
    let mutable disposed = false

    do
        if not (SdlNative.SDL_Init(SdlNative.InitVideo ||| SdlNative.InitEvents)) then
            failwithf "SDL3 initialization failed: %s" (SdlNative.lastError ())

    interface IApplicationHost with
        member _.Dispatcher = dispatcher :> IDispatcher
        member _.Windows = windows

        member _.CreateWindow(title, size) =
            let window = new SdlWindow(title, size, loop) :> IWindow
            windows <- window :: windows
            window

        member _.Run() =
            if not stopped then
                loop.Run()

        member _.Shutdown() =
            stopped <- true
            loop.Stop()

        member _.Dispose() =
            if not disposed then
                disposed <- true
                trays |> List.iter (fun tray -> tray.Dispose())
                trays <- []
                windows |> List.iter (fun window -> window.Dispose())
                windows <- []
                loop.Stop()
                loop.Dispose()
                // Only what this host started: an open audio device outlives the windows.
                SdlNative.SDL_QuitSubSystem(SdlNative.InitVideo ||| SdlNative.InitEvents)

    interface ITrayHost with
        member _.CreateTray(icon, content) =
            let tray = SdlTrayIcon.TryCreate(icon, content)
            tray |> Option.iter (fun tray -> trays <- tray :: trays)
            tray
