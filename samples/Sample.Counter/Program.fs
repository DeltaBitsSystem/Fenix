module Sample.Counter.Program

open Fenix.Core
open Fenix.Platform
open Fenix.Elmish
open Fenix.Dsl
open Fenix.Dsl.Leaves
open Fenix.Dsl.Props
open Fenix.Desktop

type Model = { Theme: Theme; Count: int }

type Msg =
    | Increment
    | Decrement
    | ToggleTheme

let darkTheme = Themes.dark
let lightTheme = Themes.light

let init () =
    { Theme = darkTheme; Count = 0 }, Cmd.none

let update msg model =
    match msg with
    | Increment -> { model with Count = model.Count + 1 }, Cmd.none
    | Decrement -> { model with Count = model.Count - 1 }, Cmd.none
    | ToggleTheme ->
        let theme = if model.Theme = darkTheme then lightTheme else darkTheme
        { model with Theme = theme }, Cmd.none

let view (model: Model) (dispatch: Msg -> unit) : Element =
    vstack
        [ gap 16f
          padding 24f
          widthFill
          heightFill
          justify Justify.Center
          align Align.Center
          background { Color = model.Theme.Background } ]
        [ text
              "Fenix Counter"
              [ textStyle (
                    toTextStyle
                        { model.Theme.Text.Primary with
                            Size = 22f
                            Bold = true }
                ) ]
          text
              (sprintf "Count: %d" model.Count)
              [ textStyle (
                    toTextStyle
                        { model.Theme.Text.Primary with
                            Size = 32f
                            Bold = true }
                ) ]
          hstack
              [ gap 10f; align Align.Center ]
              [ button "-1" [ key "counter.dec"; onClick (fun () -> dispatch Decrement) ]
                button "+1" [ key "counter.inc"; onClick (fun () -> dispatch Increment) ]
                button "Theme" [ key "counter.theme"; onClick (fun () -> dispatch ToggleTheme) ] ] ]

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
