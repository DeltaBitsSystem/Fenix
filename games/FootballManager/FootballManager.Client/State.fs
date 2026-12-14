namespace FootballManager

open Fenix.Elmish
open FootballEngine.Domain
open FootballEngine.World
open FootballEngine.World.WorldRunner

[<RequireQualifiedAccess>]
type Route =
    | Today
    | Inbox
    | News
    | Squad
    | Tactics
    | Training
    | Calendar
    | LastMatch
    | Transfers
    | Scouting
    | Finances
    | Board
    | Settings
    | Match

[<RequireQualifiedAccess>]
module Route =
    let title route =
        match route with
        | Route.Today -> "Hoy"
        | Route.Inbox -> "Bandeja"
        | Route.News -> "Noticias"
        | Route.Squad -> "Plantilla"
        | Route.Tactics -> "Táctica"
        | Route.Training -> "Entrenamiento"
        | Route.Calendar -> "Calendario"
        | Route.LastMatch -> "Último partido"
        | Route.Transfers -> "Transferencias"
        | Route.Scouting -> "Scouting"
        | Route.Finances -> "Finanzas"
        | Route.Board -> "Directiva"
        | Route.Settings -> "Ajustes"
        | Route.Match -> "Partido"

type Model =
    { Game: GameState option
      Clock: WorldClock
      Route: Route
      Busy: bool
      Error: string option
      Notice: string option
      SelectedMessage: MessageId option
      Match: LiveView option }

type Msg =
    | Navigate of Route
    | AdvanceDay
    | DayAdvanced of Result<GameState * WorldClock, string>
    | PlayMatch
    | MatchPlayed of Result<GameState * WorldClock * FootballEngine.Core.Match.MatchJobResult, string>
    | MatchPublished of FootballEngine.AppTypes.MatchRuntimeId
    | ToggleMatchPause
    | SelectCamera of FootballEngine.Client.Match3D.ViewerCamera
    | ToggleReadPlay
    | ConfirmMatch
    | OpenMessage of MessageId
    | DismissNotice
    | DismissError

module State =

    /// `playMatch` opens the career on its first matchday with the match already running: the entry point for visual
    /// checks of the 3D viewer.
    let initWith (playMatch: bool) () : Model * Cmd<Msg> =
        match
            Career.newCareer ()
            |> Result.bind (fun (game, clock) ->
                if playMatch then
                    Career.advanceUntilMatchday clock game
                else
                    Ok(game, clock))
        with
        | Ok(game, clock) ->
            { Game = Some game
              Clock = clock
              Route = Route.Today
              Busy = false
              Error = None
              Notice = None
              SelectedMessage = None
              Match = None },
            (if playMatch then Cmd.ofMsg PlayMatch else Cmd.none)
        | Error message ->
            { Game = None
              Clock = WorldClockOps.init ()
              Route = Route.Today
              Busy = false
              Error = Some message
              Notice = None
              SelectedMessage = None
              Match = None },
            Cmd.none

    let init () = initWith false ()

    let private withMatch (model: Model) (change: LiveView -> LiveView) =
        { model with
            Match = model.Match |> Option.map change }

    let rec update (msg: Msg) (model: Model) : Model * Cmd<Msg> =
        match msg with
        | Navigate route -> { model with Route = route }, Cmd.none
        | AdvanceDay ->
            match model.Game with
            | Some game when not model.Busy ->
                { model with Busy = true },
                Cmd.perform (async { return Career.advanceUntilMatchday model.Clock game }) DayAdvanced (fun error ->
                    DayAdvanced(Error error.Message))
            | _ -> model, Cmd.none
        | DayAdvanced(Ok(game, clock)) ->
            let dateText = game.CurrentDate.ToString("dd MMM yyyy", Formats.culture)

            { model with
                Game = Some game
                Clock = clock
                Busy = false
                Notice = Some $"Fecha: {dateText}" },
            Cmd.none
        | DayAdvanced(Error message) ->
            { model with
                Busy = false
                Error = Some message },
            Cmd.none
        | PlayMatch ->
            match model.Game, model.Game |> Option.bind GameState.getUserNextFixture with
            | Some game, Some(matchId, _) when not model.Busy && model.Match.IsNone ->
                let game, view = LiveMatchFlow.start game model.Clock matchId

                { model with
                    Game = Some game
                    Busy = true
                    Route = Route.Match
                    Match = Some view },
                Cmd.ofEffect (fun dispatch ->
                    FootballEngine.MatchRuntime.start view.RuntimeId (fun runtimeId ->
                        dispatch (MatchPublished runtimeId)))
            | _ -> model, Cmd.none
        | MatchPublished runtimeId ->
            match model.Match with
            | Some view when view.RuntimeId = runtimeId ->
                let view, more = LiveMatchFlow.drain view

                let model =
                    match view.Error with
                    | Some message ->
                        LiveMatchFlow.close view

                        { model with
                            Match = None
                            Busy = false
                            Route = Route.Today
                            Error = Some message }
                    | None -> { model with Match = Some view }

                model,
                (if more then
                     Cmd.ofMsg (MatchPublished runtimeId)
                 else
                     Cmd.none)
            | _ -> model, Cmd.none
        | ToggleMatchPause -> withMatch model LiveMatchFlow.togglePause, Cmd.none
        | SelectCamera camera -> withMatch model (fun view -> { view with Camera = camera }), Cmd.none
        | ToggleReadPlay ->
            withMatch model (fun view ->
                { view with
                    ReadPlay = not view.ReadPlay }),
            Cmd.none
        | ConfirmMatch ->
            match model.Game, model.Match with
            | Some game, Some({ Result = Some result } as view) ->
                LiveMatchFlow.close view

                let committed =
                    FootballEngine.World.WorldRunner.commitUserMatchJobWithBalance
                        (Career.balance ())
                        model.Clock
                        game
                        result
                    |> Result.map (fun committed ->
                        committed.DayResult.GameState, committed.DayResult.WorldClock, result)

                update
                    (MatchPlayed committed)
                    { model with
                        Match = None
                        Route = Route.Today }
            | _ -> model, Cmd.none
        | MatchPlayed(Ok(game, clock, _)) ->
            { model with
                Game = Some game
                Clock = clock
                Busy = false
                Notice = Some "Partido jugado. Mirá el resultado en Último partido." },
            Cmd.none
        | MatchPlayed(Error message) ->
            { model with
                Busy = false
                Error = Some message },
            Cmd.none
        | OpenMessage id ->
            let game =
                model.Game
                |> Option.map (fun game ->
                    { game with
                        Inbox = Inbox.markAsRead id game.Inbox })

            { model with
                Game = game
                Route = Route.Inbox
                SelectedMessage = Some id },
            Cmd.none
        | DismissNotice -> { model with Notice = None }, Cmd.none
        | DismissError -> { model with Error = None }, Cmd.none
