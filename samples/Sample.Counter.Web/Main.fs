module Sample.Counter.Web.Main

open Fenix.Controls
open Fenix.Core
open Fenix.Dsl
open Fenix.Dsl.Leaves
open Fenix.Dsl.Props
open Fenix.Elmish
open Fenix.Layout
open Fenix.Platform.Web

type Model =
    { Count: int
      Note: string
      IsDark: bool }

type Msg =
    | Add of int
    | Note of string
    | Dark of bool

let private update msg model =
    match msg with
    | Add by -> { model with Count = model.Count + by }, Cmd.none
    | Note text -> { model with Note = text }, Cmd.none
    | Dark on -> { model with IsDark = on }, Cmd.none

let private theme model =
    if model.IsDark then Themes.dark else Themes.light

let private view model dispatch =
    let theme = theme model

    vstack
        [ widthFill
          heightFill
          padding 24f
          gap 16f
          align Align.Start
          background { Color = theme.Background } ]
        [ text
              $"Count: {model.Count}"
              [ textStyle (
                    toTextStyle
                        { theme.Text.Primary with
                            Size = 28f
                            Bold = true }
                ) ]
          hstack
              [ gap 8f ]
              [ button "- 1" [ key "less"; onClick (fun () -> dispatch (Add -1)) ]
                button "+ 1" [ key "more"; onClick (fun () -> dispatch (Add 1)) ] ]
          TextInput.create model.Note "Write here" [ key "note"; width 260f ] (Note >> dispatch)
          text model.Note [ textStyle (toTextStyle theme.Text.Secondary) ]
          Checkbox.create model.IsDark "Dark" [ key "dark" ] (Dark >> dispatch) ]

let private run () =
    task {
        let! window = WebWindow.Create "Fenix Counter"

        Program.mkProgram (fun () -> { Count = 0; Note = ""; IsDark = false }, Cmd.none) update view
        |> Render.attachWithTheme window (new WebPresenter()) Themes.light.Background theme (fun _ -> None)
        |> ignore
    }

[<EntryPoint>]
let main _ =
    run () |> ignore
    0
