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

/// A compact accent badge; same sizing as `Chip`, filled with the theme accent.
module Badge =
    let create (label: string) (props: Prop list) : Element =
        let styleOf (theme: Theme) (element: Element) =
            element.TextStyle |> Option.defaultValue (toTextStyle theme.Text.Primary)

        Drawing.create props (fun context ->
            let theme = context.Theme
            let bounds = context.Bounds
            let style = styleOf theme context.Element
            let metrics = context.MeasureText(label, style)

            context.Canvas.DrawRoundedRect(bounds, bounds.Height / 2f, Some { Color = theme.Accent.Primary }, None)

            context.Canvas.DrawText(
                label,
                { X = bounds.X + (bounds.Width - metrics.Width) / 2f
                  Y = TextLayout.centeredBaseline bounds metrics },
                { style with
                    Color = theme.Text.OnAccent.Color }
            ))
        |> Drawing.withMeasure (fun theme measure element ->
            let style = styleOf theme element
            let metrics = measure label style
            let padding = theme.Metrics.SpacingMd

            { Width = metrics.Width + padding * 2f
              Height = metrics.Height + theme.Metrics.SpacingSm * 2f })
        |> Semantics.withDefaults
            { Semantics.Default with
                Role = Some(Role.Custom "badge")
                Name = Some label }
