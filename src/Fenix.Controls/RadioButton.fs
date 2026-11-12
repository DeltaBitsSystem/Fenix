namespace Fenix.Controls

open Fenix.Core
open Fenix.Render
open Fenix.Layout
open Fenix.Dsl
open Fenix.Platform

module RadioButton =


    let private isEnabled (element: Element) =
        match element.Extra.TryFind "controls.isEnabled" with
        | Some(:? bool as enabled) -> enabled
        | _ -> true

    let private flag key (element: Element) =
        match element.Extra.TryFind key with
        | Some(:? bool as value) -> value
        | _ -> false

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
        let enabled = isEnabled elem

        let extra =
            let stateful = elem.Extra.Add(Keys.isChecked, box isSelected)

            if stateful.ContainsKey ElementKeys.Cursor then
                stateful
            else
                stateful.Add(ElementKeys.Cursor, box (if enabled then Cursor.Hand else Cursor.Default))

        let renderCallback
            (canvas: ICanvas)
            (element: Element)
            (result: LayoutResult)
            (mt: string -> TextStyle -> TextMetrics)
            =
            let enabled = isEnabled element
            let hovered = enabled && flag ElementKeys.IsHovered element
            let pressed = enabled && flag ElementKeys.IsPressed element
            let ts = element.TextStyle |> Option.defaultValue (toTextStyle theme.Text.Primary)
            let circleR = theme.Metrics.RadioSize / 2f
            let inset = theme.Metrics.SpacingSm
            let gap = theme.Metrics.SpacingMd
            let circleX = result.Rect.X + inset + circleR
            let circleY = result.Rect.Y + result.Rect.Height / 2f

            let borderColor =
                if not enabled then theme.Interactive.DisabledForeground
                elif pressed then theme.Interactive.PressedBorder
                elif hovered then theme.Interactive.HoverBorder
                elif isSelected then theme.Accent.Primary
                else theme.Border.Default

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
                let dotColor =
                    if not enabled then theme.Interactive.DisabledForeground
                    elif pressed then theme.Interactive.PressedBorder
                    elif hovered then theme.Accent.Hover
                    else theme.Accent.Primary

                let dotSize = circleR

                canvas.DrawRoundedRect(
                    { X = circleX - dotSize / 2f
                      Y = circleY - dotSize / 2f
                      Width = dotSize
                      Height = dotSize },
                    dotSize / 2f,
                    Some { Color = dotColor },
                    None
                )

            let labelStyle =
                if enabled then
                    ts
                else
                    { ts with
                        Color = theme.Interactive.DisabledForeground }

            let textSize = mt label labelStyle

            canvas.DrawText(
                label,
                { X = circleX + circleR + gap
                  Y = TextLayout.centeredBaseline result.Rect textSize },
                labelStyle
            )

        { elem with
            Extra = extra
            Theme = Some theme
            RenderCallback = Some renderCallback
            OnClick =
                if enabled then
                    Some(fun () -> onChanged (not isSelected))
                else
                    None }
        |> Accessibility.focusable enabled
        |> Semantics.withDefaults
            { Semantics.Default with
                Role = Some Role.RadioButton
                Name = Some label
                Checked = Some isSelected }
