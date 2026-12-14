namespace FootballManager.Views

open FootballManager
open Fenix.Core
open Fenix.Dsl
open Fenix.Dsl.Props
open Fenix.Controls
open FootballEngine.Domain
open FootballManager.Views.Components

module Shell =

    let private leagueLine (gs: GameState) =
        match ClubIdentity.leagueStanding gs gs.UserClubId with
        | Some(league, Some position) -> $"{position}.º · {league}"
        | Some(league, None) -> league
        | None -> gs.PrimaryCountry

    let private navItem
        (model: Model)
        (route: Route)
        (glyph: IconGlyph)
        (labelText: string)
        (badge: int option)
        (dispatch: Msg -> unit)
        =
        Components.navItem glyph labelText (model.Route = route) badge (fun () -> dispatch (Navigate route))

    let private sectionTitle (text: string) =
        label (Palette.bodyBold 9.5f Palette.textDim) text [ paddingLeft 12f; paddingTop 14f; paddingBottom 4f ]

    let sidebar (model: Model) (gs: GameState) (dispatch: Msg -> unit) : Element =
        let pending = Inbox.pendingActionCount gs.Inbox

        vstack
            [ width 262f
              shrink 0f
              heightFill
              background (fill Palette.bgSidebar)
              gap 1f ]
            [ hstack
                  [ widthFill; padding 16f; gap 12f; align Align.Center ]
                  [ crest (ClubIdentity.kitOf gs gs.UserClubId) 44f
                    vstack
                        [ gap 1f ]
                        [ display 18f Palette.textMain (Formats.clubName gs gs.UserClubId) [ textMaxLines 1 ]
                          body 10.5f Palette.textMuted (leagueLine gs) [ textMaxLines 1 ] ] ]
              divider
              vstack
                  [ padding 10f; gap 1f ]
                  [ sectionTitle "HOY"
                    navItem model Route.Today Icons.home "Hoy" None dispatch
                    navItem model Route.Inbox Icons.inbox "Bandeja" (Some pending) dispatch
                    navItem model Route.News Icons.news "Noticias" None dispatch
                    sectionTitle "PREPARAR"
                    navItem model Route.Squad Icons.squad "Plantilla" None dispatch
                    navItem model Route.Tactics Icons.tactics "Táctica" None dispatch
                    navItem model Route.Training Icons.training "Entrenamiento" None dispatch
                    sectionTitle "JUGAR"
                    navItem model Route.Calendar Icons.calendar "Calendario" None dispatch
                    navItem model Route.LastMatch Icons.ball "Último partido" None dispatch
                    sectionTitle "MERCADO"
                    navItem model Route.Transfers Icons.transfers "Transferencias" None dispatch
                    navItem model Route.Scouting Icons.scouting "Scouting" None dispatch
                    sectionTitle "CLUB"
                    navItem model Route.Finances Icons.finances "Finanzas" None dispatch
                    navItem model Route.Board Icons.board "Directiva" None dispatch ]
              hstack [ grow 1f ] []
              divider
              vstack
                  [ padding 10f ]
                  [ navItem model Route.Settings Icons.settings "Ajustes" None dispatch
                    body 10.5f Palette.textFaint "Football Engine · port Fenix" [ paddingLeft 14f ] ] ]

    let private seasonLine (gs: GameState) =
        let competition =
            match ClubIdentity.leagueStanding gs gs.UserClubId with
            | Some(league, _) -> league
            | None -> ""

        [ string gs.CurrentDate.Year; competition ]
        |> List.filter (fun part -> part <> "")
        |> String.concat " · "

    let private header (model: Model) (gs: GameState) (dispatch: Msg -> unit) : Element =
        let hasMatchToday =
            GameState.getUserNextFixture gs
            |> Option.exists (fun (_, fixture) -> fixture.ScheduledDate.Date = gs.CurrentDate.Date)

        let actionLabel =
            if model.Busy then "SIMULANDO..."
            elif hasMatchToday then "PREPARAR PARTIDO"
            else "AVANZAR AL PARTIDO"

        hstack
            [ widthFill
              shrink 0f
              height 88f
              paddingHorizontal 24f
              gap 20f
              align Align.Center
              background (fill Palette.bgMain) ]
            [ vstack
                  [ gap 1f; grow 1f ]
                  [ display 28f Palette.textMain (Formats.longDate gs.CurrentDate) [ textMaxLines 1 ]
                    body 11.5f Palette.textMuted (seasonLine gs) [ textMaxLines 1 ] ]
              hstack
                  [ width 272f
                    shrink 0f
                    height 38f
                    paddingHorizontal 12f
                    gap 8f
                    cornerRadius 8f
                    border (stroke Palette.border)
                    background (fill Palette.bgSubtle)
                    align Align.Center ]
                  [ Icons.draw Icons.search 15f Palette.textDim
                    body 12.5f Palette.textDim "Buscar jugadores, clubes o mensajes" [ textMaxLines 1 ] ]
              hstack
                  [ gap 10f; shrink 0f; align Align.Center ]
                  [ body 11.5f Palette.warning "Sin guardar" []
                    ghostButton "GUARDAR" [ width 84f; paddingHorizontal 0f ] ]
              primaryButton
                  actionLabel
                  [ width 210f
                    onClick (fun () ->
                        if hasMatchToday then
                            dispatch PlayMatch
                        else
                            dispatch AdvanceDay)
                    enabled (not model.Busy) ] ]

    let private banner (model: Model) (dispatch: Msg -> unit) : Element =
        match model.Error, model.Notice with
        | Some message, _ ->
            hstack
                [ widthFill
                  paddingHorizontal 24f
                  paddingVertical 10f
                  gap 12f
                  align Align.Center
                  shrink 0f
                  background (fill (Palette.danger.WithOpacity 0.16f)) ]
                [ label (Palette.bodyBold 12f Palette.danger) message [ grow 1f; textMaxLines 2 ]
                  ghostButton "CERRAR" [ height 28f; onClick (fun () -> dispatch DismissError) ] ]
        | None, Some message ->
            hstack
                [ widthFill
                  paddingHorizontal 24f
                  paddingVertical 10f
                  gap 12f
                  align Align.Center
                  shrink 0f
                  background (fill (Palette.success.WithOpacity 0.12f)) ]
                [ label (Palette.bodyBold 12f Palette.success) message [ grow 1f ]
                  ghostButton "OK" [ height 28f; onClick (fun () -> dispatch DismissNotice) ] ]
        | None, None -> hstack [ height 0f ] []

    let private page (model: Model) (gs: GameState) (dispatch: Msg -> unit) : Element =
        match model.Route with
        | Route.Today -> Home.view model gs dispatch
        | Route.Inbox -> InboxView.view model gs dispatch
        | Route.Squad -> SquadView.view gs
        | Route.Tactics -> TacticsView.view gs
        | Route.Calendar -> Pages.calendar gs
        | Route.LastMatch -> Pages.lastMatch gs
        | route -> Pages.placeholder route

    let view (model: Model) (dispatch: Msg -> unit) : Element =
        match model.Game, model.Match with
        | Some _, Some live when model.Route = Route.Match -> MatchView.view live dispatch
        | None, _ ->
            vstack
                [ widthFill
                  heightFill
                  justify Justify.Center
                  align Align.Center
                  gap 10f
                  background (fill Palette.bgMain) ]
                [ display 34f Palette.textMain "FOOTBALL ENGINE" []
                  body 13f Palette.danger (model.Error |> Option.defaultValue "No se pudo cargar el mundo.") [] ]
        | Some gs, _ ->
            let isInbox = model.Route = Route.Inbox

            let content =
                if isInbox then
                    page model gs dispatch
                else
                    ScrollContainer.create Palette.uiTheme [ widthFill; heightFill ] [ page model gs dispatch ]

            hstack
                [ widthFill; heightFill; background (fill Palette.bgMain) ]
                [ sidebar model gs dispatch
                  hstack [ width 1f; heightFill; background (fill Palette.border) ] []
                  vstack
                      [ flex 1f; heightFill; gap 0f ]
                      [ header model gs dispatch; banner model dispatch; divider; content ] ]
