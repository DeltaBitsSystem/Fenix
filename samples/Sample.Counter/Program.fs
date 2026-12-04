module Sample.Counter.Program

open System.IO
open Fenix.Core
open Fenix.Render
open Fenix.Platform
open Fenix.Elmish
open Fenix.Dsl
open Fenix.Dsl.Leaves
open Fenix.Dsl.Props
open Fenix.Designer
open Fenix.Desktop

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

let scenes =
    [ Scene.afterMessages "initial" []
      Scene.afterMessages "counted" [ Increment; Increment; Increment ]
      Scene.afterMessages "light" [ Increment; ToggleTheme ] ]

[<EntryPoint>]
let main _ =
    Program.mkProgram init update view
    |> App.create "Fenix Counter"
    |> App.withSize 420f 400f
    |> App.withTheme (fun model -> model.Theme)
    |> App.withInput mapInputToMsg
    |> App.withScenes scenes
    |> App.run
