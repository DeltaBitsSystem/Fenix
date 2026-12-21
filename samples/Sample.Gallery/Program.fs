/// A living catalog of Fenix controls. Every scene doubles as documentation
/// and as a visual regression test:
///   dotnet run --project samples/Sample.Gallery -- --fenix-snapshots out
///   dotnet run --project samples/Sample.Gallery -- --fenix-snapshots out --fenix-check
module Sample.Gallery.Program

open Fenix.Core
open Fenix.Elmish
open Fenix.Dsl
open Fenix.Dsl.Leaves
open Fenix.Dsl.Props
open Fenix.Controls
open Fenix.Desktop

type Model =
    { Dark: bool
      Notifications: bool
      AutoRecord: bool
      Level: float32 }

type Msg =
    | SetDark of bool
    | SetNotifications of bool
    | SetAutoRecord of bool
    | Tick

let init () =
    { Dark = true
      Notifications = true
      AutoRecord = false
      Level = 0.62f },
    Cmd.none

let update msg model =
    match msg with
    | SetDark value -> { model with Dark = value }, Cmd.none
    | SetNotifications value -> { model with Notifications = value }, Cmd.none
    | SetAutoRecord value -> { model with AutoRecord = value }, Cmd.none
    | Tick ->
        let next = model.Level + 0.07f

        { model with
            Level = (if next > 1f then 0.05f else next) },
        Cmd.none

let card (title: string) (children: Element list) =
    vstack
        [ gap 14f
          padding 20f
          widthFill
          themed (fun t ->
              [ background { Color = t.Surface }
                border { Width = 1f; Color = t.Border.Default }
                cornerRadius 12f ]) ]
        (text title [ typography _.Heading ] :: children)

let iconGrid =
    hstack
        [ gap 18f; wrap Wrap.Wrap; widthFill ]
        [ for glyph in Icons.all ->
              vstack
                  [ gap 6f; align Align.Center; width 72f ]
                  [ Icon.view glyph [ width 24f; height 24f ]
                    text glyph.IconName [ typography _.Caption; textColor _.Muted ] ] ]

let view model dispatch =
    vstack
        [ gap 16f
          padding 24f
          widthFill
          heightFill
          themed (fun t -> [ background { Color = t.Background } ]) ]
        [ hstack
              [ gap 12f; align Align.Center ]
              [ Icon.view Icons.activity [ width 28f; height 28f; textColor _.Primary ]
                text "Fenix Gallery" [ typography _.Title ]
                text "controls, icons and text styles" [ textColor _.Muted ] ]
          card "Icons" [ iconGrid ]
          card
              "Buttons"
              [ hstack
                    [ gap 12f; align Align.Center ]
                    [ Button.create ButtonVariant.Secondary (Some Icons.play) "Start" []
                      Button.create
                          ButtonVariant.Secondary
                          (Some Icons.record)
                          "Record"
                          [ themed (fun t -> [ background { Color = t.Danger }; foreground Color.White ]) ]
                      Button.create ButtonVariant.Ghost (Some Icons.copy) "Copy" []
                      Button.create ButtonVariant.Ghost (Some Icons.refresh) "" []
                      Button.create ButtonVariant.Secondary None "Text only" [] ] ]
          hstack
              [ gap 16f; widthFill ]
              [ card
                    "Toggles"
                    [ Toggle.create model.Dark "Dark theme" [] (SetDark >> dispatch)
                      Toggle.create model.Notifications "Notifications" [] (SetNotifications >> dispatch)
                      Toggle.create model.AutoRecord "Auto record" [] (SetAutoRecord >> dispatch) ]
                card
                    "Level meter"
                    [ LevelMeter.create model.Level [ widthFill ]
                      LevelMeter.createWith
                          { LevelMeterStyle.Default with
                              Segments = 40
                              SegmentGap = 2f }
                          (model.Level * 0.6f)
                          (Some model.Level)
                          [ widthFill; height 8f ]
                      text (sprintf "%.0f%%" (model.Level * 100f)) [ mono; textColor _.Secondary ] ]
                card
                    "Text"
                    [ text "Display" [ typography _.Display ]
                      text "Body bold" [ bold ]
                      text "Italic muted" [ italic; textColor _.Muted ]
                      text "let mono = true" [ mono ] ] ] ]

[<EntryPoint>]
let main _ =
    Program.mkProgram init update view
    |> Program.withSubscription (fun _ -> Sub.every "level" (System.TimeSpan.FromMilliseconds 120.0) (fun () -> Tick))
    |> App.create "Fenix Gallery"
    |> App.withSize 1100f 760f
    |> App.withTheme (fun model -> if model.Dark then Themes.dark else Themes.light)
    |> App.withScenes
        [ Scene.ofModel "gallery-dark" (fst (init ()))
          Scene.ofModel "gallery-light" { fst (init ()) with Dark = false } ]
    |> App.run
