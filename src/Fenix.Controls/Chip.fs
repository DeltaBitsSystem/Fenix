namespace Fenix.Controls

open Fenix.Core
open Fenix.Dsl

/// A small pill for a short label. It sizes to its content, centres the text vertically,
/// and leaves casing to the caller: pass the label exactly as it should read.
module Chip =
    let private createWith
        (role: string)
        (background: Theme -> Color)
        (border: Theme -> Color option)
        (foreground: Theme -> Color)
        (label: string)
        (props: Prop list)
        : Element =
        let styleOf (theme: Theme) (element: Element) =
            element.TextStyle |> Option.defaultValue (toTextStyle theme.Text.Primary)

        Drawing.create props (fun context ->
            let theme = context.Theme
            let bounds = context.Bounds
            let style = styleOf theme context.Element
            let metrics = context.MeasureText(label, style)
            let radius = bounds.Height / 2f

            context.Canvas.DrawRoundedRect(
                bounds,
                radius,
                Some { Color = background theme },
                border theme
                |> Option.map (fun color ->
                    { Width = theme.BorderWidth
                      Color = color })
            )

            let textStyle =
                if context.IsEnabled then
                    { style with Color = foreground theme }
                else
                    { style with
                        Color = theme.Interactive.DisabledForeground }

            context.Canvas.DrawText(
                label,
                { X = bounds.X + (bounds.Width - metrics.Width) / 2f
                  Y = TextLayout.centeredBaseline bounds metrics },
                textStyle
            ))
        |> Drawing.withMeasure (fun theme measure element ->
            let style = styleOf theme element
            let metrics = measure label style
            let padding = theme.Metrics.SpacingMd

            { Width = metrics.Width + padding * 2f
              Height = metrics.Height + theme.Metrics.SpacingSm * 2f })
        |> Semantics.withDefaults
            { Semantics.Default with
                Role = Some(Role.Custom role)
                Name = Some label }

    /// A neutral chip on a raised surface with a border.
    let create (label: string) (props: Prop list) : Element =
        createWith
            "chip"
            (fun theme -> theme.SurfaceRaised)
            (fun theme -> Some theme.Border.Default)
            (fun theme -> theme.Text.Primary.Color)
            label
            props

/// A compact pill in a colour: soft (tinted fill and border) or solid. Text is upper case when
/// the caller passes it so; the badge does not change casing.
module Badge =
    let private pill
        (role: string)
        (fill: Theme -> Color)
        (stroke: Theme -> Color option)
        (ink: Theme -> Color)
        label
        props
        =
        let styleOf (theme: Theme) (element: Element) =
            element.TextStyle
            |> Option.defaultValue
                { toTextStyle theme.Typography.Overline with
                    Size = 10.5f }

        Drawing.create props (fun context ->
            let theme = context.Theme
            let bounds = context.Bounds
            let style = styleOf theme context.Element
            let metrics = context.MeasureText(label, style)

            context.Canvas.DrawRoundedRect(
                bounds,
                bounds.Height / 2f,
                Some { Color = fill theme },
                stroke theme
                |> Option.map (fun color ->
                    { Width = theme.BorderWidth
                      Color = color })
            )

            context.Canvas.DrawText(
                label,
                { X = bounds.X + (bounds.Width - metrics.Width) / 2f
                  Y = TextLayout.centeredBaseline bounds metrics },
                { style with Color = ink theme }
            ))
        |> Drawing.withMeasure (fun theme measure element ->
            let style = styleOf theme element
            let metrics = measure label style

            { Width = metrics.Width + 22f
              Height = metrics.Height + 10f })
        |> Semantics.withDefaults
            { Semantics.Default with
                Role = Some(Role.Custom role)
                Name = Some label }

    /// Tinted fill and border in an arbitrary colour, such as a club or category colour.
    let color (value: Color) (label: string) (props: Prop list) : Element =
        pill "badge" (fun _ -> value.WithOpacity 0.16f) (fun _ -> Some value) (fun _ -> value) label props

    /// Tinted fill and border in a semantic tone.
    let create (tone: Tone) (label: string) (props: Prop list) : Element =
        let colorOf theme = Tone.color theme tone

        pill
            "badge"
            (fun theme -> (colorOf theme).WithOpacity 0.16f)
            (fun theme -> Some(colorOf theme))
            colorOf
            label
            props

    /// Filled with the tone; text in the accent's foreground.
    let solid (tone: Tone) (label: string) (props: Prop list) : Element =
        pill
            "badge"
            (fun theme -> Tone.color theme tone)
            (fun _ -> None)
            (fun theme -> theme.Text.OnAccent.Color)
            label
            props

    /// A count on the highlight colour, for unread items on a navigation entry.
    let count (value: int) (props: Prop list) : Element =
        solid Tone.Highlight (string value) props
