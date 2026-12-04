module Sample.Counter.Program

open System.IO
open Fenix.Core
open Fenix.Render
open Fenix.Render.WebGPU
open Fenix.Platform
open Fenix.Platform.Sdl
open Fenix.Presentation.WebGPU.Sdl
open Fenix.Layout
open Fenix.Elmish
open Fenix.Dsl
open Fenix.Dsl.Leaves
open Fenix.Dsl.Props
open Fenix.Designer

type Model =
    { Theme: Theme
      Count: int
      Design: DesignerNode option
      DesignError: string option }

type Msg =
    | Increment
    | Decrement
    | ToggleTheme

let darkTheme = Themes.dark
let lightTheme = Themes.light

let private designPath () =
    let source = Path.Combine(__SOURCE_DIRECTORY__, "MainForm.fenix.json")

    if File.Exists source then
        source
    else
        Path.Combine(System.AppContext.BaseDirectory, "MainForm.fenix.json")

let init () =
    let design = DesignerSerializer.load (designPath ())

    let design, designError =
        match design with
        | Ok root -> Some root, None
        | Error message -> None, Some message

    { Theme = darkTheme
      Count = 0
      Design = design
      DesignError = designError },
    Cmd.none

let update msg model =
    match msg with
    | Increment -> { model with Count = model.Count + 1 }, Cmd.none
    | Decrement -> { model with Count = model.Count - 1 }, Cmd.none
    | ToggleTheme ->
        let theme = if model.Theme = darkTheme then lightTheme else darkTheme

        { model with Theme = theme }, Cmd.none

let view (model: Model) (dispatch: Msg -> unit) : Element =
    match model.Design, model.DesignError with
    | Some design, _ ->
        DesignRuntime.render
            model.Theme
            design
            (Map.ofList [ "count", string model.Count ])
            (fun action ->
                match action with
                | "increment" -> dispatch Increment
                | "decrement" -> dispatch Decrement
                | "toggle-theme" -> dispatch ToggleTheme
                | _ -> ())
            Map.empty
    | None, message ->
        vstack
            [ gap 12f
              padding 24f
              widthFill
              heightFill
              justify Justify.Center
              align Align.Center
              background { Color = model.Theme.Background } ]
            [ text
                  "No se pudo cargar MainForm.fenix.json"
                  [ textStyle (
                        toTextStyle
                            { model.Theme.Text.Primary with
                                Size = 18f
                                Bold = true }
                    ) ]
              text
                  (message |> Option.defaultValue "Error desconocido")
                  [ textStyle (toTextStyle model.Theme.Text.Secondary); textWrap true ] ]

let mapInputToMsg (_evt: InputEvent) : Msg option = None

let private capture (path: string) =
    let model = init () |> fst
    let element = view model ignore |> Render.injectTheme model.Theme

    CanvasCapture.writePpm path 420 400 model.Theme.Background (fun canvas ->
        let measure text style = canvas.MeasureText(text, style)

        let layout =
            ToLayout.toLayoutNode measure element
            |> LayoutCompute.compute { Width = 420f; Height = 400f }

        Paint.paint measure canvas element layout)

let private run () =
    Logger.setSink (StdErrSink(LogLevel.Information, []) :> ILogSink)
    Logger.info LogArea.Platform (obj ()) "Counter sample starting"
    let program = Program.mkProgram init update view
    use application = new SdlApplicationHost()

    let host =
        (application :> IApplicationHost)
            .CreateWindow("Fenix Counter", { Width = 420f; Height = 400f })

    use presenter = new WebGpuSdlPresenter(host, None)
    Render.runWithTheme host presenter Themes.dark.Background (fun model -> model.Theme) mapInputToMsg view program
    0

[<EntryPoint>]
let main args =
    match args with
    | [| "--capture"; path |] ->
        capture path
        0
    | _ -> run ()
