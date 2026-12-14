namespace FootballManager.Views

open FootballManager
open Fenix.Core
open Fenix.Dsl
open Fenix.Dsl.Props
open FootballEngine.Client.Match3D
open FootballEngine.LiveMatch
open FootballManager.Views.Components

/// The match page draws no background: the stadium scene behind the window shows through, and the in-scene HUD
/// carries the scoreboard. The page adds only the manager's controls, on a panel the pitch can still be seen around.
module MatchView =
    let private cameraName camera =
        match camera with
        | Broadcast -> "TV"
        | Tactical -> "TÁCTICA"
        | BehindGoal -> "ARCO"
        | Touchline -> "LÍNEA"
        | CloseUp -> "CERCA"

    let private statusText (view: LiveView) =
        match view.Result, view.Live |> Option.map _.Status with
        | Some result, _ -> $"Final · {result.HomeScore} - {result.AwayScore}"
        | None, None
        | None, Some Connecting
        | None, Some Preparing -> "Preparando el partido..."
        | None, Some(Live _) -> "En vivo"
        | None, Some Cruising -> "Avanzando..."
        | None, Some Seeking -> "Buscando..."
        | None, Some Paused -> "Pausa"
        | None, Some(KeyMomentStop _) -> "Momento clave"
        | None, Some(AwaitingDecision _) -> "Esperando decisión"
        | None, Some HalfTime -> "Entretiempo"
        | None, Some Finished -> "Final"
        | None, Some(Failed message) -> message

    let private cameraButton (view: LiveView) camera (dispatch: Msg -> unit) =
        let props =
            [ height 32f
              paddingHorizontal 10f
              onClick (fun () -> dispatch (SelectCamera camera)) ]

        if view.Camera = camera then
            primaryButton (cameraName camera) props
        else
            secondaryButton (cameraName camera) props

    let view (view: LiveView) (dispatch: Msg -> unit) : Element =
        let action =
            match view.Result with
            | Some _ -> primaryButton "CONFIRMAR RESULTADO" [ onClick (fun () -> dispatch ConfirmMatch) ]
            | None ->
                secondaryButton
                    (if LiveMatchFlow.isStopped view then "SEGUIR" else "PAUSA")
                    [ onClick (fun () -> dispatch ToggleMatchPause); enabled view.Live.IsSome ]

        // Top right: the in-scene HUD owns the top left (scoreboard) and the bottom centre (minimap).
        vstack
            [ widthFill; heightFill; align Align.End; padding 18f ]
            [ hstack
                  [ gap 8f
                    padding 12f
                    align Align.Center
                    cornerRadius 10f
                    border (stroke Palette.border)
                    background (fill (Palette.bgMain.WithOpacity 0.82f)) ]
                  [ body 13f Palette.textMain (statusText view) [ width 150f; textMaxLines 1 ]
                    for camera in ViewerCamera.all do
                        cameraButton view camera dispatch
                    (if view.ReadPlay then primaryButton else secondaryButton)
                        "LECTURA"
                        [ height 32f
                          paddingHorizontal 10f
                          onClick (fun () -> dispatch ToggleReadPlay) ]
                    action ] ]
