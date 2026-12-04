namespace Fenix.Controls

open Fenix.Core
open Fenix.Dsl
open Fenix.Platform

/// An on/off switch. Colors come from the injected theme; the whole row
/// (track and label) is the click target. Space toggles it when focused.
module Toggle =
    let trackWidth = 36f
    let trackHeight = 20f

    let private labelStyle (theme: Theme) (element: Element) =
        element.TextStyle |> Option.defaultValue (toTextStyle theme.Text.Primary)

    let create (isOn: bool) (label: string) (props: Prop list) (onChanged: bool -> unit) : Element =
        let element =
            { Element.Default with
                Kind = Custom "toggle"
                Text = (if label = "" then None else Some label)
                Key = Some("toggle." + label) }

        let element = List.fold (fun e p -> p e) element props

        let enabled =
            match element.Extra.TryFind "controls.isEnabled" with
            | Some(:? bool as enabled) -> enabled
            | _ -> true

        let element =
            if element.Extra.ContainsKey ElementKeys.Cursor then
                element
            else
                { element with
                    Extra = element.Extra.Add(ElementKeys.Cursor, box (if enabled then Cursor.Hand else Cursor.Default)) }

        { element with
            OnClick =
                if enabled then
                    Some(fun () -> onChanged (not isOn))
                else
                    None }
        |> Drawing.withMeasure (fun theme measure element ->
            let labelWidth =
                match element.Text with
                | Some text -> theme.Metrics.SpacingMd + (measure text (labelStyle theme element)).Width
                | None -> 0f

            { Width = trackWidth + labelWidth
              Height = max trackHeight ((labelStyle theme element).Size * 1.4f) })
        |> Drawing.withPainter (fun context ->
            let theme = context.Theme
            let bounds = context.Bounds
            let canvas = context.Canvas
            let enabled = context.IsEnabled

            let track =
                { X = bounds.X
                  Y = bounds.Y + (bounds.Height - trackHeight) / 2f
                  Width = trackWidth
                  Height = trackHeight }

            let trackColor =
                if not enabled then theme.Interactive.DisabledBackground
                elif isOn && context.IsHovered then theme.Accent.Hover
                elif isOn then theme.Accent.Primary
                elif context.IsHovered then theme.Interactive.HoverBorder
                else theme.Border.Default

            let borderColor =
                if isOn && enabled then trackColor
                elif context.IsHovered then theme.Interactive.HoverBorder
                else theme.Border.Default

            canvas.DrawRoundedRect(
                track,
                trackHeight / 2f,
                Some { Color = trackColor },
                Some
                    { Width = theme.BorderWidth
                      Color = borderColor }
            )

            let knobSize = trackHeight - 6f

            let knobX =
                if isOn then
                    track.X + trackWidth - 3f - knobSize
                else
                    track.X + 3f

            let knobColor =
                if not enabled then theme.Interactive.DisabledForeground
                elif isOn then theme.Text.OnAccent.Color
                else theme.Text.Secondary.Color

            canvas.DrawRoundedRect(
                { X = knobX
                  Y = track.Y + 3f
                  Width = knobSize
                  Height = knobSize },
                knobSize / 2f,
                Some { Color = knobColor },
                None
            )

            if context.IsFocused then
                canvas.DrawRoundedRect(
                    { X = track.X - 2f
                      Y = track.Y - 2f
                      Width = trackWidth + 4f
                      Height = trackHeight + 4f },
                    trackHeight / 2f + 2f,
                    None,
                    Some
                        { Width = 2f
                          Color = theme.Accent.Primary }
                )

            match context.Element.Text with
            | Some text ->
                let style = labelStyle theme context.Element

                let style =
                    if enabled then
                        style
                    else
                        { style with
                            Color = theme.Interactive.DisabledForeground }

                let metrics = context.MeasureText(text, style)

                canvas.DrawText(
                    text,
                    { X = track.X + trackWidth + theme.Metrics.SpacingMd
                      Y = TextLayout.centeredBaseline bounds metrics },
                    style
                )
            | None -> ())
        |> Accessibility.focusable enabled
        |> Semantics.withDefaults
            { Semantics.Default with
                Role = Some Role.CheckBox
                Name = Some label
                Checked = Some isOn }
