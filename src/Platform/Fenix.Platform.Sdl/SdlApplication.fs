namespace Fenix.Platform.Sdl

open System
open Fenix.Core
open Fenix.Platform

type SdlApplicationHost() =
    let dispatcher =
        { new IDispatcher with
            member _.CheckAccess() = true
            member _.Post f = f() }
    let mutable windows: IWindow list = []
    let mutable stopped = false
    do if SdlNative.SDL_Init 0u <> 0 then failwith "SDL3 initialization failed"
    interface IApplicationHost with
        member _.Dispatcher = dispatcher
        member _.Windows = windows
        member _.CreateWindow(title, size) =
            let window = new SdlWindow(Guid.NewGuid().ToString("N"), title, size) :> IWindow
            windows <- window :: windows
            window
        member _.Run() = while not stopped do SdlNative.SDL_PumpEvents(); System.Threading.Thread.Sleep 16
        member _.Shutdown() = stopped <- true
        member _.Dispose() = windows |> List.iter (fun w -> w.Dispose()); windows <- []; SdlNative.SDL_Quit()
