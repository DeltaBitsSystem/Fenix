namespace FootballManager

open System
open System.IO
open FootballEngine.Core.Match
open FootballEngine.Data
open FootballEngine.Domain
open FootballEngine.Generation.WorldGen
open FootballEngine.Settings
open FootballEngine.World
open FootballEngine.World.WorldRunner

module Career =

    let private diagnosticsText (error: ModError) =
        error.Diagnostics
        |> List.map (fun diagnostic -> diagnostic.Code + ": " + diagnostic.Message)
        |> String.concat " | "

    let private builtinsDir () =
        Path.Combine(AppContext.BaseDirectory, "Data", "Builtins")

    let private modsDir () =
        Path.Combine(AppContext.BaseDirectory, "Mods")

    let loadResolved () : Result<ResolvedDataSet, string> =
        ModPackageFile.loadInstalledPackages (builtinsDir ()) (modsDir ()) [] []
        |> Result.mapError diagnosticsText

    let newCareer () : Result<GameState * WorldClock, string> =
        match loadResolved () with
        | Error message -> Error message
        | Ok resolved ->
            match generateNewGame resolved 0x53484F5453UL (DateTime(2026, 7, 1)) "ARG" "Pablo Maidana" [] with
            | Ok gameState ->
                let withInbox =
                    gameState
                    |> GameState.addInboxMessage (
                        Inbox.create
                            gameState.CurrentDate
                            "Directiva"
                            "Expectativas de la temporada"
                            "La comisión espera una campaña competitiva. Los resultados mandan, pero queremos un equipo con identidad."
                            InboxMessageCategory.BoardUpdate
                            false
                    )
                    |> GameState.addInboxMessage (
                        Inbox.create
                            gameState.CurrentDate
                            "Jefe de scouting"
                            "Objetivo: lateral izquierdo"
                            "Marcamos un lateral izquierdo con proyección. Cuando abras el mercado, hay margen para negociar."
                            InboxMessageCategory.Transfer
                            true
                    )

                Ok(withInbox, WorldClockOps.init ())
            | Error error -> Error(diagnosticsText error)

    let balance () =
        WeightMergeSettings.mergeWithOverridesSave (Some SaveSettings.defaults)

    let advanceOneDay (clock: WorldClock) (gs: GameState) : Result<GameState * WorldClock, string> =
        try
            let result = advanceDaysWithSave (Some SaveSettings.defaults) 1 clock gs
            Ok(result.GameState, result.WorldClock)
        with error ->
            Error error.Message

    let advanceUntilMatchday (clock: WorldClock) (gs: GameState) : Result<GameState * WorldClock, string> =
        let rec loop remaining clock gs =
            match GameState.getUserNextFixture gs with
            | Some(_, fixture) when fixture.ScheduledDate.Date = gs.CurrentDate.Date -> Ok(gs, clock)
            | Some _ when remaining > 0 ->
                match advanceOneDay clock gs with
                | Ok next -> loop (remaining - 1) (snd next) (fst next)
                | Error message -> Error message
            | Some _ -> Error "No se encontró la fecha del próximo partido."
            | None -> Error "No hay partidos pendientes."

        loop 60 clock gs

    let playToday (clock: WorldClock) (gs: GameState) : Result<GameState * WorldClock * MatchJobResult, string> =
        match GameState.getUserNextFixture gs with
        | None -> Error "No hay partido hoy."
        | Some(matchId, _) ->
            match prepareUserMatchJobWithBalance (balance ()) clock gs matchId with
            | Error message -> Error message
            | Ok job ->
                match Simulator.runMatch Scheduler.systems job.Input.Context job.Input.Seed Simulator.RunMode.Fast with
                | Error error -> Error(sprintf "%A" error)
                | Ok outcome ->
                    let result = matchJobResult job [] outcome

                    match commitUserMatchJobWithBalance (balance ()) clock gs result with
                    | Error message -> Error message
                    | Ok committed -> Ok(committed.DayResult.GameState, committed.DayResult.WorldClock, result)
