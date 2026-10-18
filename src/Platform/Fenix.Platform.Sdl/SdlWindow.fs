namespace Fenix.Platform.Sdl

open System
open System.Collections.Concurrent
open System.Collections.Generic
open System.Diagnostics
open System.Runtime.InteropServices
open System.Threading
open System.Threading.Tasks
open Fenix.Core
open Fenix.Platform

type private SdlClipboard() =
    let mutable value = None

    interface IClipboard with
        member _.GetText _ = ValueTask<string option>(value)

        member _.SetText(text, _) =
            value <- Some text
            ValueTask()

type internal SdlDispatcher(wake: unit -> unit) =
    let queue = ConcurrentQueue<unit -> unit>()
    let loopThreadId = Thread.CurrentThread.ManagedThreadId

    member _.Drain() =
        let mutable action = Unchecked.defaultof<unit -> unit>

        while queue.TryDequeue(&action) do
            action ()

    interface IDispatcher with
        member _.CheckAccess() =
            Thread.CurrentThread.ManagedThreadId = loopThreadId

        member _.Post action =
            queue.Enqueue action
            wake ()

type internal SdlWindowBinding =
    { WindowId: uint32
      HasPendingFrame: unit -> bool
      HandleEvent: uint32 -> nativeint -> unit
      FireFrame: unit -> unit
      Drain: unit -> unit
      PublishApplicationEvent: ApplicationEvent -> unit
      IsClosed: unit -> bool }

type internal SdlEventLoop() =
    let buffer = Marshal.AllocHGlobal SdlNative.eventSize
    let wakeBuffer = Marshal.AllocHGlobal SdlNative.eventSize
    let pushLock = obj ()
    let bindings = Dictionary<uint32, SdlWindowBinding>()
    let gate = obj ()
    let stopped = new ManualResetEventSlim(false)
    let clock = Stopwatch.StartNew()
    let mutable running = false
    let mutable disposed = false

    let wakeType =
        lazy
            (let registered = SdlNative.SDL_RegisterEvents 1
             if registered = 0u then SdlNative.EventUser else registered)

    do
        let zeros = Array.zeroCreate<byte> SdlNative.eventSize
        Marshal.Copy(zeros, 0, buffer, zeros.Length)
        Marshal.Copy(zeros, 0, wakeBuffer, zeros.Length)

    let wake () =
        lock pushLock (fun () ->
            Marshal.WriteInt32(wakeBuffer, 0, int wakeType.Value)
            SdlNative.SDL_PushEvent wakeBuffer |> ignore)

    let snapshot () =
        lock gate (fun () -> bindings.Values |> Seq.toArray)

    let findByWindowId windowId =
        lock gate (fun () ->
            match bindings.TryGetValue windowId with
            | true, binding -> Some binding
            | _ -> None)

    member _.Elapsed = clock.Elapsed

    member _.Register(binding) =
        lock gate (fun () -> bindings[binding.WindowId] <- binding)

    member _.Unregister(windowId) =
        lock gate (fun () -> bindings.Remove windowId |> ignore)

    member _.Wake() = wake ()

    member _.Dispose() =
        if not disposed then
            disposed <- true
            Marshal.FreeHGlobal buffer
            Marshal.FreeHGlobal wakeBuffer

    member _.Stop() =
        lock gate (fun () -> running <- false)
        wake ()

    member this.Run() =
        let acquired =
            lock gate (fun () ->
                if running || disposed then
                    false
                else
                    running <- true
                    true)

        if disposed then
            ()
        elif not acquired then
            stopped.Wait()
        else
            let started = snapshot ()
            started |> Array.iter (fun binding -> binding.PublishApplicationEvent Started)

            try
                while running do
                    let windows = snapshot ()

                    let pendingFrame =
                        windows |> Array.exists (fun binding -> binding.HasPendingFrame())

                    let timeout = if pendingFrame then 0 else -1

                    if SdlNative.SDL_WaitEventTimeout(buffer, timeout) then
                        let dispatchEvent () =
                            let eventType = uint32 (Marshal.ReadInt32(buffer, 0))

                            if eventType = SdlNative.EventQuit then
                                windows |> Array.iter (fun binding -> binding.HandleEvent eventType buffer)
                            else
                                let windowId = uint32 (Marshal.ReadInt32(buffer, 16))

                                let target =
                                    match findByWindowId windowId with
                                    | Some binding -> Some binding
                                    | None -> if windows.Length = 1 then Some windows[0] else None

                                target |> Option.iter (fun binding -> binding.HandleEvent eventType buffer)

                        dispatchEvent ()

                        while SdlNative.SDL_PollEvent buffer do
                            dispatchEvent ()

                    let windows = snapshot ()
                    windows |> Array.iter (fun binding -> binding.Drain())
                    windows |> Array.iter (fun binding -> binding.FireFrame())

                    if
                        windows.Length > 0
                        && (windows |> Array.forall (fun binding -> binding.IsClosed()))
                    then
                        running <- false
            finally
                let windows = snapshot ()

                windows
                |> Array.iter (fun binding -> binding.PublishApplicationEvent ShuttingDown)

                windows |> Array.iter (fun binding -> binding.PublishApplicationEvent Shutdown)
                lock gate (fun () -> running <- false)
                stopped.Set()

type SdlWindow internal (title: string, size: Size, loop: SdlEventLoop) =
    let nativeWindow =
        SdlNative.SDL_CreateWindow(title, int size.Width, int size.Height, 0UL)

    let windowId =
        if nativeWindow = nativeint 0 then
            0u
        else
            SdlNative.SDL_GetWindowID nativeWindow

    let dispatcher = SdlDispatcher(loop.Wake)
    let clipboard = SdlClipboard() :> IClipboard
    let frameEvents = new Event<int64 * TimeSpan>()
    let appEvents = new Event<ApplicationEvent>()
    let windowEvents = new Event<WindowEvent>()
    let inputEvents = new Event<InputEvent>()
    let mutable pendingFrame = 0
    let mutable closed = false
    let mutable disposed = false
    let mutable titleValue = title

    let fallbackMetrics =
        { LogicalSize = size
          PixelSize =
            { PixelSize.Width = max 1 (int size.Width)
              Height = max 1 (int size.Height) }
          ScaleFactor = 1f
          SafeArea = Edges.Zero }

    let readMetrics () =
        if nativeWindow = nativeint 0 then
            fallbackMetrics
        else
            let mutable logicalWidth = int size.Width
            let mutable logicalHeight = int size.Height
            SdlNative.SDL_GetWindowSize(nativeWindow, &logicalWidth, &logicalHeight)
            let mutable pixelWidth = logicalWidth
            let mutable pixelHeight = logicalHeight

            SdlNative.SDL_GetWindowSizeInPixels(nativeWindow, &pixelWidth, &pixelHeight)
            |> ignore

            let scale =
                let reported = SdlNative.SDL_GetWindowDisplayScale nativeWindow

                if reported > 0f then
                    reported
                elif logicalWidth > 0 then
                    float32 pixelWidth / float32 logicalWidth
                else
                    1f

            let safeArea =
                let mutable rect: SdlRect =
                    { X = 0
                      Y = 0
                      W = logicalWidth
                      H = logicalHeight }

                if SdlNative.SDL_GetWindowSafeArea(nativeWindow, &rect) then
                    { Left = float32 rect.X
                      Top = float32 rect.Y
                      Right = max 0f (float32 (logicalWidth - rect.X - rect.W))
                      Bottom = max 0f (float32 (logicalHeight - rect.Y - rect.H)) }
                else
                    Edges.Zero

            { LogicalSize =
                { Width = float32 logicalWidth
                  Height = float32 logicalHeight }
              PixelSize =
                { PixelSize.Width = pixelWidth
                  Height = pixelHeight }
              ScaleFactor = scale
              SafeArea = safeArea }

    let mutable metrics = readMetrics ()

    let requestFrame () =
        if Interlocked.Exchange(&pendingFrame, 1) = 0 then
            loop.Wake()

    let fireFrame () =
        if Interlocked.Exchange(&pendingFrame, 0) = 1 then
            frameEvents.Trigger(int64 (SdlNative.SDL_GetTicks()), loop.Elapsed)

    let closeRequested () =
        if not closed then
            use source = new CancellationTokenSource()
            windowEvents.Trigger(CloseRequested source.Token)

            if not source.IsCancellationRequested then
                closed <- true

    let refreshMetrics () =
        metrics <- readMetrics ()
        windowEvents.Trigger(MetricsChanged metrics)
        requestFrame ()

    let handleEvent (eventType: uint32) (_: nativeint) =
        match eventType with
        | SdlNative.EventQuit
        | SdlNative.EventWindowCloseRequested -> closeRequested ()
        | SdlNative.EventWindowShown ->
            windowEvents.Trigger(VisibilityChanged true)
            windowEvents.Trigger(SurfaceChanged SurfaceAvailable)
            requestFrame ()
        | SdlNative.EventWindowHidden ->
            windowEvents.Trigger(VisibilityChanged false)
            windowEvents.Trigger(SurfaceChanged SurfaceUnavailable)
        | SdlNative.EventWindowExposed ->
            windowEvents.Trigger(SurfaceChanged SurfaceAvailable)
            requestFrame ()
        | SdlNative.EventWindowMinimized -> windowEvents.Trigger(SurfaceChanged SurfaceUnavailable)
        | SdlNative.EventWindowMaximized
        | SdlNative.EventWindowRestored ->
            refreshMetrics ()
            windowEvents.Trigger(SurfaceChanged SurfaceAvailable)
        | SdlNative.EventWindowResized
        | SdlNative.EventWindowPixelSizeChanged -> refreshMetrics ()
        | SdlNative.EventWindowFocusGained ->
            appEvents.Trigger Activated
            windowEvents.Trigger(FocusChanged true)
        | SdlNative.EventWindowFocusLost ->
            appEvents.Trigger Deactivated
            windowEvents.Trigger(FocusChanged false)
        | _ -> ()

    let scheduler =
        { new IFrameScheduler with
            member _.FrameRequested = frameEvents.Publish
            member _.RequestFrame() = requestFrame ()
            member _.Run() = loop.Run()
            member _.Stop() = loop.Stop() }

    let binding =
        { WindowId = windowId
          HasPendingFrame = (fun () -> Volatile.Read(&pendingFrame) = 1)
          HandleEvent = handleEvent
          FireFrame = fireFrame
          Drain = (fun () -> dispatcher.Drain())
          PublishApplicationEvent = (fun evt -> appEvents.Trigger evt)
          IsClosed = (fun () -> closed) }

    do loop.Register binding

    member _.NativeHandle = nativeWindow

    interface IWindow with
        member _.Id = if windowId = 0u then title else string windowId

        member _.Title
            with get () = titleValue
            and set value =
                titleValue <- value

                if nativeWindow <> nativeint 0 then
                    SdlNative.SDL_SetWindowTitle(nativeWindow, value) |> ignore

        member _.Metrics = metrics
        member _.ApplicationEvents = appEvents.Publish
        member _.WindowEvents = windowEvents.Publish
        member _.InputEvents = inputEvents.Publish
        member _.Clipboard = clipboard
        member _.Dispatcher = dispatcher :> IDispatcher
        member _.Scheduler = scheduler

        member _.Show() =
            if nativeWindow <> nativeint 0 then
                SdlNative.SDL_ShowWindow nativeWindow |> ignore

        member _.Hide() =
            if nativeWindow <> nativeint 0 then
                SdlNative.SDL_HideWindow nativeWindow |> ignore

        member _.RequestFrame() = requestFrame ()
        member _.Close() = closeRequested ()

        member _.Dispose() =
            if not disposed then
                disposed <- true
                closed <- true
                loop.Unregister windowId

                if nativeWindow <> nativeint 0 then
                    SdlNative.SDL_DestroyWindow nativeWindow
