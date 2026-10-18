namespace Fenix.Controls

open Fenix.Core
open Fenix.Render
open Fenix.Layout
open Fenix.Dsl

module RadioButton =


    let create
        (theme: ExtendedTheme)
        (isSelected: bool)
        (label: string)
        (props: Prop list)
        (onChanged: bool -> unit)
        : Element =
        let elem =
            { Element.Default with
                Kind = RadioButton
                Text = Some label
                Key = Some("rb." + label) }

        let elem = List.fold (fun e p -> p e) elem props
        let extra = elem.Extra.Add(Keys.isChecked, box isSelected)

        let renderCallback
            (canvas: ICanvas)
            (element: Element)
            (result: LayoutResult)
            (mt: string -> TextStyle -> TextMetrics)
            =
            let ts = element.TextStyle |> Option.defaultValue (toTextStyle theme.Text.Primary)
            let circleR = 8f
            let circleX = result.Rect.X + 4f + circleR
            let circleY = result.Rect.Y + result.Rect.Height / 2f

            let borderColor =
                if isSelected then
                    theme.Accent.Primary
                else
                    theme.Border.Default

            canvas.DrawRoundedRect(
                { X = circleX - circleR
                  Y = circleY - circleR
                  Width = circleR * 2f
                  Height = circleR * 2f },
                circleR,
                None,
                Some { Width = 2f; Color = borderColor }
            )

            if isSelected then
                canvas.DrawRoundedRect(
                    { X = circleX - 4f
                      Y = circleY - 4f
                      Width = 8f
                      Height = 8f },
                    4f,
                    Some { Color = theme.Accent.Primary },
                    None
                )

            let textSize = mt label ts

            canvas.DrawText(
                label,
                { X = circleX + circleR + 8f
                  Y = TextLayout.centeredBaseline result.Rect textSize },
                ts
            )

        { elem with
            Extra = extra
            Theme = Some theme
            RenderCallback = Some renderCallback
            OnClick = Some(fun () -> onChanged (not isSelected)) }
