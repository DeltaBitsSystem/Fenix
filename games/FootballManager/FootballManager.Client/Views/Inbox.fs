namespace FootballManager.Views

open FootballManager
open Fenix.Core
open Fenix.Dsl
open Fenix.Dsl.Props
open FootballEngine.Domain
open FootballManager.Views.Components

module InboxView =

    let private categoryText category =
        match category with
        | Development -> "DESARROLLO", Palette.accentAlt
        | Transfer -> "TRANSFERENCIAS", Palette.accentAlt
        | BoardUpdate -> "DIRECTIVA", Palette.accent
        | MatchReport -> "PARTIDO", Palette.success
        | InjuryMessage -> "LESIONES", Palette.danger
        | Contract -> "CONTRATO", Palette.textMuted
        | Situation -> "DECISIÓN", Palette.hot

    let private listRow (message: InboxMessage) (selected: bool) (dispatch: Msg -> unit) : Element =
        let category, color = categoryText message.Category

        hstack
            [ widthFill
              padding 12f
              gap 10f
              cornerRadius 8f
              align Align.Start
              background (fill (if selected then Palette.bgCardHover else Color.Transparent))
              borderBottom (stroke Palette.border)
              cursor Fenix.Platform.Cursor.Hand
              onClick (fun () -> dispatch (OpenMessage message.Id)) ]
            [ hstack
                  [ width 4f
                    height 34f
                    cornerRadius 999f
                    background (fill (if message.IsRead then Color.Transparent else color)) ]
                  []
              vstack
                  [ gap 3f; grow 1f ]
                  [ hstack
                        [ widthFill; align Align.Center ]
                        [ label (Palette.bodyBold 9.5f color) category [ grow 1f ]
                          label (Palette.body 10.5f Palette.textDim) (message.Date.ToString "dd/MM") [ shrink 0f ] ]
                    label
                        (Palette.bodyBold 12.5f (if message.IsRead then Palette.textSub else Palette.textMain))
                        message.Subject
                        [ textMaxLines 1 ]
                    body 11f Palette.textMuted message.From [ textMaxLines 1 ] ] ]

    let private detail (message: InboxMessage) : Element =
        let category, color = categoryText message.Category

        card
            [ flex 1f; padding 24f; gap 14f ]
            [ chip category color (color.WithOpacity 0.16f) color
              display 30f Palette.textMain message.Subject [ textWrap true; width 800f ]
              let dateText = message.Date.ToString("dddd d MMMM yyyy", Formats.culture)
              body 12f Palette.textMuted $"{message.From} · {dateText}" []
              divider
              body 14f Palette.textSub message.Body [ textWrap true; width 820f ]

              if message.RequiresAction then
                  hstack [ gap 10f ] [ primaryButton "TOMAR DECISIÓN" [] ]

              divider
              eyebrow "¿Necesita respuesta?" []

              body
                  12f
                  Palette.textMuted
                  (if message.RequiresAction then
                       "Sí. La decisión queda pendiente hasta que la tomes."
                   else
                       "No. Es informativo.")
                  [] ]

    let view (model: Model) (gs: GameState) (dispatch: Msg -> unit) : Element =
        let messages =
            gs.Inbox |> List.sortByDescending (fun message -> message.Date, message.Id)

        let selected =
            model.SelectedMessage
            |> Option.orElse (messages |> List.tryHead |> Option.map _.Id)

        let pending = Inbox.pendingActionCount gs.Inbox

        vstack
            [ gap 16f; padding 24f; paddingBottom 34f; widthFill; heightFill ]
            [ hstack
                  [ widthFill; align Align.Center ]
                  [ vstack
                        [ gap 2f; flex 1f ]
                        [ display 32f Palette.textMain "BANDEJA" []
                          body
                              12.5f
                              Palette.textMuted
                              $"{messages.Length} mensajes · {pending} decisiones pendientes"
                              [] ]
                    hstack
                        [ gap 8f; shrink 0f ]
                        [ stat "Sin leer" (string (Inbox.unreadCount gs.Inbox)) Palette.accent
                          stat "Decisiones" (string pending) Palette.warning ] ]
              hstack
                  [ gap 16f; align Align.Start; flex 1f; widthFill ]
                  [ card
                        [ width 460f; shrink 0f; padding 10f; gap 2f ]
                        (messages
                         |> List.map (fun message -> listRow message (Some message.Id = selected) dispatch))
                    match
                        selected
                        |> Option.bind (fun id -> messages |> List.tryFind (fun message -> message.Id = id))
                    with
                    | Some message -> detail message
                    | None -> card [ grow 1f; padding 24f ] [ body 13f Palette.textMuted "No hay mensajes." [] ] ] ]
