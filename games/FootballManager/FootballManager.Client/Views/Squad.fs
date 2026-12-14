namespace FootballManager.Views

open FootballManager
open FootballEngine
open Fenix.Core
open Fenix.Dsl
open Fenix.Dsl.Props
open FootballEngine.Domain
open FootballManager.Views.Components

module SquadView =

    let private headerCell (labelText: string) (widthValue: float32) =
        label (Palette.bodyBold 10f Palette.textMuted) labelText [ width widthValue; textAlign TextAlign.Left ]

    let private valueColor skill =
        if skill >= 140 then Palette.success
        elif skill >= 120 then Palette.accent
        elif skill >= 100 then Palette.textMain
        else Palette.textMuted

    let private moodColor value =
        if value >= 70 then Palette.success
        elif value >= 45 then Palette.warning
        else Palette.danger

    let private statusText status =
        match status with
        | Available -> "Disponible", Palette.textDim
        | Suspended matches -> $"Suspendido {matches}", Palette.danger
        | Injured(_, until) ->
            let returnDate = until.ToString "dd/MM"
            $"Lesionado hasta {returnDate}", Palette.danger

    let private row (index: int) (player: Squad.Row) : Element =
        let status, statusColor = statusText player.Status

        hstack
            [ widthFill
              height 36f
              paddingHorizontal 14f
              gap 0f
              align Align.Center
              background (fill (if index % 2 = 0 then Palette.bgCard else Palette.bgSubtle)) ]
            [ label
                  (Palette.body 11.5f Palette.textDim)
                  (player.Number |> Option.map string |> Option.defaultValue "—")
                  [ width 36f ]
              hstack
                  [ gap 7f; align Align.Center; width 300f ]
                  [ hstack
                        [ width 5f
                          height 5f
                          cornerRadius 999f
                          background (
                              fill (
                                  if player.IsStarter then
                                      Palette.accent
                                  else
                                      Color.Transparent
                              )
                          ) ]
                        []
                    label
                        (Palette.bodyBold
                            12.5f
                            (if player.IsStarter then
                                 Palette.textMain
                             else
                                 Palette.textSub))
                        player.Name
                        [ textMaxLines 1 ] ]
              hstack
                  [ width 54f; align Align.Center ]
                  [ hstack
                        [ background (fill Palette.bgElevated)
                          cornerRadius 4f
                          paddingHorizontal 6f
                          height 18f
                          align Align.Center ]
                        [ label
                              (Palette.bodyBold 9.5f Palette.textMuted)
                              (Formats.positionLabel player.Position)
                              [ height 12f ] ] ]
              label (Palette.body 12f Palette.textSub) (string player.Age) [ width 50f ]
              label (Palette.bodyBold 12f (valueColor player.CurrentSkill)) (string player.CurrentSkill) [ width 50f ]
              label (Palette.body 12f Palette.textMuted) (string player.PotentialSkill) [ width 50f ]
              label (Palette.body 12f Palette.textSub) player.Value [ width 95f ]
              hstack
                  [ width 150f; gap 6f; align Align.Center ]
                  [ hstack
                        [ width 44f
                          height 4f
                          cornerRadius 999f
                          background (fill Palette.bgElevated) ]
                        [ hstack
                              [ width (44f * float32 player.Condition / 100f)
                                height 4f
                                cornerRadius 999f
                                background (fill (moodColor player.Condition)) ]
                              [] ]
                    label (Palette.body 11f statusColor) status [ textMaxLines 1 ] ] ]

    let view (gs: GameState) : Element =
        let players = Squad.rows gs

        let totalValue =
            players
            |> List.sumBy (fun player -> Money.toDecimal (Player.playerValue player.CurrentSkill))

        let averageSkill =
            players |> List.averageBy (fun player -> float player.CurrentSkill)

        let starters = players |> List.filter _.IsStarter |> List.length

        let tile title value color =
            vstack [ gap 3f ] [ eyebrow title []; display 24f color value [] ]

        vstack
            [ gap 16f; padding 24f; paddingBottom 34f; widthFill ]
            [ hstack
                  [ widthFill; align Align.Center; accessibleName "squad-heading" ]
                  [ vstack
                        [ gap 2f; flex 1f; accessibleName "squad-heading-title" ]
                        [ display 32f Palette.textMain "PLANTILLA" []
                          body 12.5f Palette.textMuted $"{players.Length} jugadores · {starters} titulares" [] ]
                    hstack
                        [ gap 10f; shrink 0f ]
                        [ primaryButton
                              "ORDENAR POR PUESTO"
                              [ height 34f
                                paddingHorizontal 14f
                                textStyle (Palette.bodyBold 11f Palette.onAccent) ] ] ]
              card
                  [ widthFill; accessibleName "squad-table" ]
                  [ hstack
                        [ widthFill
                          paddingHorizontal 14f
                          height 46f
                          gap 0f
                          align Align.Center
                          background (fill Palette.bgElevated) ]
                        [ headerCell "#" 36f
                          headerCell "JUGADOR" 300f
                          headerCell "POS" 54f
                          headerCell "EDAD" 50f
                          headerCell "CA" 50f
                          headerCell "PA" 50f
                          headerCell "VALOR" 95f
                          headerCell "CONDICIÓN / ESTADO" 150f ]
                    yield! players |> List.mapi row ]
              hstack
                  [ widthFill; gap 12f ]
                  [ card [ grow 1f; padding 16f ] [ tile "Media de CA" (averageSkill.ToString "0.0") Palette.accent ]
                    card
                        [ grow 1f; padding 16f ]
                        [ tile "Valor de la plantilla" (Formats.money (Money.ofDecimal totalValue)) Palette.success ]
                    card
                        [ grow 1f; padding 16f ]
                        [ tile
                              "Titulares asignados"
                              $"{starters}/11"
                              (if starters = 11 then Palette.success else Palette.warning) ] ] ]
