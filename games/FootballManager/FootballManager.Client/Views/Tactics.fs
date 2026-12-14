namespace FootballManager.Views

open FootballManager
open Fenix.Core
open Fenix.Dsl
open Fenix.Dsl.Props
open Fenix.Render
open FootballEngine.Domain
open FootballManager.Views.Components

module TacticsView =

    let private instructionLabel instruction =
        match instruction with
        | Instruction.Mentality -> "Mentalidad"
        | Instruction.DefensiveLine -> "Línea defensiva"
        | Instruction.PressingIntensity -> "Presión"
        | Instruction.Width -> "Amplitud"
        | Instruction.Tempo -> "Ritmo"
        | Instruction.Directness -> "Verticalidad"
        | Instruction.PressTriggerZone -> "Zona de presión"

    let private instructionValue (lineup: Lineup) instruction =
        let instructions = lineup.Instructions

        match instruction with
        | Instruction.Mentality -> instructions.Mentality
        | Instruction.DefensiveLine -> instructions.DefensiveLine
        | Instruction.PressingIntensity -> instructions.PressingIntensity
        | Instruction.Width -> instructions.Width
        | Instruction.Tempo -> instructions.Tempo
        | Instruction.Directness -> instructions.Directness
        | Instruction.PressTriggerZone -> instructions.PressTriggerZone

    let private pitch (gs: GameState) (lineup: Lineup) (pitchWidth: float32) (pitchHeight: float32) : Element =
        Drawing.create [ width pitchWidth; height pitchHeight; cornerRadius 10f ] (fun context ->
            let bounds = context.Bounds
            let canvas = context.Canvas
            let inset = 12f

            let lineColor =
                { R = 235uy
                  G = 240uy
                  B = 230uy
                  A = 150uy }

            let line = { Width = 2f; Color = lineColor }
            let tokens = max 1 (int (pitchHeight / 60f))

            for index in 0..tokens do
                let band = pitchHeight / float32 tokens

                canvas.DrawRect(
                    { X = bounds.X
                      Y = bounds.Y + float32 index * band
                      Width = bounds.Width
                      Height = band },
                    Some(fill (if index % 2 = 0 then Palette.pitch else Palette.pitchStripe)),
                    None
                )

            let pitchRect =
                { X = bounds.X + inset
                  Y = bounds.Y + inset
                  Width = bounds.Width - inset * 2f
                  Height = bounds.Height - inset * 2f }

            canvas.DrawRect(pitchRect, None, Some line)

            canvas.DrawLine(
                { X = pitchRect.X
                  Y = pitchRect.Y + pitchRect.Height / 2f },
                { X = pitchRect.Right
                  Y = pitchRect.Y + pitchRect.Height / 2f },
                line
            )

            canvas.DrawPath(
                Path.Circle(
                    { X = pitchRect.X + pitchRect.Width / 2f
                      Y = pitchRect.Y + pitchRect.Height / 2f },
                    64f
                ),
                None,
                Some line
            )

            canvas.DrawPath(
                Path.Circle(
                    { X = pitchRect.X + pitchRect.Width / 2f
                      Y = pitchRect.Y + pitchRect.Height / 2f },
                    4f
                ),
                Some(fill lineColor),
                None
            )

            let box widthShare heightShare topAligned =
                let boxWidth = pitchRect.Width * widthShare
                let boxHeight = pitchRect.Height * heightShare

                { X = pitchRect.X + (pitchRect.Width - boxWidth) / 2f
                  Y =
                    if topAligned then
                        pitchRect.Y
                    else
                        pitchRect.Bottom - boxHeight
                  Width = boxWidth
                  Height = boxHeight }

            canvas.DrawRect(box 0.62f 0.16f true, None, Some line)
            canvas.DrawRect(box 0.62f 0.16f false, None, Some line)
            canvas.DrawRect(box 0.30f 0.06f true, None, Some line)
            canvas.DrawRect(box 0.30f 0.06f false, None, Some line)
            canvas.DrawRect(box 0.14f 0.02f true, None, Some line)
            canvas.DrawRect(box 0.14f 0.02f false, None, Some line)

            canvas.DrawPath(
                Path.Circle(
                    { X = pitchRect.X + pitchRect.Width / 2f
                      Y = pitchRect.Y + pitchRect.Height * 0.115f },
                    3.5f
                ),
                Some(fill lineColor),
                None
            )

            canvas.DrawPath(
                Path.Circle(
                    { X = pitchRect.X + pitchRect.Width / 2f
                      Y = pitchRect.Bottom - pitchRect.Height * 0.115f },
                    3.5f
                ),
                Some(fill lineColor),
                None
            )

            let numberStyle =
                { Palette.bodyBold 13f Palette.textMain with
                    FontFamily = Palette.displayFamily }

            let nameStyle = Palette.body 10f Palette.textMain

            for slot in lineup.Slots do
                let player = slot.PlayerId |> Option.bind gs.Players.TryFind

                let jersey =
                    player
                    |> Option.bind (fun player -> player.Look.ShirtNumber)
                    |> Option.defaultValue (slot.Index + 1)

                let name =
                    player |> Option.map (fun player -> player.Name) |> Option.defaultValue "—"

                let centerX = pitchRect.X + float32 slot.X * pitchRect.Width
                let centerY = pitchRect.Y + float32 slot.Y * pitchRect.Height

                canvas.DrawRectShadow(
                    { X = centerX - 16f
                      Y = centerY - 16f
                      Width = 32f
                      Height = 32f },
                    { OffsetX = 0f
                      OffsetY = 3f
                      Blur = 8f
                      Spread = 0f
                      Color = { R = 0uy; G = 0uy; B = 0uy; A = 120uy } },
                    None,
                    None
                )

                canvas.DrawPath(
                    Path.Circle({ X = centerX; Y = centerY }, 16f),
                    Some(fill Palette.bgMain),
                    Some { Width = 2f; Color = Palette.accent }
                )

                let numberText = string jersey
                let metrics = context.MeasureText(numberText, numberStyle)

                canvas.DrawText(
                    numberText,
                    { X = centerX - metrics.Width / 2f
                      Y = centerY - metrics.Height / 2f + metrics.Baseline },
                    numberStyle
                )

                let nameMetrics = context.MeasureText(name, nameStyle)

                canvas.DrawText(
                    name,
                    { X = centerX - nameMetrics.Width / 2f
                      Y = centerY + 16f + nameMetrics.Height + 2f },
                    nameStyle
                ))

    let private dial (lineup: Lineup) (instruction: Instruction) : Element =
        let value = instructionValue lineup instruction

        hstack
            [ widthFill; height 26f; align Align.Center ]
            [ label (Palette.body 12f Palette.textSub) (instructionLabel instruction) [ grow 1f ]
              hstack
                  [ gap 3f ]
                  [ for index in 1..5 ->
                        hstack
                            [ width 16f
                              height 6f
                              cornerRadius 999f
                              background (
                                  fill (
                                      if index <= value + 1 then
                                          Palette.accent
                                      else
                                          Palette.bgElevated
                                  )
                              ) ]
                            [] ] ]

    let private panel (gs: GameState) (lineup: Lineup) : Element =
        let readiness = Lineup.readiness gs

        let philosophy =
            match lineup.Philosophy with
            | Philosophy.Possession -> "Posesión"
            | Philosophy.Pressing -> "Presión alta"
            | Philosophy.Counter -> "Contragolpe"
            | Philosophy.Direct -> "Juego directo"
            | Philosophy.Fortress -> "Cerrojo"
            | Philosophy.Fluid -> "Juego fluido"

        card
            [ width 430f; padding 20f; gap 14f ]
            [ hstack
                  [ widthFill; align Align.Center ]
                  [ vstack
                        [ gap 2f; grow 1f ]
                        [ eyebrow "Formación" []
                          display 34f Palette.textMain (Formats.formationLabel lineup.Formation) [] ]
                    hstack
                        [ background (fill (Palette.accent.WithOpacity 0.16f))
                          border (stroke Palette.accent)
                          cornerRadius 999f
                          paddingHorizontal 12f
                          paddingVertical 6f ]
                        [ label
                              (Palette.bodyBold 11f Palette.accent)
                              (if readiness.IsReady then
                                   "ALINEACIÓN LISTA"
                               else
                                   "FALTA ARMARLA")
                              [] ] ]
              body 12.5f Palette.textMuted $"Filosofía: {philosophy}" []
              divider
              eyebrow "Instrucciones" []
              dial lineup Instruction.Mentality
              dial lineup Instruction.DefensiveLine
              dial lineup Instruction.PressingIntensity
              dial lineup Instruction.Width
              dial lineup Instruction.Tempo
              dial lineup Instruction.Directness
              divider
              hstack
                  [ widthFill; gap 12f ]
                  [ stat "Puestos" $"{readiness.SlotCount - readiness.EmptySlots}/11" Palette.success
                    stat
                        "Vacíos"
                        (string readiness.EmptySlots)
                        (if readiness.EmptySlots = 0 then
                             Palette.textMain
                         else
                             Palette.warning)
                    stat
                        "Duplicados"
                        (if readiness.HasDuplicates then "Sí" else "No")
                        (if readiness.HasDuplicates then
                             Palette.danger
                         else
                             Palette.textMain) ]
              if not readiness.UnavailableStarters.IsEmpty then
                  let names = String.concat ", " readiness.UnavailableStarters

                  body 12f Palette.warning $"No disponibles: {names}" [ textWrap true; width 380f ] ]

    let view (gs: GameState) : Element =
        let lineup =
            GameState.getLineup gs.UserClubId gs
            |> Option.defaultValue
                { Formation = F433
                  Philosophy = Philosophy.Possession
                  Instructions =
                    { Mentality = 2
                      DefensiveLine = 2
                      PressingIntensity = 2
                      Width = 2
                      Tempo = 2
                      Directness = 2
                      PressTriggerZone = 2
                      Marking = Marking.Zonal
                      Movement = Movement.Fixed }
                  Slots = FormationData.getFormation F433 }

        vstack
            [ gap 16f; padding 24f; paddingBottom 34f; widthFill ]
            [ hstack
                  [ widthFill; align Align.Center ]
                  [ vstack
                        [ gap 2f; flex 1f ]
                        [ display 32f Palette.textMain "TÁCTICA" []
                          body
                              12.5f
                              Palette.textMuted
                              "Tu once, tu plan y las instrucciones con las que sale el equipo."
                              [] ]
                    hstack
                        [ shrink 0f ]
                        [ primaryButton
                              "GUARDAR CAMBIOS"
                              [ height 34f
                                paddingHorizontal 14f
                                textStyle (Palette.bodyBold 11f Palette.onAccent) ] ] ]
              hstack [ gap 16f; align Align.Start ] [ pitch gs lineup 560f 760f; panel gs lineup ] ]
