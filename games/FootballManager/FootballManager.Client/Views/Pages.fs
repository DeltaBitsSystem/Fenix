namespace FootballManager.Views

open FootballManager
open Fenix.Core
open Fenix.Dsl
open Fenix.Dsl.Props
open FootballEngine.Domain
open FootballManager.Views.Components

module Pages =

    let private fixtureRows (gs: GameState) (pending: bool) (count: int) =
        gs.Competitions
        |> Map.toSeq
        |> Seq.collect (fun (_, competition) ->
            competition.Fixtures
            |> Map.toSeq
            |> Seq.map (fun (_, fixture) -> competition, fixture))
        |> Seq.filter (fun (competition, fixture) ->
            MatchFixture.involves gs.UserClubId fixture
            && (if pending then
                    MatchFixture.isPending fixture
                else
                    MatchFixture.isPlayed fixture))
        |> (if pending then Seq.sortBy else Seq.sortByDescending) (fun (_, fixture) -> fixture.ScheduledDate)
        |> Seq.truncate count
        |> Seq.toList

    let calendar (gs: GameState) : Element =
        let fixtures = fixtureRows gs true 10

        let row (competition: Competition, fixture: MatchFixture) =
            let isHome = fixture.HomeClubId = gs.UserClubId
            let rival = if isHome then fixture.AwayClubId else fixture.HomeClubId

            hstack
                [ widthFill
                  height 46f
                  paddingHorizontal 16f
                  align Align.Center
                  gap 16f
                  background (fill Palette.bgCard) ]
                [ label (Palette.bodyBold 12f Palette.accent) (Formats.shortDate fixture.ScheduledDate) [ width 110f ]
                  label (Palette.body 11.5f Palette.textMuted) competition.Name [ width 220f; textMaxLines 1 ]
                  crest (ClubIdentity.kitOf gs rival) 22f
                  label
                      (Palette.bodyBold 12.5f Palette.textMain)
                      (Formats.clubName gs rival)
                      [ grow 1f; textMaxLines 1 ]
                  chip
                      (if isHome then "LOCAL" else "VISITANTE")
                      (if isHome then Palette.accent else Palette.textSub)
                      Palette.bgElevated
                      Palette.border ]

        vstack
            [ gap 16f; padding 24f; paddingBottom 34f; widthFill ]
            [ display 32f Palette.textMain "CALENDARIO" []
              card
                  [ widthFill ]
                  [ hstack
                        [ widthFill
                          height 40f
                          paddingHorizontal 16f
                          align Align.Center
                          background (fill Palette.bgElevated) ]
                        [ eyebrow "Próximos partidos" [] ]
                    yield! fixtures |> List.map row ] ]

    let lastMatch (gs: GameState) : Element =
        match fixtureRows gs false 1 with
        | [] -> card [ widthFill; padding 24f ] [ body 13f Palette.textMuted "Todavía no jugaste ningún partido." [] ]
        | (competition, fixture) :: _ ->
            let score =
                match fixture.HomeScore, fixture.AwayScore with
                | Some home, Some away -> $"{home} - {away}"
                | _ -> "—"

            let matchDate = fixture.ScheduledDate.ToString("dddd d MMMM", Formats.culture)

            card
                [ widthFill; padding 28f; gap 20f ]
                [ eyebrow $"{competition.Name} · {matchDate}" []
                  hstack
                      [ widthFill; gap 20f; align Align.Center ]
                      [ hstack
                            [ gap 12f; align Align.Center; grow 1f ]
                            [ crest (ClubIdentity.kitOf gs fixture.HomeClubId) 40f
                              display 36f Palette.textMain (Formats.clubName gs fixture.HomeClubId) [] ]
                        display 44f Palette.accent score []
                        hstack
                            [ gap 12f; align Align.Center; grow 1f; justify Justify.End ]
                            [ display 36f Palette.textSub (Formats.clubName gs fixture.AwayClubId) []
                              crest (ClubIdentity.kitOf gs fixture.AwayClubId) 40f ] ]
                  divider
                  body
                      13f
                      Palette.textMuted
                      "El informe táctico completo y la repetición llegan cuando se porte el visor 3D."
                      [ textWrap true ] ]

    let placeholder (route: Route) : Element =
        card
            [ widthFill; padding 28f; gap 12f ]
            [ eyebrow "Sección en port" []
              display 30f Palette.textMain ((Route.title route).ToUpperInvariant()) []
              body
                  13f
                  Palette.textMuted
                  "Esta pantalla todavía no tiene su versión Fenix. La navegación, el estado de la carrera y las pantallas de Hoy, Plantilla, Táctica, Bandeja y Calendario ya funcionan sobre el motor real."
                  [ textWrap true; width 760f ] ]
