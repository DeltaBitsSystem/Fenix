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
    {
        WindowId: uint32
        /// Milliseconds until a requested frame is due, or -1 when none was requested.
        FrameDelay: unit -> int
        HandleEvent: uint32 -> nativeint -> unit
        FireFrame: unit -> unit
        Drain: unit -> unit
        PublishApplicationEvent: ApplicationEvent -> unit
        IsClosed: unit -> bool
    }

type internal SdlEventLoop() =
    let buffer = Marshal.AllocHGlobal SdlNative.eventSize
    let wakeBuffer = Marshal.AllocHGlobal SdlNative.eventSize
    let pushLock = obj ()
    let bindings = Dictionary<uint32, SdlWindowBinding>()
    // Replaced, never written: the loop reads it several times per frame without copying.
    let mutable windows: SdlWindowBinding[] = [||]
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

    let snapshot () = Volatile.Read &windows

    let findByWindowId windowId =
        lock gate (fun () ->
            match bindings.TryGetValue windowId with
            | true, binding -> Some binding
            | _ -> None)

    let dispatchEvent (windows: SdlWindowBinding[]) =
        let eventType = uint32 (Marshal.ReadInt32(buffer, 0))

        if eventType = SdlNative.EventQuit then
            for binding in windows do
                binding.HandleEvent eventType buffer
        else
            let windowId = uint32 (Marshal.ReadInt32(buffer, SdlInput.windowIdOffset eventType))

            match findByWindowId windowId with
            | Some binding -> binding.HandleEvent eventType buffer
            | None when windows.Length = 1 -> windows[0].HandleEvent eventType buffer
            | None -> ()

    member _.Elapsed = clock.Elapsed

    member _.Register(binding) =
        lock gate (fun () ->
            bindings[binding.WindowId] <- binding
            Volatile.Write(&windows, Seq.toArray bindings.Values))

    member _.Unregister(windowId) =
        lock gate (fun () ->
            bindings.Remove windowId |> ignore
            Volatile.Write(&windows, Seq.toArray bindings.Values))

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
                // Before a paced frame this polls thousands of times per second: a turn without events
                // must not allocate.
                while running do
                    let windows = snapshot ()

                    let mutable timeout = -1

                    for binding in windows do
                        let delay = binding.FrameDelay()

                        if delay >= 0 && (timeout < 0 || delay < timeout) then
                            timeout <- delay

                    if SdlNative.SDL_WaitEventTimeout(buffer, timeout) then
                        dispatchEvent windows

                        while SdlNative.SDL_PollEvent buffer do
                            dispatchEvent windows

                    let windows = snapshot ()
                    let mutable isOpen = windows.Length = 0

                    for binding in windows do
                        binding.Drain()

                    for binding in windows do
                        binding.FireFrame()

                    for binding in windows do
                        if not (binding.IsClosed()) then
                            isOpen <- true

                    if not isOpen then
                        running <- false
            finally
                let windows = snapshot ()

                windows
                |> Array.iter (fun binding -> binding.PublishApplicationEvent ShuttingDown)

                windows |> Array.iter (fun binding -> binding.PublishApplicationEvent Shutdown)
                lock gate (fun () -> running <- false)
                stopped.Set()

type SdlWindow internal (title: string, size: Size, loop: SdlEventLoop) =
    // FENIX_SCALE renders at a fixed pixel density whatever the display reports: a capture at 2
    // keeps the layout of a 1x window with twice the pixels, which is what store stills and
    // README media need. The window opens with that many pixels, and pointer positions are
    // divided back into logical units.
    let densityOverride =
        match
            Single.TryParse(
                Environment.GetEnvironmentVariable "FENIX_SCALE",
                Globalization.NumberStyles.Float,
                Globalization.CultureInfo.InvariantCulture
            )
        with
        | true, value when value > 0f -> Some value
        | _ -> None

    let density = defaultArg densityOverride 1f

    let nativeWindow =
        SdlNative.SDL_CreateWindow(
            title,
            int (size.Width * density),
            int (size.Height * density),
            SdlNative.WindowResizable
        )

    let windowId =
        if nativeWindow = nativeint 0 then
            0u
        else
            SdlNative.SDL_GetWindowID nativeWindow

    let dispatcher = SdlDispatcher(loop.Wake)
    let clipboard = SdlClipboard(nativeWindow) :> IClipboard
    let fileDialogs = SdlFileDialogs(nativeWindow, dispatcher) :> IFileDialogs
    let cursorService = SdlCursorService()
    let textInputService = SdlTextInputService(nativeWindow) :> ITextInputService
    let frameEvents = new Event<int64 * TimeSpan>()
    let appEvents = new Event<ApplicationEvent>()
    let windowEvents = new Event<WindowEvent>()
    let inputEvents = new Event<InputEvent>()
    let deviceInputs = DeviceInputQueue 256
    let mutable captured = false
    // Bit set of who asked for the next frame.
    let uiFrame = 1
    let sceneFrame = 2
    let mutable pendingFrame = 0
    let mutable frameIsSceneOnly = false
    let mutable maxSceneFrames = 0
    let mutable sceneFrameDue = 0L
    let mutable closed = false
    let mutable disposed = false
    let mutable titleValue = title
    let mutable mouseButtons: Set<PointerButton> = Set.empty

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

                if densityOverride.IsSome then
                    density
                elif reported > 0f then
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
                match densityOverride with
                | Some value ->
                    { Width = float32 pixelWidth / value
                      Height = float32 pixelHeight / value }
                | None ->
                    { Width = float32 logicalWidth
                      Height = float32 logicalHeight }
              PixelSize =
                { PixelSize.Width = pixelWidth
                  Height = pixelHeight }
              ScaleFactor = scale
              SafeArea = safeArea }

    let mutable metrics = readMetrics ()

    let publishInput (event: InputEvent) =
        match densityOverride, event with
        | Some value, Pointer pointer ->
            inputEvents.Trigger(
                Pointer
                    { pointer with
                        Position =
                            { X = pointer.Position.X / value
                              Y = pointer.Position.Y / value } }
            )
        | _ -> inputEvents.Trigger event

    let requestFrame () =
        if Interlocked.Or(&pendingFrame, uiFrame) &&& uiFrame = 0 then
            loop.Wake()

    let ticksUntilDue () =
        let pending = Volatile.Read(&pendingFrame)

        if pending = sceneFrame && maxSceneFrames > 0 then
            max 0L (sceneFrameDue - Stopwatch.GetTimestamp())
        else
            0L

    // The wait has millisecond precision and may wake late, so the last two milliseconds poll.
    let frameDelay () =
        if Volatile.Read(&pendingFrame) = 0 then
            -1
        else
            max 0 (int (ticksUntilDue () * 1000L / Stopwatch.Frequency) - 1)

    let fireFrame () =
        if Volatile.Read(&pendingFrame) <> 0 && ticksUntilDue () = 0L then
            let requested = Interlocked.Exchange(&pendingFrame, 0)
            frameIsSceneOnly <- requested = sceneFrame

            if maxSceneFrames > 0 then
                let interval = Stopwatch.Frequency / int64 maxSceneFrames
                sceneFrameDue <- FramePace.next interval sceneFrameDue (Stopwatch.GetTimestamp())

            frameEvents.Trigger(int64 (SdlNative.SDL_GetTicks()), loop.Elapsed)

    let now () = int64 (SdlNative.SDL_GetTicksNS())

    let setCaptured value =
        if captured <> value then
            captured <- value

            if nativeWindow <> nativeint 0 then
                SdlNative.SDL_SetWindowRelativeMouseMode(nativeWindow, value) |> ignore

            deviceInputs.Enqueue(DeviceInput.create DeviceInputKind.Released 0 (now ()))

    let closeRequested () =
        if not closed then
            let mutable cancelled = false

            windowEvents.Trigger(CloseRequested { Cancel = fun () -> cancelled <- true })

            if not cancelled then
                closed <- true

    let refreshMetrics () =
        metrics <- readMetrics ()
        windowEvents.Trigger(MetricsChanged metrics)
        requestFrame ()

    let handleEvent (eventType: uint32) (buffer: nativeint) =
        let readInt offset = Marshal.ReadInt32(buffer, offset)
        let readUInt32 offset = uint32 (readInt offset)

        let readFloat offset =
            BitConverter.Int32BitsToSingle(readInt offset)

        let readTimestamp () = Marshal.ReadInt64(buffer, 8)

        let readUtf8 offset =
            Marshal.PtrToStringUTF8(Marshal.ReadIntPtr(buffer, offset))

        let currentModifiers () = int (SdlNative.SDL_GetModState())

        match eventType with
        | _ when captured && SdlInput.isDeviceEvent eventType ->
            match SdlInput.readDeviceInput eventType buffer with
            | ValueSome input -> deviceInputs.Enqueue input
            | ValueNone -> ()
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
            setCaptured false
            appEvents.Trigger Deactivated
            windowEvents.Trigger(FocusChanged false)
        | eventType when SdlInput.publishesKeyEvent eventType ->
            let scancode = readInt 24
            let nativeCode = readInt 28
            let modifiers = Marshal.ReadInt16(buffer, 32) |> int
            let isRepeat = Marshal.ReadByte(buffer, 37) <> 0uy

            publishInput (Key(SdlInput.mapKeyEvent scancode nativeCode modifiers isRepeat (readTimestamp ())))
        | SdlNative.EventKeyUp -> ()
        | SdlNative.EventTextInput ->
            let text = readUtf8 24

            if not (String.IsNullOrEmpty text) then
                publishInput (TextCommitted text)
        | SdlNative.EventTextEditing ->
            let text = readUtf8 24
            publishInput (SdlInput.mapComposition text (readInt 32) (readInt 36))
        | SdlNative.EventMouseMotion ->
            let which = readUInt32 20

            if not (SdlInput.isSyntheticMouse which) then
                let buttonState = readUInt32 24
                mouseButtons <- SdlInput.buttonsFromMask buttonState

                publishInput (
                    Pointer(
                        SdlInput.mouseMotion
                            (readFloat 28)
                            (readFloat 32)
                            buttonState
                            (currentModifiers ())
                            (readTimestamp ())
                    )
                )
        | SdlNative.EventMouseButtonDown
        | SdlNative.EventMouseButtonUp ->
            let which = readUInt32 20

            if not (SdlInput.isSyntheticMouse which) then
                let button = int (Marshal.ReadByte(buffer, 24))
                let isDown = eventType = SdlNative.EventMouseButtonDown

                let pointer =
                    SdlInput.mouseButton
                        (readFloat 28)
                        (readFloat 32)
                        button
                        isDown
                        mouseButtons
                        (currentModifiers ())
                        (readTimestamp ())

                mouseButtons <- pointer.Buttons
                publishInput (Pointer pointer)
        | SdlNative.EventDropFile ->
            match readUtf8 40 with
            | null
            | "" -> ()
            | path -> windowEvents.Trigger(FileDropped path)
        | SdlNative.EventMouseWheel ->
            let delta = SdlInput.mapWheelDelta (readInt 32) (readFloat 24) (readFloat 28)

            publishInput (
                Pointer(
                    SdlInput.mouseWheel
                        (readFloat 36)
                        (readFloat 40)
                        mouseButtons
                        delta
                        (currentModifiers ())
                        (readTimestamp ())
                )
            )
        | SdlNative.EventFingerDown
        | SdlNative.EventFingerUp
        | SdlNative.EventFingerMotion
        | SdlNative.EventFingerCanceled ->
            let fingerId = Marshal.ReadInt64(buffer, 24)
            let width = metrics.LogicalSize.Width
            let height = metrics.LogicalSize.Height
            let pressure = readFloat 48

            let changedButton, buttons =
                match eventType with
                | SdlNative.EventFingerDown -> Some Primary, Set.singleton Primary
                | SdlNative.EventFingerUp -> Some Primary, Set.empty
                | SdlNative.EventFingerCanceled -> None, Set.empty
                | _ -> None, Set.singleton Primary

            publishInput (
                Pointer(
                    SdlInput.touchPointer
                        fingerId
                        width
                        height
                        (readFloat 32)
                        (readFloat 36)
                        changedButton
                        buttons
                        pressure
                        (currentModifiers ())
                        (readTimestamp ())
                )
            )
        | SdlNative.EventPenDown
        | SdlNative.EventPenUp ->
            let penId = int64 (readUInt32 20)
            let buttons = SdlInput.penButtonsFromState (readUInt32 24)

            publishInput (
                Pointer(
                    SdlInput.penPointer
                        penId
                        (readFloat 28)
                        (readFloat 32)
                        buttons
                        (Some Primary)
                        None
                        (currentModifiers ())
                        (readTimestamp ())
                )
            )
        | SdlNative.EventPenButtonDown
        | SdlNative.EventPenButtonUp ->
            let penId = int64 (readUInt32 20)
            let buttons = SdlInput.penButtonsFromState (readUInt32 24)
            let button = int (Marshal.ReadByte(buffer, 36))

            publishInput (
                Pointer(
                    SdlInput.penPointer
                        penId
                        (readFloat 28)
                        (readFloat 32)
                        buttons
                        (Some(SdlInput.penPointerButton button))
                        None
                        (currentModifiers ())
                        (readTimestamp ())
                )
            )
        | SdlNative.EventPenMotion ->
            let penId = int64 (readUInt32 20)
            let buttons = SdlInput.penButtonsFromState (readUInt32 24)

            publishInput (
                Pointer(
                    SdlInput.penPointer
                        penId
                        (readFloat 28)
                        (readFloat 32)
                        buttons
                        None
                        None
                        (currentModifiers ())
                        (readTimestamp ())
                )
            )
        | SdlNative.EventPenAxis ->
            let penId = int64 (readUInt32 20)
            let buttons = SdlInput.penButtonsFromState (readUInt32 24)
            let x = readFloat 28
            let y = readFloat 32

            match SdlInput.penPressure (readInt 36) (readFloat 40) with
            | Some pressure ->
                publishInput (
                    Pointer(
                        SdlInput.penPointer
                            penId
                            x
                            y
                            buttons
                            None
                            (Some pressure)
                            (currentModifiers ())
                            (readTimestamp ())
                    )
                )
            | None -> ()
        | _ -> ()

    let scheduler =
        { new IFrameScheduler with
            member _.FrameRequested = frameEvents.Publish
            member _.RequestFrame() = requestFrame ()
            member _.Run() = loop.Run()
            member _.Stop() = loop.Stop() }

    let binding =
        { WindowId = windowId
          FrameDelay = frameDelay
          HandleEvent = handleEvent
          FireFrame = fireFrame
          Drain = (fun () -> dispatcher.Drain())
          PublishApplicationEvent = (fun evt -> appEvents.Trigger evt)
          IsClosed = (fun () -> closed) }

    do loop.Register binding

    member _.NativeHandle = nativeWindow

    interface IDeviceInput with
        member _.Captured
            with get () = captured
            and set value = setCaptured value

        member _.TryRead() = deviceInputs.TryDequeue()
        member _.Post input = deviceInputs.Enqueue input
        member _.Now = now ()

    interface ISceneFrames with
        member _.RequestSceneFrame() =
            Interlocked.Or(&pendingFrame, sceneFrame) |> ignore

        member _.FrameIsSceneOnly = frameIsSceneOnly

        member _.MaxSceneFramesPerSecond
            with get () = maxSceneFrames
            and set value = maxSceneFrames <- max 0 value

    interface IWindow with
        member _.Id = if windowId = 0u then title else string windowId

        member _.Title
            with get () = titleValue
            and set value =
                titleValue <- value

                if nativeWindow <> nativeint 0 then
                    SdlNative.SDL_SetWindowTitle(nativeWindow, value) |> ignore

        // SDL sizes are logical points on every platform it supports, the same unit as Size.
        member _.Resize(size: Size) =
            if nativeWindow <> nativeint 0 then
                SdlNative.SDL_SetWindowSize(
                    nativeWindow,
                    int (round (size.Width * density)),
                    int (round (size.Height * density))
                )
                |> ignore

        member _.SetIcon(width, height, rgba: byte[]) =
            if
                nativeWindow <> nativeint 0
                && width > 0
                && height > 0
                && rgba.Length = width * height * 4
            then
                let pinned = GCHandle.Alloc(rgba, GCHandleType.Pinned)

                try
                    let surface =
                        SdlNative.SDL_CreateSurfaceFrom(
                            width,
                            height,
                            SdlNative.PixelFormatRgbaBytes,
                            pinned.AddrOfPinnedObject(),
                            width * 4
                        )

                    if surface <> nativeint 0 then
                        // The window keeps its own copy.
                        SdlNative.SDL_SetWindowIcon(nativeWindow, surface) |> ignore
                        SdlNative.SDL_DestroySurface surface
                finally
                    pinned.Free()

        member _.SetFullscreen(fullscreen: bool) =
            if nativeWindow <> nativeint 0 then
                SdlNative.SDL_SetWindowFullscreen(nativeWindow, fullscreen) |> ignore

        member _.Metrics = metrics
        member _.ApplicationEvents = appEvents.Publish
        member _.WindowEvents = windowEvents.Publish
        member _.InputEvents = inputEvents.Publish
        member _.Clipboard = clipboard
        member _.FileDialogs = fileDialogs
        member _.Cursor = cursorService :> ICursorService
        member _.TextInput = textInputService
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
                cursorService.Dispose()
                loop.Unregister windowId

                if nativeWindow <> nativeint 0 then
                    SdlNative.SDL_DestroyWindow nativeWindow
