#nowarn "44"

namespace Fenix.Platform.Android

open System
open Android.Content
open Android.Graphics
open Android.OS
open Android.Text
open Android.Views
open Android.Views.InputMethods
open Fenix.Core
open Fenix.Platform

type private InsetsListener(density: unit -> float32, onSafeAreaChanged: Edges -> unit) =
    inherit Java.Lang.Object()

    interface View.IOnApplyWindowInsetsListener with
        member _.OnApplyWindowInsets(_, insets) =
            if not (isNull insets) then
                let d = density ()

                let safeArea =
                    if OperatingSystem.IsAndroidVersionAtLeast(30) then
                        let mask =
                            WindowInsets.Type.SystemBars()
                            ||| WindowInsets.Type.DisplayCutout()
                            ||| WindowInsets.Type.Ime()

                        let raw = insets.GetInsets(mask)

                        { Top = float32 raw.Top / d
                          Right = float32 raw.Right / d
                          Bottom = float32 raw.Bottom / d
                          Left = float32 raw.Left / d }
                    else
                        { Top = float32 insets.SystemWindowInsetTop / d
                          Right = float32 insets.SystemWindowInsetRight / d
                          Bottom = float32 insets.SystemWindowInsetBottom / d
                          Left = float32 insets.SystemWindowInsetLeft / d }

                onSafeAreaChanged safeArea

            insets

type private SurfaceCallback
    (
        onSurfaceCreated: Surface -> unit,
        onSurfaceSizeChanged: int -> int -> unit,
        onSurfaceDestroyed: unit -> unit,
        onRedraw: unit -> unit
    ) =
    inherit Java.Lang.Object()

    interface ISurfaceHolderCallback with
        member _.SurfaceCreated(holder) =
            if not (isNull holder) && not (isNull holder.Surface) then
                onSurfaceCreated holder.Surface

        member _.SurfaceChanged(_, _, width, height) = onSurfaceSizeChanged width height

        member _.SurfaceDestroyed(_) = onSurfaceDestroyed ()

    interface ISurfaceHolderCallback2 with
        member _.SurfaceRedrawNeeded(_) = onRedraw ()

type FenixSurfaceView
    (
        context: Context,
        isTextEditor: unit -> bool,
        onInput: InputEvent -> unit,
        onSurfaceCreated: Surface -> unit,
        onSurfaceSizeChanged: int -> int -> unit,
        onSurfaceDestroyed: unit -> unit,
        onSafeAreaChanged: Edges -> unit,
        onTouch: MotionEvent -> unit,
        onRedraw: unit -> unit
    ) as this =
    inherit SurfaceView(context)

    let density () =
        let value = this.Resources.DisplayMetrics.Density
        if value > 0f then value else 1f

    let insetsListener = new InsetsListener(density, onSafeAreaChanged)

    let surfaceCallback =
        new SurfaceCallback(onSurfaceCreated, onSurfaceSizeChanged, onSurfaceDestroyed, onRedraw)

    do
        this.Focusable <- true
        this.FocusableInTouchMode <- true
        this.Holder.AddCallback(surfaceCallback)
        this.SetOnApplyWindowInsetsListener(insetsListener)

    override _.OnCheckIsTextEditor() = isTextEditor ()

    override _.OnCreateInputConnection(outAttrs) =
        if not (isNull outAttrs) then
            outAttrs.InputType <- InputTypes.ClassText
            outAttrs.ImeOptions <- ImeFlags.NoExtractUi

        new FenixInputConnection(this, onInput) :> IInputConnection

    override _.OnTouchEvent(e) =
        if not (isNull e) then
            onTouch e
            true
        else
            false

type AndroidWindow(context: Context, initialTitle: string) =
    let dispatcher = AndroidDispatcher()
    let scheduler = new AndroidFrameScheduler()
    let appEvents = new Event<ApplicationEvent>()
    let windowEvents = new Event<WindowEvent>()
    let inputEvents = new Event<InputEvent>()
    let clipboard = AndroidClipboard(context) :> IClipboard
    let cursorService = AndroidCursorService() :> ICursorService

    let density () =
        let value = context.Resources.DisplayMetrics.Density
        if value > 0f then value else 1f

    let mutable title = initialTitle
    let mutable nativeSurface: Surface option = None
    let mutable disposed = false
    let mutable activePointerId: int option = None

    let mutable metrics =
        let dm = context.Resources.DisplayMetrics
        let d = density ()

        { LogicalSize =
            { Width = float32 dm.WidthPixels / d
              Height = float32 dm.HeightPixels / d }
          PixelSize =
            { Width = dm.WidthPixels
              Height = dm.HeightPixels }
          ScaleFactor = d
          SafeArea = Edges.Zero }

    let mutable textInputOpt: AndroidTextInputService option = None

    let publishInput evt = inputEvents.Trigger evt

    let updateMetrics (next: WindowMetrics) =
        if next <> metrics then
            metrics <- next
            windowEvents.Trigger(MetricsChanged next)
            scheduler.RequestFrame()

    let handleTouch (e: MotionEvent) =
        let d = density ()
        let action = e.ActionMasked
        let actionIndex = e.ActionIndex
        let timestampNs = e.EventTime * 1_000_000L

        let emitForIndex index changedButton buttons =
            let pointerId = e.GetPointerId(index)

            let pos =
                { X = e.GetX(index) / d
                  Y = e.GetY(index) / d }

            publishInput (
                Pointer
                    { Id = int64 pointerId
                      Kind = Touch
                      Position = pos
                      ChangedButton = changedButton
                      Buttons = buttons
                      Pressure = Some(e.GetPressure(index))
                      WheelDelta = { X = 0f; Y = 0f }
                      Modifiers =
                        { Ctrl = false
                          Shift = false
                          Alt = false
                          Meta = false }
                      Timestamp = timestampNs }
            )

        match action with
        | MotionEventActions.Down ->
            let pointerId = e.GetPointerId(0)
            activePointerId <- Some pointerId
            emitForIndex 0 (Some Primary) (Set.singleton Primary)
        | MotionEventActions.PointerDown ->
            if activePointerId.IsNone then
                let pointerId = e.GetPointerId(actionIndex)
                activePointerId <- Some pointerId
                emitForIndex actionIndex (Some Primary) (Set.singleton Primary)
        | MotionEventActions.Move ->
            match activePointerId with
            | Some pointerId ->
                let index = e.FindPointerIndex(pointerId)

                if index >= 0 then
                    emitForIndex index None (Set.singleton Primary)
            | None -> ()
        | MotionEventActions.Up ->
            match activePointerId with
            | Some pointerId ->
                let index = e.FindPointerIndex(pointerId)
                activePointerId <- None

                if index >= 0 then
                    emitForIndex index (Some Primary) Set.empty
            | None -> ()
        | MotionEventActions.PointerUp ->
            let pointerId = e.GetPointerId(actionIndex)

            if activePointerId = Some pointerId then
                activePointerId <- None
                emitForIndex actionIndex (Some Primary) Set.empty
        | MotionEventActions.Cancel ->
            match activePointerId with
            | Some pointerId ->
                let index = max 0 (e.FindPointerIndex(pointerId))
                activePointerId <- None
                emitForIndex index None Set.empty
            | None -> ()
        | _ -> ()

    let surfaceView =
        new FenixSurfaceView(
            context,
            (fun () ->
                match textInputOpt with
                | Some svc -> svc.IsActive
                | None -> false),
            publishInput,
            (fun surface ->
                nativeSurface <- Some surface
                windowEvents.Trigger(SurfaceChanged SurfaceAvailable)
                scheduler.RequestFrame()),
            (fun pixelWidth pixelHeight ->
                let d = density ()

                updateMetrics
                    { metrics with
                        LogicalSize =
                            { Width = float32 pixelWidth / d
                              Height = float32 pixelHeight / d }
                        PixelSize =
                            { Width = pixelWidth
                              Height = pixelHeight }
                        ScaleFactor = d }),
            (fun () ->
                nativeSurface <- None
                windowEvents.Trigger(SurfaceChanged SurfaceUnavailable)),
            (fun safeArea -> updateMetrics { metrics with SafeArea = safeArea }),
            handleTouch,
            (fun () -> scheduler.RequestFrame())
        )

    let textInput =
        let svc = AndroidTextInputService(surfaceView)
        textInputOpt <- Some svc
        svc :> ITextInputService

    let fileDialogs = AndroidFileDialogs context

    member _.SurfaceView = surfaceView
    member _.FileDialogs = fileDialogs
    member _.NativeSurface = nativeSurface
    member _.PublishApplicationEvent evt = appEvents.Trigger evt
    member _.Pause() = scheduler.Pause()
    member _.Resume() = scheduler.Resume()

    interface IWindow with
        member _.Id = "android-main"

        member _.Title
            with get () = title
            and set value = title <- value

        // An Android activity fills its window; the system owns its size.
        member _.Resize _ = ()
        member _.SetFullscreen _ = ()
        member _.SetIcon(_, _, _) = ()

        member _.Metrics = metrics
        member _.ApplicationEvents = appEvents.Publish
        member _.WindowEvents = windowEvents.Publish
        member _.InputEvents = inputEvents.Publish
        member _.Clipboard = clipboard

        member _.FileDialogs = fileDialogs :> IFileDialogs

        member _.Cursor = cursorService
        member _.TextInput = textInput
        member _.Dispatcher = dispatcher :> IDispatcher
        member _.Scheduler = scheduler :> IFrameScheduler

        member _.Show() =
            windowEvents.Trigger(VisibilityChanged true)

        member _.Hide() =
            windowEvents.Trigger(VisibilityChanged false)

        member _.RequestFrame() = scheduler.RequestFrame()
        member _.Close() = ()

    interface IDisposable with
        member _.Dispose() =
            if not disposed then
                disposed <- true
                scheduler.Stop()
                nativeSurface <- None
                surfaceView.Dispose()
                scheduler.Dispose()
