module Sample.Counter.Program

open Fenix.Core
open Fenix.Render
open Fenix.Platform
open Fenix.Platform.Sdl
open Fenix.Presentation.WebGPU.Sdl
open Fenix.Layout
open Fenix.Elmish
open Fenix.Dsl
open Fenix.Dsl.Leaves
open Fenix.Dsl.Props



type Model = { Theme: ExtendedTheme; Count: int }

type Msg =
    | Increment
    | Decrement
    | ToggleTheme

let darkTheme = ExtendedTheme.Default

let lightTheme =
    { darkTheme with
        Background = Color.rgb 241uy 245uy 249uy
        Surface = Color.rgb 255uy 255uy 255uy
        SurfaceRaised = Color.rgb 248uy 250uy 252uy
        Text =
            { Primary =
                { FontFamily = "Arial"
                  Size = 16f
                  Color = Color.rgb 15uy 23uy 42uy
                  Bold = false
                  Italic = false }
              Secondary =
                { FontFamily = "Arial"
                  Size = 14f
                  Color = Color.rgb 71uy 85uy 105uy
                  Bold = false
                  Italic = false }
              OnAccent =
                { FontFamily = "Arial"
                  Size = 14f
                  Color = Color.White
                  Bold = false
                  Italic = false } }
        Border =
            { Default = Color.rgb 203uy 213uy 225uy
              Width = 1f } }

let init () =
    { Theme = darkTheme; Count = 0 }, Cmd.none

let update msg model =
    match msg with
    | Increment -> { model with Count = model.Count + 1 }, Cmd.none
    | Decrement -> { model with Count = model.Count - 1 }, Cmd.none
    | ToggleTheme ->
        let t = if model.Theme = darkTheme then lightTheme else darkTheme
        { model with Theme = t }, Cmd.none

let view (model: Model) (dispatch: Msg -> unit) : Element =
    let t = model.Theme

    vstack
        [ gap t.Gap; padding 32f; background { Color = t.Background } ]
        [ text
              "Fenix Counter"
              [ textStyle (
                    toTextStyle
                        { t.Text.Primary with
                            Size = 32f
                            Bold = true }
                ) ]

          hstack
              [ background { Color = t.SurfaceRaised }
                shadow (Shadow.Drop(0f, 16f, 0f, Color.rgba 0uy 0uy 0uy 60uy))
                cornerRadius 16f
                paddingVertical 32f
                paddingHorizontal 48f
                justify Justify.Center
                align Align.Center ]
              [ text
                    (string model.Count)
                    [ textStyle (
                          toTextStyle
                              { t.Text.Primary with
                                  Size = 64f
                                  Bold = true }
                      ) ] ]

          hstack
              [ gap t.Gap; justify Justify.Center ]
              [ button
                    "-"
                    [ gradient (LinearGradient.Vertical(t.Danger, Color.rgb 180uy 30uy 30uy))
                      shadow (Shadow.Drop(0f, 3f, 8f, Color.rgba 180uy 30uy 30uy 80uy))
                      cornerRadius t.CornerRadius
                      textStyle (toTextStyle t.Text.OnAccent)
                      paddingVertical 16f
                      paddingHorizontal 32f
                      width 80f
                      height 48f
                      onClick (fun () -> dispatch Decrement) ]

                button
                    "+"
                    [ gradient (LinearGradient.Vertical(t.Accent.Primary, t.Accent.Hover))
                      shadow (Shadow.Drop(0f, 3f, 8f, Color.rgba 59uy 130uy 246uy 80uy))
                      cornerRadius t.CornerRadius
                      textStyle (toTextStyle t.Text.OnAccent)
                      paddingVertical 16f
                      paddingHorizontal 32f
                      width 80f
                      height 48f
                      onClick (fun () -> dispatch Increment) ] ]

          button
              "Toggle Theme"
              [ gradient (LinearGradient.Vertical(t.Surface, t.SurfaceRaised))
                shadow (Shadow.Drop(0f, 2f, 6f, Color.rgba 0uy 0uy 0uy 30uy))
                border
                    { Width = t.BorderWidth
                      Color = t.Border.Default }
                cornerRadius t.CornerRadius
                textStyle (toTextStyle t.Text.Secondary)
                paddingVertical 10f
                paddingHorizontal 20f
                onClick (fun () -> dispatch ToggleTheme) ] ]

let mapInputToMsg (_evt: InputEvent) : Msg option = None

[<EntryPoint>]
let main _ =
    Logger.setSink (StdErrSink(LogLevel.Debug, []) :> ILogSink)
    Logger.info LogArea.Platform (obj ()) "Counter sample starting"
    let program = Program.mkProgram init update view
    use application = new SdlApplicationHost()

    let host =
        (application :> IApplicationHost)
            .CreateWindow("Fenix Counter", { Width = 420f; Height = 380f })

    use presenter = new WebGpuSdlPresenter(host, None)
    Render.run host presenter (Color.rgb 15uy 23uy 42uy) darkTheme mapInputToMsg view program
    0
