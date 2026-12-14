module FootballManager.Program

open Fenix.Elmish
open Fenix.Desktop
open FootballEngine.Domain
open FootballEngine.Client.Match3D
open FootballManager
open FootballManager.Views

let private smoke () =
    match Career.newCareer () with
    | Error message ->
        eprintfn "No se pudo crear la carrera: %s" message
        1
    | Ok(game, clock) ->
        printfn
            "Carrera creada: %s · %s"
            (Formats.clubName game game.UserClubId)
            (game.CurrentDate.ToString "yyyy-MM-dd")

        match Career.advanceUntilMatchday clock game with
        | Error message ->
            eprintfn "No se pudo llegar a la fecha del partido: %s" message
            1
        | Ok(game, clock) ->
            match GameState.getUserNextFixture game with
            | None ->
                eprintfn "No hay próximo partido."
                1
            | Some(_, fixture) ->
                let home = Formats.clubName game fixture.HomeClubId
                let away = Formats.clubName game fixture.AwayClubId
                printfn "Partido: %s vs %s · %s" home away (game.CurrentDate.ToString "yyyy-MM-dd")
                let started = System.Diagnostics.Stopwatch.StartNew()

                match Career.playToday clock game with
                | Error message ->
                    eprintfn "La simulación falló: %s" message
                    1
                | Ok(next, _, result) ->
                    printfn
                        "Resultado: %s %d - %d %s (%ims)"
                        home
                        result.HomeScore
                        result.AwayScore
                        away
                        started.ElapsedMilliseconds

                    printfn "Nueva fecha: %s" (next.CurrentDate.ToString "yyyy-MM-dd")
                    0

/// Runs the live runtime the viewer uses, without a window: skips to the end (presentation only, the match is
/// deterministic) and commits the result through the same path as the match page's confirm button.
let private smokeLive () =
    match
        Career.newCareer ()
        |> Result.bind (fun (game, clock) -> Career.advanceUntilMatchday clock game)
    with
    | Error message ->
        eprintfn "%s" message
        1
    | Ok(game, clock) ->
        match GameState.getUserNextFixture game with
        | None ->
            eprintfn "No hay próximo partido."
            1
        | Some(matchId, fixture) ->
            let home = Formats.clubName game fixture.HomeClubId
            let away = Formats.clubName game fixture.AwayClubId
            let game, view = LiveMatchFlow.start game clock matchId
            use wake = new System.Threading.AutoResetEvent(false)
            FootballEngine.MatchRuntime.start view.RuntimeId (fun _ -> wake.Set() |> ignore)
            let started = System.Diagnostics.Stopwatch.StartNew()

            let rec loop (view: LiveView) skipped =
                let view, more = LiveMatchFlow.drain view

                match view.Error, view.Result with
                | Some message, _ -> Error message
                | None, Some result -> Ok(view, result)
                | None, None when started.Elapsed.TotalMinutes > 5.0 -> Error "El partido no terminó en 5 minutos."
                | None, None ->
                    let view, skipped =
                        match view.Live with
                        | Some _ when not skipped ->
                            LiveMatchFlow.submit
                                (FootballEngine.LiveMatch.SkipAhead(
                                    System.Int32.MaxValue * 1<FootballEngine.Core.Match.subtick>
                                ))
                                view,
                            true
                        | Some _ when LiveMatchFlow.isStopped view -> LiveMatchFlow.togglePause view, skipped
                        | _ -> view, skipped

                    if not more then
                        wake.WaitOne(System.TimeSpan.FromSeconds 1.0) |> ignore

                    loop view skipped

            match loop view false with
            | Error message ->
                LiveMatchFlow.close view
                eprintfn "El partido en vivo falló: %s" message
                1
            | Ok(view, result) ->
                LiveMatchFlow.close view

                match
                    FootballEngine.World.WorldRunner.commitUserMatchJobWithBalance (Career.balance ()) clock game result
                with
                | Error message ->
                    eprintfn "No se pudo registrar el resultado: %s" message
                    1
                | Ok committed ->
                    printfn
                        "En vivo: %s %d - %d %s (%ims) · fecha %s"
                        home
                        result.HomeScore
                        result.AwayScore
                        away
                        started.ElapsedMilliseconds
                        (committed.DayResult.GameState.CurrentDate.ToString "yyyy-MM-dd")

                    0

[<EntryPoint>]
let main args =
    // The viewer reports through System.Diagnostics.Trace; FM_TRACE=1 shows it on stderr.
    if System.Environment.GetEnvironmentVariable "FM_TRACE" = "1" then
        System.Diagnostics.Trace.Listeners.Add(new System.Diagnostics.TextWriterTraceListener(System.Console.Error))
        |> ignore

        System.Diagnostics.Trace.AutoFlush <- true

    if Array.contains "--smoke" args then
        smoke ()
    elif Array.contains "--smoke-live" args then
        smokeLive ()
    else
        (Program.mkProgram (State.initWith (Array.contains "--play-match" args)) State.update Shell.view
         |> App.create "Football Engine · Fenix"
         |> App.withSize 1600f 1000f
         |> App.withTheme (fun _ -> Palette.uiTheme)
         |> App.withScene
             (fun gpu ->
                 new StadiumScene(
                     gpu,
                     System.IO.Path.Combine(System.AppContext.BaseDirectory, "Assets", "MatchViewer")
                 ))
             (fun model scene ->
                 let live = model.Match |> Option.filter (fun _ -> model.Route = Route.Match)
                 scene.Bind(live |> Option.bind LiveMatchFlow.binding)

                 live
                 |> Option.iter (fun view ->
                     scene.SetCamera view.Camera
                     scene.SetReadPlay view.ReadPlay))
         |> App.withScenes
             [ Scene.afterMessages "hoy" []
               Scene.withSize 1280f 800f (Scene.afterMessages "hoy-1280" [])
               Scene.afterMessages "plantilla" [ Navigate Route.Squad ]
               Scene.afterMessages "tactica" [ Navigate Route.Tactics ]
               Scene.afterMessages "bandeja" [ Navigate Route.Inbox ]
               Scene.afterMessages "calendario" [ Navigate Route.Calendar ] ]
         |> App.run)
