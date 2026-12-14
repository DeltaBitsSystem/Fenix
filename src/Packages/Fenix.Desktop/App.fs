namespace Fenix.Desktop

open System
open System.IO
open Fenix.Core
open Fenix.Dsl
open Fenix.Elmish
open Fenix.Gpu
open Fenix.Platform
open Fenix.Platform.Sdl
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

type App<'model, 'msg> =
    { Title: string
      Size: Size
      Program: Program<'model, 'msg, Element>
      Theme: 'model -> Theme
      MapInput: InputEvent -> 'msg option
      Scenes: Scene<'model, 'msg> list
      Scene3D: SceneHost<'model> option }

type internal SnapshotOptions =
    { Directory: string
      Scale: float32
      Filter: string option
      Check: bool
      Tolerance: int }

module App =
    let create title (program: Program<'model, 'msg, Element>) : App<'model, 'msg> =
        { Title = title
          Size = ({ Width = 960f; Height = 640f }: Size)
          Program = program
          Theme = fun _ -> Themes.dark
          MapInput = fun _ -> None
          Scenes = []
          Scene3D = None }

    let withSize width height (app: App<'model, 'msg>) =
        { app with
            Size = ({ Width = width; Height = height }: Size) }

    let withTheme theme (app: App<'model, 'msg>) = { app with Theme = theme }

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
            let model = sceneModel app scene
            let size = scene.Size |> Option.defaultValue app.Size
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

        use presenter =
            new WebGpuSdlPresenter(window, app.Scene3D |> Option.map (fun scene -> scene.Create))

        let initialTheme = app.Program.Init() |> fst |> app.Theme

        let program =
            match app.Scene3D with
            | None -> app.Program
            | Some scene ->
                { app.Program with
                    View =
                        fun model dispatch ->
                            scene.Sync model
                            app.Program.View model dispatch }

        // Unattended capture for visual checks of animated windows, where a snapshot of
        // the UI alone is not enough: FENIX_CAPTURE_AT=seconds FENIX_CAPTURE_PATH=file.
        use captureTimer =
            match
                Double.TryParse(
                    Environment.GetEnvironmentVariable "FENIX_CAPTURE_AT",
                    Globalization.NumberStyles.Float,
                    Globalization.CultureInfo.InvariantCulture
                ),
                Environment.GetEnvironmentVariable "FENIX_CAPTURE_PATH"
            with
            | (true, seconds), path when seconds >= 0.0 && not (String.IsNullOrWhiteSpace path) ->
                new Threading.Timer(
                    (fun _ ->
                        presenter.RequestCapture path
                        eprintfn "Capture: %s" path),
                    null,
                    TimeSpan.FromSeconds seconds,
                    Threading.Timeout.InfiniteTimeSpan
                )
                :> IDisposable
            | _ ->
                { new IDisposable with
                    member _.Dispose() = () }

        let mapInput event =
            match event with
            | Key key when key.Key = F12 && not key.IsRepeat ->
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
            | _ -> app.MapInput event

        Render.runWithTheme window presenter initialTheme.Background app.Theme mapInput program.View program
        0

    /// Runs the application. Recognized arguments:
    ///   --fenix-snapshots DIR [--fenix-scale N] [--fenix-scene TEXT] [--fenix-check] [--fenix-tolerance N]
    ///   --fenix-scenes            list scene names
    ///   --fenix-inspect OUT ...   semantic inspection (see Fenix.Elmish.Inspection)
    /// Environment: FENIX_LOG=level[:Area,...], FENIX_PROFILE=trace.json,
    /// FENIX_QUIT_AFTER=seconds, FENIX_CAPTURE_DIR=dir (F12 captures the window),
    /// FENIX_CAPTURE_AT=seconds with FENIX_CAPTURE_PATH=file (one unattended capture).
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
