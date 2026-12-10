namespace Sample.Counter.Android

open System
open Android.App
open Android.Content.PM
open Android.Views
open Fenix.Core
open Fenix.Layout
open Fenix.Controls
open Fenix.Dsl
open Fenix.Dsl.Leaves
open Fenix.Dsl.Props
open Fenix.Elmish
open Fenix.Platform
open Fenix.Platform.Android
open Fenix.Presentation.WebGPU.Android

module App =
    type Model =
        { Theme: Theme
          Count: int
          Note: string
          SelectedItem: int option }

    type Msg =
        | Increment
        | Decrement
        | ToggleTheme
        | SetNote of string
        | SelectItem of int

    let init () =
        { Theme = Themes.dark
          Count = 0
          Note = ""
          SelectedItem = None },
        Cmd.none

    let update msg model =
        match msg with
        | Increment -> { model with Count = model.Count + 1 }, Cmd.none
        | Decrement -> { model with Count = model.Count - 1 }, Cmd.none
        | ToggleTheme ->
            let nextTheme =
                if model.Theme = Themes.dark then
                    Themes.light
                else
                    Themes.dark

            { model with Theme = nextTheme }, Cmd.none
        | SetNote text -> { model with Note = text }, Cmd.none
        | SelectItem index -> { model with SelectedItem = Some index }, Cmd.none

    let view (model: Model) (dispatch: Msg -> unit) : Element =
        let theme = model.Theme

        let items =
            [ for i in 1..40 ->
                  let active = model.SelectedItem = Some i

                  hstack
                      [ key (sprintf "item-%d" i)
                        widthFill
                        height 56f
                        shrink 0f
                        padding 14f
                        align Align.Center
                        justify Justify.SpaceBetween
                        cornerRadius 10f
                        background { Color = if active then theme.Accent.Subtle else theme.Surface }
                        onClick (fun () -> dispatch (SelectItem i)) ]
                      [ text (sprintf "Item #%d" i) [ textStyle (toTextStyle theme.Text.Primary) ]
                        text
                            (if active then "Selected" else "Tap to select")
                            [ textStyle (toTextStyle theme.Text.Secondary) ] ] ]

        vstack
            [ widthFill
              heightFill
              padding 16f
              gap 12f
              background { Color = theme.Background } ]
            [ hstack
                  [ widthFill; shrink 0f; justify Justify.SpaceBetween; align Align.Center ]
                  [ text
                        (sprintf "Counter: %d" model.Count)
                        [ textStyle (
                              toTextStyle
                                  { theme.Text.Primary with
                                      Size = 24f
                                      Bold = true }
                          ) ]
                    button
                        "Theme"
                        [ key "theme-btn"
                          width 88f
                          height 40f
                          shrink 0f
                          onClick (fun () -> dispatch ToggleTheme) ] ]
              hstack
                  [ widthFill; shrink 0f; gap 10f ]
                  [ button "- 1" [ key "dec-btn"; grow 1f; height 48f; onClick (fun () -> dispatch Decrement) ]
                    button "+ 1" [ key "inc-btn"; grow 1f; height 48f; onClick (fun () -> dispatch Increment) ] ]
              TextInput.create
                  theme
                  model.Note
                  "Tap to type with Android IME..."
                  [ key "note-input"; widthFill; height 48f; shrink 0f ]
                  (fun text -> dispatch (SetNote text))
              ScrollContainer.create
                  theme
                  [ key "feed-scroll"
                    direction Direction.Column
                    widthFill
                    grow 1f
                    gap 8f
                    paddingRight 10f ]
                  items ]

[<Activity(Label = "Fenix Counter",
           Theme = "@android:style/Theme.Material.NoActionBar",
           MainLauncher = true,
           ConfigurationChanges =
               (ConfigChanges.Orientation
                ||| ConfigChanges.ScreenSize
                ||| ConfigChanges.ScreenLayout
                ||| ConfigChanges.KeyboardHidden),
           WindowSoftInputMode = SoftInput.AdjustNothing)>]
type MainActivity() =
    inherit FenixActivity()

    override _.StartApp(window: AndroidWindow) =
        let presenter = new WebGpuAndroidPresenter(window)
        let program = Program.mkProgram App.init App.update App.view

        let session =
            Render.attachWithTheme
                window
                presenter
                Themes.dark.Background
                (fun (model: App.Model) -> model.Theme)
                (fun _ -> None)
                App.view
                program

        { new IDisposable with
            member _.Dispose() =
                session.Dispose()
                (presenter :> IDisposable).Dispose() }
