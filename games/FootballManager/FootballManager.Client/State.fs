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

type Model =
    { Game: GameState option
      Clock: WorldClock
      Route: Route
      Busy: bool
      Error: string option
      Notice: string option
      SelectedMessage: MessageId option }

type Msg =
    | Navigate of Route
    | AdvanceDay
    | DayAdvanced of Result<GameState * WorldClock, string>
    | PlayMatch
    | MatchPlayed of Result<GameState * WorldClock * FootballEngine.Core.Match.MatchJobResult, string>
    | OpenMessage of MessageId
    | DismissNotice
    | DismissError

module State =

    let init () : Model * Cmd<Msg> =
        match Career.newCareer () with
        | Ok(game, clock) ->
            { Game = Some game
              Clock = clock
              Route = Route.Today
              Busy = false
              Error = None
              Notice = None
              SelectedMessage = None },
            Cmd.none
        | Error message ->
            { Game = None
              Clock = WorldClockOps.init ()
              Route = Route.Today
              Busy = false
              Error = Some message
              Notice = None
              SelectedMessage = None },
            Cmd.none

    let update (msg: Msg) (model: Model) : Model * Cmd<Msg> =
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
            match model.Game with
            | Some game when not model.Busy ->
                { model with Busy = true },
                Cmd.perform (async { return Career.playToday model.Clock game }) MatchPlayed (fun error ->
                    MatchPlayed(Error error.Message))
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
