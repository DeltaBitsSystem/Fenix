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
    let theme = model.Theme

    vstack
        [ widthFill
          heightFill
          gap 18f
          padding 28f
          justify Justify.Center
          align Align.Center
          background { Color = theme.Background } ]
        [ text
              "Fenix Counter"
              [ textStyle (
                    toTextStyle
                        { theme.Text.Primary with
                            Size = 30f
                            Bold = true }
                ) ]
          text "Toolkit UI nativo en F# + WebGPU" [ textStyle (toTextStyle { theme.Text.Muted with Size = 13f }) ]
          vstack
              [ width 220f
                height 150f
                justify Justify.Center
                align Align.Center
                background { Color = theme.SurfaceRaised }
                cornerRadius 16f
                border
                    { Width = 1f
                      Color = theme.Border.Default }
                shadow
                    { OffsetX = 0f
                      OffsetY = 8f
                      Blur = 18f
                      Spread = 0f
                      Color = Color.rgba 0uy 0uy 0uy 90uy } ]
              [ text
                    (string model.Count)
                    [ textStyle (
                          toTextStyle
                              { theme.Text.Primary with
                                  Size = 64f
                                  Bold = true }
                      ) ] ]
          hstack
              [ gap 12f; justify Justify.Center; align Align.Center ]
              [ button
                    "-"
                    [ key "counter.dec"
                      width 72f
                      height 48f
                      background { Color = theme.Danger }
                      cornerRadius 10f
                      textStyle (
                          toTextStyle
                              { theme.Text.Primary with
                                  Size = 22f
                                  Bold = true
                                  Color = Color.White }
                      )
                      onClick (fun () -> dispatch Decrement) ]
                button
                    "+"
                    [ key "counter.inc"
                      width 72f
                      height 48f
                      background { Color = theme.Accent.Primary }
                      cornerRadius 10f
                      textStyle (
                          toTextStyle
                              { theme.Text.Primary with
                                  Size = 22f
                                  Bold = true
                                  Color = Color.White }
                      )
                      onClick (fun () -> dispatch Increment) ] ]
          button
              "Cambiar tema"
              [ key "counter.theme"
                width 160f
                height 38f
                background { Color = theme.Surface }
                border
                    { Width = 1f
                      Color = theme.Border.Default }
                cornerRadius 8f
                textStyle (toTextStyle { theme.Text.Secondary with Size = 13f })
                onClick (fun () -> dispatch ToggleTheme) ] ]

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
