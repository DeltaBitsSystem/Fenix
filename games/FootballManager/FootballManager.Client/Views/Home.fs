namespace FootballManager.Views

open FootballEngine
open FootballManager
open Fenix.Core
open Fenix.Dsl
open Fenix.Dsl.Props
open FootballEngine.Domain
open FootballEngine.Core.Match
open FootballManager.Views.Components

module Home =

    let private fixtureOf (gs: GameState) = GameState.getUserNextFixture gs

    let private lastPlayed (gs: GameState) =
        gs.Competitions
        |> Map.toSeq
        |> Seq.collect (fun (_, competition) -> competition.Fixtures |> Map.toSeq)
        |> Seq.filter (fun (_, fixture) -> MatchFixture.isPlayed fixture && MatchFixture.involves gs.UserClubId fixture)
        |> Seq.sortByDescending (fun (_, fixture) -> fixture.ScheduledDate)
        |> Seq.tryHead

    let private recentResults (gs: GameState) (count: int) =
        gs.Competitions
        |> Map.toSeq
        |> Seq.collect (fun (_, competition) -> competition.Fixtures |> Map.toSeq)
        |> Seq.filter (fun (_, fixture) -> MatchFixture.isPlayed fixture && MatchFixture.involves gs.UserClubId fixture)
        |> Seq.sortByDescending (fun (_, fixture) -> fixture.ScheduledDate)
        |> Seq.truncate count
        |> Seq.toList

    let private teamLine (gs: GameState) (clubId: ClubId) (color: Color) (size: float32) =
        hstack
            [ gap 12f; align Align.Center ]
            [ crest (ClubIdentity.kitOf gs clubId) size
              display (size * 0.9f) color (Formats.clubName gs clubId) [] ]

    let private categoryText category =
        match category with
        | Development -> "DESARROLLO", Palette.accentAlt
        | Transfer -> "TRANSFERENCIAS", Palette.accentAlt
        | BoardUpdate -> "DIRECTIVA", Palette.accent
        | MatchReport -> "PARTIDO", Palette.success
        | InjuryMessage -> "LESIONES", Palette.danger
        | Contract -> "CONTRATO", Palette.textMuted
        | Situation -> "DECISIÓN", Palette.hot

    let private coachCard (view: Coach.View) : Element =
        let record =
            match view.Record with
            | Coach.FirstMeeting -> "Primer cruce"
            | Coach.Meetings(played, won, drawn, lost) -> $"PJ {played} · G {won} · E {drawn} · P {lost}"

        let column title content =
            vstack [ gap 4f; margin 0f ] [ eyebrow title []; content ]

        vstack
            [ gap 9f
              padding 14f
              background (fill Palette.bgSubtle)
              border (stroke Palette.border)
              cornerRadius 8f
              width 344f ]
            [ hstack
                  [ gap 8f; align Align.Center; wrap Wrap ]
                  [ Icons.draw Icons.whistle 17f Palette.accent
                    label (Palette.bodyBold 14.5f Palette.textMain) view.Name []
                    chip view.Archetype Palette.accent (Palette.accent.WithOpacity 0.12f) Palette.accent ]
              body 12.5f Palette.textSub view.Behaviour [ textWrap true; width 306f ]
              hstack
                  [ gap 26f ]
                  [ column "LECTURA DE JUEGO" (stars view.Stars)
                    column "HISTORIAL CONTRA VOS" (label (Palette.body 12.5f Palette.textMain) record []) ]
              column
                  "CÓMO TE VA A JUGAR"
                  (body
                      12.5f
                      (Palette.color "#F2A06B")
                      $"{view.Formation} · {view.PlanReason}"
                      [ textWrap true; width 306f ]) ]

    let private matchup (gs: GameState) (dispatch: Msg -> unit) : Element list =
        match fixtureOf gs with
        | None ->
            [ label (Palette.display 30f Palette.textMain) "Sin partido programado" []
              body 13f Palette.textMuted "La temporada terminó o todavía no hay fixture." [] ]
        | Some(_, fixture) ->
            let isToday = fixture.ScheduledDate.Date = gs.CurrentDate.Date
            let isHome = fixture.HomeClubId = gs.UserClubId

            let badge =
                if isToday then
                    chip "Jornada de partido" Palette.accent (Palette.accent.WithOpacity 0.14f) Palette.accent
                else
                    chip (Formats.shortDate fixture.ScheduledDate) Palette.textSub Palette.bgElevated Palette.border

            [ badge
              hstack
                  [ gap 18f; align Align.Center; widthFill ]
                  [ teamLine gs fixture.HomeClubId Palette.textMain 34f
                    label (Palette.display 20f Palette.textDim) "VS" [ align Align.Center ]
                    teamLine gs fixture.AwayClubId Palette.textSub 34f ]
              let venue = if isHome then "Local" else "Visitante"

              body 13f Palette.textMuted $"{Formats.shortDate fixture.ScheduledDate} · {venue}" [ align Align.Center ] ]

    let private actionRow (gs: GameState) (model: Model) (dispatch: Msg -> unit) : Element =
        let pending = Inbox.pendingActionCount gs.Inbox

        let hasMatchToday =
            fixtureOf gs
            |> Option.exists (fun (_, fixture) -> fixture.ScheduledDate.Date = gs.CurrentDate.Date)

        let playLabel =
            if model.Busy then "SIMULANDO..."
            else if hasMatchToday then "JUGAR PARTIDO"
            else "AVANZAR AL PARTIDO"

        hstack
            [ gap 10f; wrap Wrap ]
            [ primaryButton
                  playLabel
                  [ onClick (fun () ->
                        if hasMatchToday then
                            dispatch PlayMatch
                        else
                            dispatch AdvanceDay)
                    enabled (not model.Busy) ]
              secondaryButton "REVISAR TÁCTICA" [ onClick (fun () -> dispatch (Navigate Route.Tactics)) ]
              if pending > 0 then
                  secondaryButton $"MENSAJES: {pending}" [ onClick (fun () -> dispatch (Navigate Route.Inbox)) ]
              match lastPlayed gs with
              | Some _ -> secondaryButton "ÚLTIMO RESULTADO" [ onClick (fun () -> dispatch (Navigate Route.LastMatch)) ]
              | None -> () ]

    let private matchdayCard (gs: GameState) (model: Model) (dispatch: Msg -> unit) : Element =
        let readiness = Lineup.readiness gs
        let coach = Coach.project (Career.balance ()) gs

        hstack
            [ widthFill
              background (fill Palette.bgCard)
              border (stroke Palette.borderLight)
              cornerRadius 10f
              overflow Overflow.Hidden ]
            [ hstack [ width 4f; background (fill Palette.accent) ] []
              vstack
                  [ flex 1f; padding 22f; gap 13f ]
                  [ yield! matchup gs dispatch
                    divider
                    body
                        15f
                        (if readiness.IsReady then
                             Palette.textMain
                         else
                             Palette.warning)
                        (if readiness.IsReady then
                             "Alineación disponible"
                         else
                             "La alineación necesita atención")
                        []
                    body 12.5f Palette.textSub $"{readiness.SlotCount - readiness.EmptySlots}/11 puestos asignados" []
                    actionRow gs model dispatch
                    body
                        11.5f
                        Palette.textDim
                        "El partido no empezó. Revisá la táctica; el kickoff usa tu once e instrucciones actuales."
                        [ textWrap true; width 520f ] ]
              match coach with
              | Some view ->
                  vstack [ width 400f; shrink 0f; padding 16f; border (stroke Palette.border) ] [ coachCard view ]
              | None -> () ]

    let private pulseChip (labelText: string) (color: Color) : Element =
        hstack
            [ background (fill (color.WithOpacity 0.16f))
              border (stroke (color.WithOpacity 0.7f))
              cornerRadius 999f
              paddingHorizontal 12f
              paddingVertical 6f ]
            [ label (Palette.bodyBold 11.5f Palette.textMain) labelText [] ]

    let private pulseCard (gs: GameState) (dispatch: Msg -> unit) : Element =
        let openDecisions = gs.Situations |> List.filter SituationRules.isOpen

        let promises = FootballEngine.World.Pulse.Situations.activePromises gs

        let incomingBids =
            gs.PendingNegotiations.Values
            |> Seq.filter (fun negotiation ->
                negotiation.SellerClubId = gs.UserClubId && Negotiation.isOfferMade negotiation)
            |> Seq.toList

        let unsettled =
            GameState.getUserSquad gs
            |> List.filter (fun player -> player.Mood.Unrest.IsSome || player.Mood.TransferListed)

        let recentDeals = gs.Market.Completed.Length + gs.Market.Loans.Count

        let chips =
            [ if not openDecisions.IsEmpty then
                  pulseChip $"Decisiones abiertas: {openDecisions.Length}" Palette.warning
              if not promises.IsEmpty then
                  pulseChip $"Promesas activas: {promises.Length}" Palette.accent
              if not incomingBids.IsEmpty then
                  pulseChip $"Ofertas recibidas: {incomingBids.Length}" Palette.success
              if not unsettled.IsEmpty then
                  pulseChip $"Jugadores inquietos: {unsettled.Length}" Palette.hot
              if recentDeals > 0 then
                  pulseChip $"Movimientos de mercado: {recentDeals}" Palette.accentAlt ]

        vstack
            [ widthFill
              gap 8f
              padding 18f
              paddingVertical 14f
              background (fill Palette.bgCard)
              border (stroke Palette.border)
              cornerRadius 10f ]
            [ eyebrow "Vestuario y pulso del mercado" []
              if chips.IsEmpty then
                  body 12.5f Palette.textMuted "Sin novedades por ahora." []
              else
                  hstack [ gap 8f; wrap Wrap ] chips ]

    let private inboxCard (gs: GameState) (model: Model) (dispatch: Msg -> unit) : Element =
        let messages =
            gs.Inbox
            |> List.sortByDescending (fun message -> message.Date, message.Id)
            |> List.truncate 3

        let row (message: InboxMessage) =
            let category, color = categoryText message.Category

            hstack
                [ widthFill
                  gap 14f
                  paddingVertical 12f
                  align Align.Center
                  onClick (fun () -> dispatch (OpenMessage message.Id))
                  cursor Fenix.Platform.Cursor.Hand ]
                [ hstack
                      [ background (fill (color.WithOpacity 0.18f))
                        border (stroke color)
                        cornerRadius 6f
                        paddingHorizontal 10f
                        paddingVertical 5f
                        minWidth 116f
                        align Align.Center ]
                      [ label (Palette.bodyBold 10f color) category [] ]
                  vstack
                      [ gap 2f; grow 1f ]
                      [ label (Palette.bodyBold 13.5f Palette.textMain) message.Subject [ textMaxLines 1 ]
                        body 11.5f Palette.textMuted $"{message.From} · {message.Body}" [ textMaxLines 1; width 760f ] ]
                  secondaryButton
                      "ABRIR"
                      [ height 32f
                        paddingHorizontal 14f
                        textStyle (Palette.bodyBold 11.5f Palette.textMain)
                        onClick (fun () -> dispatch (OpenMessage message.Id)) ]
                  ghostButton "DESPUÉS" [ height 32f; onClick (fun () -> dispatch (OpenMessage message.Id)) ] ]

        vstack
            [ widthFill
              background (fill Palette.bgCard)
              border (stroke Palette.border)
              cornerRadius 10f
              overflow Overflow.Hidden ]
            [ hstack
                  [ widthFill
                    paddingHorizontal 18f
                    paddingVertical 13f
                    background (fill Palette.bgSubtle)
                    align Align.Center ]
                  [ Icons.draw Icons.inbox 16f Palette.accent
                    label (Palette.bodyBold 12f Palette.textMain) " BANDEJA — LO QUE IMPORTA" [ grow 1f ]
                    label
                        (Palette.bodyBold 11.5f Palette.accent)
                        $"VER LOS {gs.Inbox.Length} MENSAJES"
                        [ cursor Fenix.Platform.Cursor.Hand
                          onClick (fun () -> dispatch (Navigate Route.Inbox)) ] ]
              vstack [ paddingHorizontal 18f; paddingBottom 8f ] (messages |> List.map row) ]

    let private resultsCard (gs: GameState) : Element option =
        let results = recentResults gs 3

        if results.IsEmpty then
            None
        else
            let row (_, fixture: MatchFixture) =
                let home = Formats.clubName gs fixture.HomeClubId
                let away = Formats.clubName gs fixture.AwayClubId

                let score =
                    match fixture.HomeScore, fixture.AwayScore with
                    | Some homeScore, Some awayScore -> $"{homeScore} - {awayScore}"
                    | _ -> "—"

                hstack
                    [ widthFill; height 34f; gap 12f; align Align.Center ]
                    [ label (Palette.body 11.5f Palette.textDim) (Formats.shortDate fixture.ScheduledDate) [ width 92f ]
                      label
                          (Palette.body
                              12.5f
                              (if fixture.HomeClubId = gs.UserClubId then
                                   Palette.textMain
                               else
                                   Palette.textSub))
                          home
                          [ width 220f; textMaxLines 1 ]
                      label (Palette.display 18f Palette.accent) score [ width 60f; textAlign TextAlign.Center ]
                      label
                          (Palette.body
                              12.5f
                              (if fixture.AwayClubId = gs.UserClubId then
                                   Palette.textMain
                               else
                                   Palette.textSub))
                          away
                          [ width 220f; textMaxLines 1 ] ]

            Some(
                vstack
                    [ widthFill
                      gap 6f
                      padding 18f
                      background (fill Palette.bgCard)
                      border (stroke Palette.border)
                      cornerRadius 10f ]
                    [ eyebrow "Últimos resultados" []; yield! results |> List.map row ]
            )

    let view (model: Model) (gs: GameState) (dispatch: Msg -> unit) : Element =
        let content =
            [ matchdayCard gs model dispatch
              pulseCard gs dispatch
              inboxCard gs model dispatch ]
            @ (resultsCard gs |> Option.toList)

        vstack [ gap 16f; padding 24f; paddingBottom 34f; widthFill ] content
