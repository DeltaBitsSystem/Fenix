module Sample.HelloWorld.Program

open Fenix.Core
open Fenix.Dsl
open Fenix.Dsl.Leaves
open Fenix.Dsl.Props
open Fenix.Elmish
open Fenix.Platform
open Fenix.Platform.Sdl
open Fenix.Presentation.WebGPU.Sdl

type Model = unit
type Msg = NoOp

let init () = (), Cmd.none
let update (_msg: Msg) () = (), Cmd.none

let titleStyle: TextStyle =
    { FontFamily = "Arial"
      Size = 20f
      Color = Color.rgb 17uy 24uy 39uy
      Bold = true
      Italic = false }

let subtitleStyle: TextStyle =
    { FontFamily = "Arial"
      Size = 14f
      Color = Color.rgb 75uy 85uy 99uy
      Bold = false
      Italic = false }

let buttonStyle: TextStyle =
    { FontFamily = "Arial"
      Size = 14f
      Color = Color.rgb 17uy 24uy 39uy
      Bold = true
      Italic = false }

let primaryButtonStyle: TextStyle = { buttonStyle with Color = Color.White }

let view (_model: Model) (_dispatch: Msg -> unit) : Element =
    vstack
        [ padding 24f; background { Color = Color.rgb 30uy 41uy 59uy } ]
        [ vstack
              [ width 400f
                padding 24f
                gap 8f
                background { Color = Color.White }
                cornerRadius 8f ]
              [ text "Settings" [ textStyle titleStyle ]
                text "Configure your application preferences" [ textStyle subtitleStyle ]
                hstack [ width 352f; height 1f; background { Color = Color.rgb 209uy 213uy 219uy } ] []
                hstack
                    [ gap 12f ]
                    [ button
                          "Cancel"
                          [ background { Color = Color.White }
                            border
                                { Width = 1f
                                  Color = Color.rgb 209uy 213uy 219uy }
                            cornerRadius 6f
                            textStyle buttonStyle
                            width 100f
                            height 40f ]
                      button
                          "Save"
                          [ background { Color = Color.rgb 59uy 130uy 246uy }
                            cornerRadius 6f
                            textStyle primaryButtonStyle
                            width 100f
                            height 40f ] ] ] ]

let mapInputToMsg (_evt: InputEvent) : Msg option = None

[<EntryPoint>]
let main _ =
    Logger.setSink (StdErrSink(LogLevel.Debug, []) :> ILogSink)
    Logger.info LogArea.Platform (obj ()) "HelloWorld sample starting"
    let program = Program.mkProgram init update view
    use application = new SdlApplicationHost()

    let host =
        (application :> IApplicationHost)
            .CreateWindow("Fenix HelloWorld", { Width = 800f; Height = 600f })

    use presenter = new WebGpuSdlPresenter(host, None)
    Render.run host presenter (Color.rgb 30uy 41uy 59uy) ExtendedTheme.Default mapInputToMsg view program
    0
