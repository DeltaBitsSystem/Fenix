module FootballManager.Program

open Fenix.Elmish
open Fenix.Desktop
open FootballEngine.Domain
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

[<EntryPoint>]
let main args =
    if Array.contains "--smoke" args then
        smoke ()
    else
        (Program.mkProgram State.init State.update Shell.view
         |> App.create "Football Engine · Fenix"
         |> App.withSize 1600f 1000f
         |> App.withTheme (fun _ -> Palette.uiTheme)
         |> App.withScenes
             [ Scene.afterMessages "hoy" []
               Scene.withSize 1280f 800f (Scene.afterMessages "hoy-1280" [])
               Scene.afterMessages "plantilla" [ Navigate Route.Squad ]
               Scene.afterMessages "tactica" [ Navigate Route.Tactics ]
               Scene.afterMessages "bandeja" [ Navigate Route.Inbox ]
               Scene.afterMessages "calendario" [ Navigate Route.Calendar ] ]
         |> App.run)
