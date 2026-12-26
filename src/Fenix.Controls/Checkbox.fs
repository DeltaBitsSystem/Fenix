namespace Fenix.Controls

open Fenix.Core
open Fenix.Render
open Fenix.Layout
open Fenix.Dsl
open Fenix.Platform

module Checkbox =


    let private isEnabled (element: Element) =
        match element.Extra.TryFind "controls.isEnabled" with
        | Some(:? bool as enabled) -> enabled
        | _ -> true

    let private flag key (element: Element) =
        match element.Extra.TryFind key with
        | Some(:? bool as value) -> value
        | _ -> false

    let create (isChecked: bool) (label: string) (props: Prop list) (onChanged: bool -> unit) : Element =
        let elem =
            { Element.Default with
                Kind = Checkbox
                Text = Some label }

        let elem = List.fold (fun e p -> p e) elem props
        let enabled = isEnabled elem

        let extra =
            let stateful = elem.Extra.Add(Keys.isChecked, box isChecked)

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
            let theme = element.Theme |> Option.defaultValue Theme.Default
            let enabled = isEnabled element
            let hovered = enabled && flag ElementKeys.IsHovered element
            let pressed = enabled && flag ElementKeys.IsPressed element
            let ts = element.TextStyle |> Option.defaultValue (toTextStyle theme.Text.Primary)
            let boxSize = theme.Metrics.CheckboxSize
            let gap = theme.Metrics.SpacingMd
            let inset = theme.Metrics.SpacingSm
            let boxY = result.Rect.Y + (result.Rect.Height - boxSize) / 2f

            let boxRect =
                { X = result.Rect.X + inset
                  Y = boxY
                  Width = boxSize
                  Height = boxSize }

            let bgColor =
                if not enabled then
                    { Color = theme.Interactive.DisabledBackground }
                elif isChecked then
                    if pressed then { Color = theme.Interactive.PressedBorder }
                    elif hovered then { Color = theme.Accent.Hover }
                    else { Color = theme.Accent.Primary }
                elif pressed then
                    { Color = theme.Interactive.PressedBackground }
                elif hovered then
                    { Color = theme.Interactive.HoverBackground }
                else
                    { Color = theme.SurfaceRaised }

            let borderColor =
                if not enabled then theme.Interactive.DisabledForeground
                elif pressed then theme.Interactive.PressedBorder
                elif hovered then theme.Interactive.HoverBorder
                elif isChecked then theme.Accent.Primary
                else theme.Border.Strong

            canvas.DrawRoundedRect(
                boxRect,
                theme.CornerRadius,
                Some bgColor,
                Some
                    { Width = theme.BorderWidth
                      Color = borderColor }
            )

            let labelStyle =
                if enabled then
                    ts
                else
                    { ts with
                        Color = theme.Interactive.DisabledForeground }

            if isChecked then
                let color =
                    if enabled then
                        theme.Text.OnAccent.Color
                    else
                        theme.Interactive.DisabledForeground

                let at x y : Point =
                    { X = boxRect.X + boxSize * x
                      Y = boxRect.Y + boxSize * y }

                let mark = PathBuilder()
                mark.MoveTo(at 0.24f 0.52f)
                mark.LineTo(at 0.43f 0.70f)
                mark.LineTo(at 0.77f 0.32f)

                canvas.DrawPath(
                    mark.Build(),
                    None,
                    Some
                        { Width = max 1.5f (boxSize * 0.11f)
                          Color = color }
                )

            let textSize = mt label labelStyle

            canvas.DrawText(
                label,
                { X = boxRect.X + boxSize + gap
                  Y = TextLayout.centeredBaseline result.Rect textSize },
                labelStyle
            )

        { elem with
            Extra = extra
            RenderCallback = Some renderCallback
            OnClick =
                if enabled then
                    Some(fun () -> onChanged (not isChecked))
                else
                    None }
        |> Accessibility.focusable enabled
        |> Semantics.withDefaults
            { Semantics.Default with
                Role = Some Role.CheckBox
                Name = Some label
                Checked = Some isChecked }
