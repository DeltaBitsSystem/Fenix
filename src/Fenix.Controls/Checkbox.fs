namespace Fenix.Controls

open Fenix.Core
open Fenix.Render
open Fenix.Layout
open Fenix.Dsl

module Checkbox =


    let create
        (theme: ExtendedTheme)
        (isChecked: bool)
        (label: string)
        (props: Prop list)
        (onChanged: bool -> unit)
        : Element =
        let elem =
            { Element.Default with
                Kind = Checkbox
                Text = Some label
                Key = Some("cb." + label) }

        let elem = List.fold (fun e p -> p e) elem props
        let extra = elem.Extra.Add(Keys.isChecked, box isChecked)

        let renderCallback
            (canvas: ICanvas)
            (element: Element)
            (result: LayoutResult)
            (mt: string -> TextStyle -> TextMetrics)
            =
            let ts = element.TextStyle |> Option.defaultValue (toTextStyle theme.Text.Primary)
            let boxSize = 16f
            let boxY = result.Rect.Y + (result.Rect.Height - boxSize) / 2f

            let boxRect =
                { X = result.Rect.X + 4f
                  Y = boxY
                  Width = boxSize
                  Height = boxSize }

            let bgColor =
                if isChecked then
                    { Color = theme.Accent.Primary }
                else
                    { Color = theme.SurfaceRaised }

            canvas.DrawRoundedRect(
                boxRect,
                theme.CornerRadius,
                Some bgColor,
                Some
                    { Width = theme.BorderWidth
                      Color = theme.Border.Default }
            )

            if isChecked then
                let ts2 =
                    { ts with
                        Size = 12f
                        Bold = true
                        Color = theme.Text.OnAccent.Color }

                let checkMetrics = mt "x" ts2

                canvas.DrawText(
                    "x",
                    { X = boxRect.X + 3f
                      Y = TextLayout.centeredBaseline boxRect checkMetrics },
                    ts2
                )

            let textSize = mt label ts

            canvas.DrawText(
                label,
                { X = boxRect.X + boxSize + 8f
                  Y = TextLayout.centeredBaseline result.Rect textSize },
                ts
            )

        { elem with
            Extra = extra
            Theme = Some theme
            RenderCallback = Some renderCallback
            OnClick = Some(fun () -> let cur = isChecked in onChanged (not cur)) }
