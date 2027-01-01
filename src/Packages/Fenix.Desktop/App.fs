namespace Fenix.Desktop

open System
open System.IO
open Fenix.Core
open Fenix.Dsl
open Fenix.Elmish
open Fenix.Gpu
open Fenix.Platform
open Fenix.Platform.Sdl
open Fenix.Presentation
open Fenix.Presentation.WebGPU.Sdl
open Fenix.Render

type SceneSource<'model, 'msg> =
    | FromModel of 'model
    | AfterMessages of 'msg list

/// A named state of the application, rendered by `--fenix-snapshots`.
type Scene<'model, 'msg> =
    { Name: string
      Source: SceneSource<'model, 'msg>
      Size: Size option }

module Scene =
    let ofModel name model =
        { Name = name
          Source = FromModel model
          Size = None }

    /// The model reached by running `messages` through `update` from `init`.
    /// Commands are not executed, so scenes stay deterministic.
    let afterMessages name messages =
        { Name = name
          Source = AfterMessages messages
          Size = None }

    let withSize width height (scene: Scene<'model, 'msg>) =
        { scene with
            Size = Some({ Width = width; Height = height }: Size) }

/// A 3D scene drawn behind the UI: the presenter creates it on the window's GPU device
/// and renders it every frame before the UI composes over it. `Sync` hands each new
/// model to the scene on the UI thread, so the scene follows Elmish state without the
/// model holding GPU objects.
type SceneHost<'model> =
    { Create: GpuDevice -> ISceneRenderer
      Sync: 'model -> unit }

/// How a window that animates presents: the mode, and the highest frame rate of its scene (0 for no limit).
type FramePresentation =
    { Preference: PresentPreference
      MaxFramesPerSecond: int }

    static member Default =
        { Preference = PresentPreference.VSync
          MaxFramesPerSecond = 0 }

/// Drives a running window from a script: send messages, wait for a state, capture what
/// the window presents. Every member is safe to call from the script's thread. Used for
/// screenshot runs, recordings and end-to-end checks of real frames, 3D scene included.
type Automation<'model, 'msg> internal (window: IWindow, presenter: WebGpuSdlPresenter, inject: InputEvent -> unit) =
    let sync = obj ()
    let mutable model: 'model option = None
    let mutable dispatch: ('msg -> unit) option = None
    let mutable rectLookup: ElementRectLookup option = None

    let newSignal () =
        Threading.Tasks.TaskCompletionSource<unit>(Threading.Tasks.TaskCreationOptions.RunContinuationsAsynchronously)

    let mutable changed = newSignal ()

    member internal _.Publish(next: 'model) =
        let signal =
            lock sync (fun () ->
                model <- Some next
                let previous = changed
                changed <- newSignal ()
                previous)

        signal.TrySetResult() |> ignore

    member internal _.Attach(send: 'msg -> unit) =
        lock sync (fun () -> dispatch <- Some send)

    member internal _.AttachLookup(lookup: ElementRectLookup) =
        lock sync (fun () -> rectLookup <- Some lookup)

    /// Live backend, adapter and frame pacing diagnostics from the presenter.
    member _.Diagnostics: PresenterDiagnostics = presenter.Diagnostics

    /// The latest model the program produced.
    member _.Model: 'model =
        lock sync (fun () ->
            match model with
            | Some current -> current
            | None -> invalidOp "The program has not produced a model yet.")

    member _.Dispatch(message: 'msg) =
        match lock sync (fun () -> dispatch) with
        | Some send -> send message
        | None -> invalidOp "The program has not started yet."

    /// Completes with true as soon as a model satisfies `predicate`, or false after `timeout`.
    /// It wakes on every new model, never on a polling interval.
    member this.WaitUntil(predicate: 'model -> bool, timeout: TimeSpan) : Threading.Tasks.Task<bool> =
        task {
            let clock = Diagnostics.Stopwatch.StartNew()
            let mutable result = None

            while result.IsNone do
                let signal, current = lock sync (fun () -> changed.Task, model)

                if current |> Option.exists predicate then
                    result <- Some true
                else
                    let remaining = timeout - clock.Elapsed

                    if remaining <= TimeSpan.Zero then
                        result <- Some false
                    else
                        let! _ = Threading.Tasks.Task.WhenAny(signal, Threading.Tasks.Task.Delay remaining)
                        ()

            return result.Value
        }

    /// Completes after the window presents its next frame, and asks for that frame.
    member _.NextFrame() : Threading.Tasks.Task<int64> =
        let presented =
            Threading.Tasks.TaskCompletionSource<int64>(
                Threading.Tasks.TaskCreationOptions.RunContinuationsAsynchronously
            )

        window.Dispatcher.Post(fun () ->
            let mutable subscription: IDisposable = null

            subscription <-
                presenter.Presented.Subscribe(fun count ->
                    if presented.TrySetResult count && not (isNull subscription) then
                        subscription.Dispose())

            window.RequestFrame())

        presented.Task

    /// The pixels of the next presented frame.
    member _.Capture() : Threading.Tasks.Task<CapturedFrame> = presenter.CaptureNextFrame()

    /// Writes the next presented frame to a PNG file.
    member this.CaptureTo(path: string) : Threading.Tasks.Task =
        task {
            let! frame = this.Capture()

            match Path.GetDirectoryName path with
            | null
            | "" -> ()
            | directory -> Directory.CreateDirectory directory |> ignore

            Fenix.Render.WebGPU.CanvasCapture.writePixels path frame.Width frame.Height frame.Rgba
        }

    /// Size of the window's drawable area in physical pixels.
    member _.PixelSize = window.Metrics.PixelSize

    /// Size of the window in the logical units layout uses; PixelSize divided by the scale.
    member _.LogicalSize = window.Metrics.LogicalSize

    /// Resizes the window, as a user dragging its edge would; the next frames use the new size.
    member _.Resize(width: float32, height: float32) =
        window.Dispatcher.Post(fun () -> window.Resize { Width = width; Height = height })

    /// Resizes the window and completes once the platform reports matching logical dimensions (or times out).
    member _.ResizeAsync(width: float32, height: float32, ?timeout: TimeSpan) : Threading.Tasks.Task<bool> =
        let limit = defaultArg timeout (TimeSpan.FromSeconds 5.0)

        let matches (size: Size) =
            abs (size.Width - width) < 1f && abs (size.Height - height) < 1f

        let resized =
            Threading.Tasks.TaskCompletionSource<bool>(
                Threading.Tasks.TaskCreationOptions.RunContinuationsAsynchronously
            )

        let mutable subscription: IDisposable = null

        window.Dispatcher.Post(fun () ->
            if matches window.Metrics.LogicalSize then
                resized.TrySetResult true |> ignore
            else
                subscription <-
                    window.WindowEvents.Subscribe(fun ev ->
                        match ev with
                        | MetricsChanged metrics when matches metrics.LogicalSize ->
                            if resized.TrySetResult true && not (isNull subscription) then
                                subscription.Dispose()
                        | _ -> ())

                window.Resize { Width = width; Height = height })

        task {
            let! completed = Threading.Tasks.Task.WhenAny(resized.Task, Threading.Tasks.Task.Delay limit)

            if completed <> (resized.Task :> Threading.Tasks.Task) then
                resized.TrySetResult false |> ignore

                window.Dispatcher.Post(fun () ->
                    if not (isNull subscription) then
                        subscription.Dispose())

            return! resized.Task
        }

    member _.SetFullscreen(fullscreen: bool) =
        window.Dispatcher.Post(fun () -> window.SetFullscreen fullscreen)

    /// Toggles fullscreen and completes once the platform reports a metrics change (or times out).
    member _.SetFullscreenAsync(fullscreen: bool, ?timeout: TimeSpan) : Threading.Tasks.Task<bool> =
        let limit = defaultArg timeout (TimeSpan.FromSeconds 2.0)

        let changed =
            Threading.Tasks.TaskCompletionSource<bool>(
                Threading.Tasks.TaskCreationOptions.RunContinuationsAsynchronously
            )

        let mutable subscription: IDisposable = null

        window.Dispatcher.Post(fun () ->
            subscription <-
                window.WindowEvents.Subscribe(fun ev ->
                    match ev with
                    | MetricsChanged _ ->
                        if changed.TrySetResult true && not (isNull subscription) then
                            subscription.Dispose()
                    | _ -> ())

            window.SetFullscreen fullscreen)

        task {
            let! completed = Threading.Tasks.Task.WhenAny(changed.Task, Threading.Tasks.Task.Delay limit)

            if completed <> (changed.Task :> Threading.Tasks.Task) then
                changed.TrySetResult false |> ignore

                window.Dispatcher.Post(fun () ->
                    if not (isNull subscription) then
                        subscription.Dispose())

            return! changed.Task
        }

    /// Delivers an input event as if the platform had sent it: it goes through hit testing,
    /// focus, drag and scroll like real input. Positions are logical.
    member _.Input(event: InputEvent) =
        window.Dispatcher.Post(fun () -> inject event)

    member private this.Mouse
        (position: Point, changed: PointerButton option, buttons: Set<PointerButton>, wheel: Point)
        =
        this.Input(
            Pointer
                { Id = 1L
                  Kind = Mouse
                  Position = position
                  ChangedButton = changed
                  Buttons = buttons
                  Pressure = None
                  WheelDelta = wheel
                  Modifiers =
                    { Ctrl = false
                      Shift = false
                      Alt = false
                      Meta = false }
                  Timestamp = Diagnostics.Stopwatch.GetTimestamp() }
        )

    /// Turns the mouse wheel over a point, as the platform reports it: a positive deltaY turns up
    /// and shows content above. A magnitude up to 1.5 counts notches, larger values pixels.
    member this.Scroll(x: float32, y: float32, deltaY: float32) =
        this.Mouse({ X = x; Y = y }, None, Set.empty, { X = 0f; Y = deltaY })

    /// Presses, releases and so clicks the primary button at a point.
    member this.Click(x: float32, y: float32) =
        this.Mouse({ X = x; Y = y }, Some Primary, Set.singleton Primary, { X = 0f; Y = 0f })
        this.Mouse({ X = x; Y = y }, Some Primary, Set.empty, { X = 0f; Y = 0f })

    /// Drags with the primary button from one point to another in a few moves, enough to pass
    /// a drag threshold and to let hover follow.
    member this.Drag(fromX: float32, fromY: float32, toX: float32, toY: float32) =
        this.Mouse({ X = fromX; Y = fromY }, Some Primary, Set.singleton Primary, { X = 0f; Y = 0f })

        for step in 1..8 do
            let t = float32 step / 8f

            this.Mouse(
                { X = fromX + (toX - fromX) * t
                  Y = fromY + (toY - fromY) * t },
                None,
                Set.singleton Primary,
                { X = 0f; Y = 0f }
            )

        this.Mouse({ X = toX; Y = toY }, Some Primary, Set.empty, { X = 0f; Y = 0f })

    /// Logical bounds of the element with `key` in the latest laid-out frame (scroll-adjusted).
    member _.TryElementRect(key: string) : Rect option =
        match lock sync (fun () -> rectLookup) with
        | Some lookup -> lookup.TryFind key
        | None -> None

    /// Clicks the center of the laid-out element with `key`.
    member this.ClickKey(key: string) =
        match this.TryElementRect key with
        | Some rect -> this.Click(rect.X + rect.Width / 2f, rect.Y + rect.Height / 2f)
        | None -> invalidOp (sprintf "Element with key '%s' was not found in the current layout." key)

    /// Scrolls at the center of the laid-out element with `key`.
    member this.ScrollKey(key: string, deltaY: float32) =
        match this.TryElementRect key with
        | Some rect -> this.Scroll(rect.X + rect.Width / 2f, rect.Y + rect.Height / 2f, deltaY)
        | None -> invalidOp (sprintf "Element with key '%s' was not found in the current layout." key)

    /// Drags from the center of `fromKey` to the center of `toKey`.
    member this.DragKey(fromKey: string, toKey: string) =
        match this.TryElementRect fromKey, this.TryElementRect toKey with
        | Some fromRect, Some toRect ->
            this.Drag(
                fromRect.X + fromRect.Width / 2f,
                fromRect.Y + fromRect.Height / 2f,
                toRect.X + toRect.Width / 2f,
                toRect.Y + toRect.Height / 2f
            )
        | None, _ -> invalidOp (sprintf "Source element with key '%s' was not found in the current layout." fromKey)
        | _, None -> invalidOp (sprintf "Target element with key '%s' was not found in the current layout." toKey)

/// One line of the tray menu.
type TrayItem<'msg> =
    | TrayAction of label: string * message: 'msg
    | TrayDivider

/// The application's icon in the system's notification area, read from the model. It shows the window's icon.
type Tray<'msg> =
    {
        Tooltip: string
        Items: TrayItem<'msg> list
        /// Sent when the icon itself is clicked. None opens the menu instead.
        Activated: 'msg option
    }

module Tray =
    let content (tray: Tray<'msg>) : TrayContent =
        { Tooltip = tray.Tooltip
          Entries =
            tray.Items
            |> List.map (function
                | TrayAction(label, _) -> TrayCommand label
                | TrayDivider -> TraySeparator) }

    let message (tray: Tray<'msg>) (event: TrayEvent) : 'msg option =
        match event with
        | TrayActivated -> tray.Activated
        | TrayCommandChosen index ->
            match List.tryItem index tray.Items with
            | Some(TrayAction(_, message)) -> Some message
            | _ -> None

type App<'model, 'msg> =
    { Title: string
      Icon: ImageData option
      Size: Size
      Program: Program<'model, 'msg, Element>
      Theme: 'model -> Theme
      Scale: 'model -> float32
      Presentation: 'model -> FramePresentation
      Fullscreen: 'model -> bool
      Closing: 'model -> bool
      Visible: 'model -> bool
      Tray: 'model -> Tray<'msg> option
      TrayRefused: 'msg option
      WindowTitle: ('model -> string) option
      CloseRequest: 'model -> 'msg option
      DroppedFile: string -> 'msg option
      Resized: Size -> 'msg option
      CaptureKey: bool
      DeviceInput: (IDeviceInput -> unit) option
      MapInput: InputEvent -> 'msg option
      Scenes: Scene<'model, 'msg> list
      Scene3D: SceneHost<'model> option
      ViewportScenes: Map<string, SceneHost<'model>>
      Script: (Automation<'model, 'msg> -> Threading.Tasks.Task<int>) option }

type internal SnapshotOptions =
    { Directory: string
      Scale: float32
      Filter: string option
      Check: bool
      Tolerance: int }

module App =
    let create title (program: Program<'model, 'msg, Element>) : App<'model, 'msg> =
        { Title = title
          Icon = None
          Size = ({ Width = 960f; Height = 640f }: Size)
          Program = program
          Theme = fun _ -> Themes.dark
          Scale = fun _ -> 1f
          Presentation = fun _ -> FramePresentation.Default
          Fullscreen = fun _ -> false
          Closing = fun _ -> false
          Visible = fun _ -> true
          Tray = fun _ -> None
          TrayRefused = None
          WindowTitle = None
          CloseRequest = fun _ -> None
          DroppedFile = fun _ -> None
          Resized = fun _ -> None
          CaptureKey = true
          DeviceInput = None
          MapInput = fun _ -> None
          Scenes = []
          Scene3D = None
          ViewportScenes = Map.empty
          Script = None }

    let withSize width height (app: App<'model, 'msg>) =
        { app with
            Size = ({ Width = width; Height = height }: Size) }

    /// The window's picture in the task bar and the window switcher. A square of 256 pixels scales down well everywhere.
    let withIcon (icon: ImageData) (app: App<'model, 'msg>) = { app with Icon = Some icon }

    let withTheme theme (app: App<'model, 'msg>) = { app with Theme = theme }

    /// Interface scale read from the model: 1.25 draws the whole UI a quarter larger. Viewport
    /// scenes keep rendering at the pixels they cover. See ScaledWindow for the accepted range.
    let withScale scale (app: App<'model, 'msg>) = { app with Scale = scale }

    /// Present mode and frame limit read from the model, applied while the window runs.
    let withPresentation presentation (app: App<'model, 'msg>) =
        { app with Presentation = presentation }

    /// Whether the window covers the screen, read from the model.
    let withFullscreen fullscreen (app: App<'model, 'msg>) = { app with Fullscreen = fullscreen }

    /// Closes the window, and so ends the program, once the model says so.
    let withClosing closing (app: App<'model, 'msg>) = { app with Closing = closing }

    /// Whether the window is on screen, read from the model. A hidden window keeps the program running, such as
    /// behind a tray icon.
    let withVisible visible (app: App<'model, 'msg>) = { app with Visible = visible }

    /// An icon in the system's notification area, read from the model. Where the system has none the program runs
    /// without it, so a window hidden behind it needs another way back.
    let withTray tray (app: App<'model, 'msg>) = { app with Tray = tray }

    /// Sent once when the system refuses the tray icon, so the program keeps its window instead of hiding it.
    let withTrayRefused message (app: App<'model, 'msg>) = { app with TrayRefused = Some message }

    /// The window's title read from the model, such as the name of the open document.
    let withWindowTitle title (app: App<'model, 'msg>) = { app with WindowTitle = Some title }

    /// Asked when the user closes the window. A message keeps it open and is dispatched, so the program can offer to
    /// save; `withClosing` closes it later without asking again.
    let withCloseRequest request (app: App<'model, 'msg>) = { app with CloseRequest = request }

    /// Turns the path of a file dropped on the window into a message. Several files arrive one by one.
    let withDroppedFile map (app: App<'model, 'msg>) = { app with DroppedFile = map }

    /// Tells the program the size of its window in layout units: once at the start and then every time it changes, the
    /// scale included. A view that depends on the width reads it from the model. Scenes get the size they are drawn at.
    let withResized map (app: App<'model, 'msg>) = { app with Resized = map }

    /// Whether F12 writes a picture of the window to `FENIX_CAPTURE_DIR`. On by default; turn it off in an application
    /// that ships, or that uses F12 itself.
    let withCaptureKey enabled (app: App<'model, 'msg>) = { app with CaptureKey = enabled }

    /// Hands the window's raw keyboard and mouse to `attach` once, before the program starts.
    let withDeviceInput (attach: IDeviceInput -> unit) (app: App<'model, 'msg>) = { app with DeviceInput = Some attach }

    let withInput mapInput (app: App<'model, 'msg>) = { app with MapInput = mapInput }

    let withScenes scenes (app: App<'model, 'msg>) = { app with Scenes = scenes }

    /// Draws `create`'s scene behind the UI in the window. `sync` runs with every new
    /// model before the view, on the thread that renders, so it may touch the scene
    /// directly. Snapshots (`--fenix-snapshots`) stay UI-only.
    let withScene (create: GpuDevice -> 'scene) (sync: 'model -> 'scene -> unit) (app: App<'model, 'msg>) =
        let mutable created: 'scene option = None

        { app with
            Scene3D =
                Some
                    { Create =
                        fun gpu ->
                            let scene = create gpu
                            created <- Some scene
                            scene :> ISceneRenderer
                      Sync = fun model -> created |> Option.iter (sync model) } }

    /// Registers a named 3D scene drawn inside any `sceneView key` element in the UI.
    /// Created lazily when that `sceneView` is laid out, and synced on every model update.
    let withViewportScene
        (key: string)
        (create: GpuDevice -> 'scene)
        (sync: 'model -> 'scene -> unit)
        (app: App<'model, 'msg>)
        =
        let mutable created: 'scene option = None

        let host =
            { Create =
                fun gpu ->
                    let scene = create gpu
                    created <- Some scene
                    scene :> ISceneRenderer
              Sync = fun model -> created |> Option.iter (sync model) }

        { app with
            ViewportScenes = app.ViewportScenes.Add(key, host) }

    /// Runs `script` against the window once the program has started; the window closes
    /// when the script ends and the process exits with the code it returns. An exception
    /// in the script is printed and exits with 1.
    let withAutomation (script: Automation<'model, 'msg> -> Threading.Tasks.Task<int>) (app: App<'model, 'msg>) =
        { app with Script = Some script }

    let private argumentValue (flag: string) (args: string array) =
        args
        |> Array.tryFindIndex ((=) flag)
        |> Option.bind (fun index ->
            if index + 1 < args.Length then
                Some args.[index + 1]
            else
                None)

    let private configureLogging () =
        let level, areas =
            match Environment.GetEnvironmentVariable "FENIX_LOG" with
            | null
            | "" -> "warn", []
            | value ->
                match value.Split(':', 2) with
                | [| level; areas |] -> level, areas.Split(',', StringSplitOptions.RemoveEmptyEntries) |> List.ofArray
                | _ -> value, []

        let minimum =
            match level.ToLowerInvariant() with
            | "trace"
            | "verbose" -> LogLevel.Verbose
            | "debug" -> LogLevel.Debug
            | "info" -> LogLevel.Information
            | "error" -> LogLevel.Error
            | "off"
            | "none" -> LogLevel.Fatal
            | _ -> LogLevel.Warning

        Logger.setSink (StdErrSink(minimum, areas) :> ILogSink)

    let private sceneModel (app: App<'model, 'msg>) (scene: Scene<'model, 'msg>) =
        match scene.Source with
        | FromModel model -> model
        | AfterMessages messages ->
            let initial, _ = app.Program.Init()

            messages
            |> List.fold (fun model message -> app.Program.Update message model |> fst) initial

    let private scenesOf (app: App<'model, 'msg>) =
        match app.Scenes with
        | [] -> [ Scene.afterMessages "initial" [] ]
        | scenes -> scenes

    let private fileName (name: string) =
        let invalid = Path.GetInvalidFileNameChars()

        String(
            name
            |> Seq.map (fun c -> if Array.contains c invalid || c = ' ' then '-' else c)
            |> Seq.toArray
        )

    /// Renders every scene offscreen. In check mode, compares against the PNGs
    /// already in the directory and writes `.actual.png`/`.diff.png` on change.
    let snapshot
        (app: App<'model, 'msg>)
        (directory: string)
        (scale: float32)
        (filter: string option)
        (check: bool)
        (tolerance: int)
        =
        Directory.CreateDirectory directory |> ignore

        let scenes =
            scenesOf app
            |> List.filter (fun scene ->
                match filter with
                | Some text -> scene.Name.Contains(text, StringComparison.OrdinalIgnoreCase)
                | None -> true)

        let mutable failures = 0

        for scene in scenes do
            let size = scene.Size |> Option.defaultValue app.Size
            let model = sceneModel app scene

            let model =
                match app.Resized size with
                | Some message -> app.Program.Update message model |> fst
                | None -> model

            let theme = app.Theme model
            let element = app.Program.View model ignore
            let started = Diagnostics.Stopwatch.StartNew()
            let image = Snapshot.render size scale theme element
            let baseName = Path.Combine(directory, fileName scene.Name)
            let pngPath = baseName + ".png"

            if check then
                match Png.decodeFile pngPath with
                | Error _ ->
                    failures <- failures + 1
                    Snapshot.writePng (baseName + ".actual.png") image
                    printfn "NEW   %-28s no baseline at %s" scene.Name pngPath
                | Ok expected ->
                    let actual: ImageData =
                        { Width = image.PixelWidth
                          Height = image.PixelHeight
                          Pixels = image.Rgba }

                    match Snapshot.compare tolerance expected actual with
                    | diff, _ when diff.ChangedPixels = 0 ->
                        File.Delete(baseName + ".actual.png")
                        File.Delete(baseName + ".diff.png")
                        printfn "OK    %-28s %dx%d" scene.Name image.PixelWidth image.PixelHeight
                    | diff, diffImage ->
                        failures <- failures + 1
                        Snapshot.writePng (baseName + ".actual.png") image

                        diffImage
                        |> Option.iter (fun (diffImage: ImageData) ->
                            Fenix.Render.WebGPU.CanvasCapture.writePixels
                                (baseName + ".diff.png")
                                diffImage.Width
                                diffImage.Height
                                diffImage.Pixels)

                        printfn
                            "DIFF  %-28s %d pixels (%.3f%%), max delta %d%s"
                            scene.Name
                            diff.ChangedPixels
                            (diff.ChangedRatio * 100.0)
                            diff.MaxChannelDelta
                            (if diff.SizeMatches then "" else ", size changed")
            else
                Snapshot.writePng pngPath image
                Snapshot.writeSemantics (baseName + ".semantics.json") image

                printfn
                    "%-28s %dx%d  %4dms  %s"
                    scene.Name
                    image.PixelWidth
                    image.PixelHeight
                    started.ElapsedMilliseconds
                    pngPath

        if failures > 0 then 1 else 0

    let private captureDirectory () =
        match Environment.GetEnvironmentVariable "FENIX_CAPTURE_DIR" with
        | null
        | "" -> Path.Combine(Environment.CurrentDirectory, "captures")
        | directory -> directory

    let private runWindow (app: App<'model, 'msg>) =
        use host = new SdlApplicationHost()
        let window = (host :> IApplicationHost).CreateWindow(app.Title, app.Size)

        app.Icon
        |> Option.iter (fun icon -> window.SetIcon(icon.Width, icon.Height, icon.Pixels))

        use presenter =
            new WebGpuSdlPresenter(window, app.Scene3D |> Option.map (fun scene -> scene.Create))

        // Init runs once: the window needs the first model for its theme and scale before the loop starts, and a
        // program's init may open devices or read files that must not happen twice.
        let initialModel, initialCommand = app.Program.Init()
        let initialTheme = app.Theme initialModel
        let mutable scale = app.Scale initialModel
        let scaledWindow = ScaledWindow.create (fun () -> scale) window

        let applyPresentation model =
            let presentation = app.Presentation model
            presenter.PresentPreference <- presentation.Preference

            match window with
            | :? ISceneFrames as frames -> frames.MaxSceneFramesPerSecond <- presentation.MaxFramesPerSecond
            | _ -> ()

        let mutable fullscreen = false
        let mutable visible = true
        let mutable closing = false
        let mutable currentModel: 'model option = None
        let mutable send: ('msg -> unit) option = None
        let mutable trayIcon: ITrayIcon option = None
        let mutable shownTray: Tray<'msg> option = None
        let mutable trayRefused = false

        let applyTray model =
            let wanted = app.Tray model
            shownTray <- wanted

            match wanted, trayIcon, box host with
            | Some tray, Some icon, _ -> icon.Update(Tray.content tray)
            | Some tray, None, (:? ITrayHost as trays) when not trayRefused ->
                match trays.CreateTray(app.Icon, Tray.content tray) with
                | Some icon ->
                    icon.Events.Add(fun event ->
                        match shownTray, send with
                        | Some tray, Some dispatch -> Tray.message tray event |> Option.iter dispatch
                        | _ -> ())

                    trayIcon <- Some icon
                | None ->
                    trayRefused <- true

                    match app.TrayRefused, send with
                    | Some message, Some dispatch -> dispatch message
                    | _ -> ()
            | None, Some icon, _ ->
                icon.Dispose()
                trayIcon <- None
            | _ -> ()

        let applyWindow model =
            applyPresentation model
            let wanted = app.Fullscreen model

            if wanted <> fullscreen then
                fullscreen <- wanted
                window.SetFullscreen wanted

            let wantedVisible = app.Visible model

            if wantedVisible <> visible then
                visible <- wantedVisible

                if wantedVisible then window.Show() else window.Hide()

            applyTray model
            currentModel <- Some model

            app.WindowTitle
            |> Option.iter (fun title ->
                let title = title model

                if window.Title <> title then
                    window.Title <- title)

            if not closing && app.Closing model then
                closing <- true
                window.Dispatcher.Post(fun () -> window.Close())

        applyPresentation initialModel

        // An unattended run ends on time, with nobody there to answer a question.
        let unattended =
            not (String.IsNullOrEmpty(Environment.GetEnvironmentVariable "FENIX_QUIT_AFTER"))

        use _ =
            window.WindowEvents.Subscribe(fun event ->
                match event, currentModel, send with
                | CloseRequested request, Some model, Some dispatch when not closing && not unattended ->
                    match app.CloseRequest model with
                    | Some message ->
                        request.Cancel()
                        dispatch message
                    | None -> ()
                | FileDropped path, _, Some dispatch -> app.DroppedFile path |> Option.iter dispatch
                | _ -> ())

        match app.DeviceInput, window with
        | Some attach, (:? IDeviceInput as device) -> attach device
        | _ -> ()

        // Automation input joins the platform's stream, so scripted clicks, drags and wheel
        // turns take the same path through the runtime as a user's. Scripts take their points
        // from laid-out elements, which are already in scaled units.
        let injected = Event<InputEvent>()
        let inputEvents = Observable.merge scaledWindow.InputEvents injected.Publish

        let inputWindow =
            { new IWindow with
                member _.Id = window.Id

                member _.Title
                    with get () = window.Title
                    and set value = window.Title <- value

                member _.Metrics = scaledWindow.Metrics
                member _.ApplicationEvents = window.ApplicationEvents
                member _.WindowEvents = scaledWindow.WindowEvents
                member _.InputEvents = inputEvents
                member _.Clipboard = window.Clipboard
                member _.FileDialogs = window.FileDialogs
                member _.Cursor = window.Cursor
                member _.TextInput = scaledWindow.TextInput
                member _.Dispatcher = window.Dispatcher
                member _.Scheduler = window.Scheduler
                member _.Show() = window.Show()
                member _.Hide() = window.Hide()
                member _.RequestFrame() = window.RequestFrame()
                member _.Resize size = scaledWindow.Resize size
                member _.SetFullscreen value = window.SetFullscreen value
                member _.SetIcon(width, height, rgba) = window.SetIcon(width, height, rgba)
                member _.Close() = window.Close()
                member _.Dispose() = () }

        let mutable exitCode = 0
        let mutable latestModel: 'model option = None

        for KeyValue(key, host) in app.ViewportScenes do
            presenter.RegisterViewportScene(
                key,
                fun gpu ->
                    let renderer = host.Create gpu
                    latestModel |> Option.iter host.Sync
                    renderer
            )

        let program =
            if app.Scene3D.IsNone && Map.isEmpty app.ViewportScenes then
                app.Program
            else
                { app.Program with
                    View =
                        fun model dispatch ->
                            latestModel <- Some model
                            app.Scene3D |> Option.iter (fun scene -> scene.Sync model)

                            for KeyValue(_, host) in app.ViewportScenes do
                                host.Sync model

                            app.Program.View model dispatch }

        let mutable knownSize: Size option = None

        let tellSize () =
            let size = scaledWindow.Metrics.LogicalSize

            match send with
            | Some dispatch when knownSize <> Some size ->
                knownSize <- Some size
                app.Resized size |> Option.iter dispatch
            | _ -> ()

        use _ =
            window.WindowEvents.Subscribe(fun event ->
                match event with
                | MetricsChanged _ -> tellSize ()
                | _ -> ())

        // Set as the model changes, not in the view: the frame reads the metrics before it
        // computes the view, and both must use the same scale.
        let program =
            { program with
                Init =
                    fun () ->
                        let model, command = initialModel, initialCommand
                        scale <- app.Scale model
                        applyWindow model

                        let start (dispatch: 'msg -> unit) =
                            send <- Some dispatch
                            tellSize ()

                            if trayRefused then
                                app.TrayRefused |> Option.iter dispatch

                        model, command @ [ start ]
                Update =
                    fun message model ->
                        let next, command = program.Update message model
                        let nextScale = app.Scale next
                        let rescaled = nextScale <> scale
                        scale <- nextScale
                        applyWindow next

                        next,
                        (if rescaled then
                             command @ [ (fun _ -> tellSize ()) ]
                         else
                             command) }

        let mutable automationRef: Automation<'model, 'msg> option = None

        let program =
            match app.Script with
            | None -> program
            | Some script ->
                let automation = Automation<'model, 'msg>(window, presenter, injected.Trigger)
                automationRef <- Some automation

                let start (dispatch: 'msg -> unit) =
                    automation.Attach dispatch

                    Threading.Tasks.Task.Run(fun () ->
                        task {
                            try
                                let! code = script automation
                                exitCode <- code
                            with error ->
                                eprintfn "Automation failed: %O" error
                                exitCode <- 1

                            window.Dispatcher.Post(fun () ->
                                // A finished script ends the run whatever the program would ask a user.
                                closing <- true
                                window.Close())
                        }
                        :> Threading.Tasks.Task)
                    |> ignore

                { program with
                    Init =
                        fun () ->
                            let model, command = program.Init()
                            automation.Publish model
                            model, command @ [ start ]
                    Update =
                        fun message model ->
                            let next, command = program.Update message model
                            automation.Publish next
                            next, command }

        // Unattended captures for visual checks of animated windows, where a snapshot of the UI
        // alone is not enough: FENIX_CAPTURE_AT=seconds FENIX_CAPTURE_PATH=file. With several
        // moments, as in 5,7.5,10, each file has its own in the name.
        let captureTimers =
            let path = Environment.GetEnvironmentVariable "FENIX_CAPTURE_PATH"

            let moments =
                match Environment.GetEnvironmentVariable "FENIX_CAPTURE_AT" with
                | null -> [||]
                | text -> text.Split(',', StringSplitOptions.RemoveEmptyEntries ||| StringSplitOptions.TrimEntries)

            [ if not (String.IsNullOrWhiteSpace path) then
                  for moment in moments do
                      match
                          Double.TryParse(
                              moment,
                              Globalization.NumberStyles.Float,
                              Globalization.CultureInfo.InvariantCulture
                          )
                      with
                      | true, seconds when seconds >= 0.0 ->
                          let file =
                              if moments.Length = 1 then
                                  path
                              else
                                  Path.Combine(
                                      Path.GetDirectoryName path,
                                      $"{Path.GetFileNameWithoutExtension path}-{moment}{Path.GetExtension path}"
                                  )

                          new Threading.Timer(
                              (fun _ ->
                                  presenter.RequestCapture file
                                  eprintfn "Capture: %s" file),
                              null,
                              TimeSpan.FromSeconds seconds,
                              Threading.Timeout.InfiniteTimeSpan
                          )
                      | _ -> () ]

        use _ =
            { new IDisposable with
                member _.Dispose() =
                    for timer in captureTimers do
                        timer.Dispose() }

        let mapInput event =
            match event with
            | Key key when app.CaptureKey && key.Key = F12 && not key.IsRepeat ->
                let directory = captureDirectory ()
                Directory.CreateDirectory directory |> ignore

                let path =
                    Path.Combine(
                        directory,
                        sprintf "%s-%s.png" (fileName app.Title) (DateTime.Now.ToString "yyyyMMdd-HHmmss-fff")
                    )

                presenter.RequestCapture path
                eprintfn "Capture: %s" path
                None
            | _ ->
                let routedToViewport =
                    match event with
                    | Pointer pointer ->
                        presenter.ActiveViewports
                        |> List.rev
                        |> List.tryPick (fun (key, rect) ->
                            if rect.Contains pointer.Position then
                                match presenter.TryViewportScene key with
                                | Some(:? ISceneInput as sceneInput) when sceneInput.HandleInput event -> Some()
                                | _ -> None
                            else
                                None)
                        |> Option.isSome
                    | _ -> false

                if routedToViewport then
                    window.RequestFrame()
                    None
                else
                    match presenter.SceneRenderer with
                    | Some(:? ISceneInput as sceneInput) when sceneInput.HandleInput event ->
                        window.RequestFrame()
                        None
                    | _ -> app.MapInput event

        let onLookupReady (lookup: ElementRectLookup) =
            presenter.SetViewportSource lookup.FindSceneViewports
            automationRef |> Option.iter (fun automation -> automation.AttachLookup lookup)

        Render.runWithLookup
            inputWindow
            presenter
            initialTheme.Background
            app.Theme
            mapInput
            program.View
            onLookupReady
            program

        exitCode

    /// Runs the application. Recognized arguments:
    ///   --fenix-snapshots DIR [--fenix-scale N] [--fenix-scene TEXT] [--fenix-check] [--fenix-tolerance N]
    ///   --fenix-scenes            list scene names
    ///   --fenix-inspect OUT ...   semantic inspection (see Fenix.Elmish.Inspection)
    /// Environment: FENIX_LOG=level[:Area,...], FENIX_PROFILE=trace.json,
    /// FENIX_QUIT_AFTER=seconds, FENIX_CAPTURE_DIR=dir (F12 captures the window),
    /// FENIX_CAPTURE_AT=seconds[,seconds...] with FENIX_CAPTURE_PATH=file (unattended captures).
    let run (app: App<'model, 'msg>) : int =
        configureLogging ()
        let args = Environment.GetCommandLineArgs()

        if Array.contains "--fenix-scenes" args then
            for scene in scenesOf app do
                printfn "%s" scene.Name

            0
        else
            match argumentValue "--fenix-snapshots" args with
            | Some directory ->
                let scale =
                    argumentValue "--fenix-scale" args
                    |> Option.bind (fun value ->
                        match Single.TryParse(value, Globalization.CultureInfo.InvariantCulture) with
                        | true, scale when scale >= 1f && scale <= 4f -> Some scale
                        | _ -> None)
                    |> Option.defaultValue 2f

                let tolerance =
                    argumentValue "--fenix-tolerance" args
                    |> Option.bind (fun value ->
                        match Int32.TryParse value with
                        | true, value -> Some value
                        | _ -> None)
                    |> Option.defaultValue 2

                snapshot
                    app
                    directory
                    scale
                    (argumentValue "--fenix-scene" args)
                    (Array.contains "--fenix-check" args)
                    tolerance
            | None -> runWindow app
