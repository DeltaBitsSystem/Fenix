namespace Fenix.Platform.Sdl

open System
open System.Threading
open System.Threading.Tasks
open Fenix.Core
open Fenix.Platform

type private SdlClipboard() =
    let mutable value = None
    interface IClipboard with
        member _.GetText _ = ValueTask<string option>(value)
        member _.SetText(text, _) = value <- Some text; ValueTask()

type SdlWindow(id, title, (size: Size)) =
    let nativeWindow = SdlNative.SDL_CreateWindow(title, int size.Width, int size.Height, 0UL)
    let dispatcher =
        { new IDispatcher with
            member _.CheckAccess() = true
            member _.Post f = f() }
    let frameEvents = new Event<int64 * TimeSpan>()
    let scheduler =
        { new IFrameScheduler with
            member _.FrameRequested = frameEvents.Publish
            member _.RequestFrame() = ()
            member _.Run() = ()
            member _.Stop() = () }
    let metrics: WindowMetrics =
        { LogicalSize = size
          PixelSize = { PixelSize.Width = int size.Width; Height = int size.Height }
          ScaleFactor = 1f
          SafeArea = Edges.Zero }
    let appEvents = new Event<ApplicationEvent>()
    let windowEvents = new Event<WindowEvent>()
    let inputEvents = new Event<InputEvent>()
    interface IWindow with
        member _.Id = id
        member _.Title with get () = title and set _ = ()
        member _.Metrics = metrics
        member _.ApplicationEvents = appEvents.Publish
        member _.WindowEvents = windowEvents.Publish
        member _.InputEvents = inputEvents.Publish
        member _.Clipboard = SdlClipboard() :> IClipboard
        member _.Dispatcher = dispatcher
        member _.Scheduler = scheduler
        member _.Show() = SdlNative.SDL_ShowWindow nativeWindow
        member _.Hide() = SdlNative.SDL_HideWindow nativeWindow
        member _.RequestFrame() = scheduler.RequestFrame()
        member _.Close() = ()
        member _.Dispose() = if nativeWindow <> nativeint 0 then SdlNative.SDL_DestroyWindow nativeWindow
