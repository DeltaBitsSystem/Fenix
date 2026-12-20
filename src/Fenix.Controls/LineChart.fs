namespace Fenix.Controls

open System
open Fenix.Core
open Fenix.Dsl

/// One line of a chart: its values in x order, `None` where there is no value (the line breaks there), and its
/// colour; an unset colour takes the theme's accent.
type ChartSeries =
    { Name: string
      Values: float option list
      Color: Color option }

/// How a line chart reads its scale. `Invert` puts the smallest value at the top, for ranks where 1 is best. Unset
/// bounds follow the data. `Labels` name the x positions; a label is skipped when its neighbour would overlap it.
type LineChartStyle =
    { Invert: bool
      Minimum: float option
      Maximum: float option
      LineWidth: float32
      PointRadius: float32
      GridLines: int
      Labels: string list
      FormatValue: float -> string }

    static member Default =
        { Invert = false
          Minimum = None
          Maximum = None
          LineWidth = 2f
          PointRadius = 3f
          GridLines = 3
          Labels = []
          FormatValue = fun value -> value.ToString("0.##", Globalization.CultureInfo.InvariantCulture) }

/// A line chart of one or more series over shared x positions, with its value scale on the left and its labels below.
module LineChart =

    /// The value range the chart draws: the style's bounds, else the data's, widened when every value is equal.
    let range (style: LineChartStyle) (series: ChartSeries list) : float * float =
        let values = series |> List.collect (fun s -> List.choose id s.Values)

        let low =
            style.Minimum
            |> Option.defaultWith (fun () -> if values.IsEmpty then 0.0 else List.min values)

        let high =
            style.Maximum
            |> Option.defaultWith (fun () -> if values.IsEmpty then 1.0 else List.max values)

        if high - low < 1e-9 then
            low - 1.0, high + 1.0
        else
            low, high

    /// The y of `value` in a plot spanning `top` to `bottom`.
    let yOf (style: LineChartStyle) (low: float, high: float) (top: float32) (bottom: float32) (value: float) =
        let t = float32 ((Math.Clamp(value, low, high) - low) / (high - low))
        let t = if style.Invert then t else 1f - t
        top + t * (bottom - top)

    let createWith (style: LineChartStyle) (series: ChartSeries list) (props: Prop list) : Element =
        let points =
            series
            |> List.map (fun s -> s.Values.Length)
            |> List.fold max style.Labels.Length

        Drawing.create ([ Props.height 160f ] @ props) (fun context ->
            let theme = context.Theme
            let bounds = context.Bounds
            let canvas = context.Canvas
            let text = toTextStyle theme.Text.Secondary
            let textStyle = { text with Size = text.Size * 0.85f }
            let low, high = range style series

            let scaleLabels =
                [ 0 .. max 1 style.GridLines ]
                |> List.map (fun i -> low + (high - low) * float i / float (max 1 style.GridLines))

            let labelWidth =
                scaleLabels
                |> List.map (fun v -> context.MeasureText(style.FormatValue v, textStyle).Width)
                |> List.fold max 0f

            let lineHeight = context.MeasureText("0", textStyle).Height
            let spacing = theme.Metrics.SpacingSm
            let left = bounds.X + labelWidth + spacing
            let right = bounds.X + bounds.Width - style.PointRadius
            let top = bounds.Y + lineHeight / 2f + style.PointRadius
            let labelBand = if style.Labels.IsEmpty then 0f else lineHeight + spacing
            let bottom = bounds.Y + bounds.Height - labelBand - style.PointRadius

            let xOf (index: int) =
                if points <= 1 then
                    (left + right) / 2f
                else
                    left + float32 index * (right - left) / float32 (points - 1)

            let grid =
                { Width = 1f
                  Color = theme.Border.Default }

            for value in scaleLabels do
                let y = yOf style (low, high) top bottom value
                canvas.DrawLine({ X = left; Y = y }, { X = right; Y = y }, grid)
                let label = style.FormatValue value
                let width = context.MeasureText(label, textStyle).Width

                canvas.DrawText(
                    label,
                    { X = left - spacing - width
                      Y = y + lineHeight / 3f },
                    textStyle
                )

            let mutable lastLabelEnd = Single.NegativeInfinity

            style.Labels
            |> List.iteri (fun index label ->
                let width = context.MeasureText(label, textStyle).Width
                let x = xOf index - width / 2f

                if x >= lastLabelEnd + spacing then
                    canvas.DrawText(label, { X = x; Y = bounds.Y + bounds.Height }, textStyle)
                    lastLabelEnd <- x + width)

            for s in series do
                let color = s.Color |> Option.defaultValue theme.Accent.Primary

                let stroke =
                    { Width = style.LineWidth
                      Color = color }

                let placed =
                    s.Values
                    |> List.mapi (fun index value ->
                        value
                        |> Option.map (fun v ->
                            { X = xOf index
                              Y = yOf style (low, high) top bottom v }))

                placed
                |> List.pairwise
                |> List.iter (fun pair ->
                    match pair with
                    | Some a, Some b -> canvas.DrawLine(a, b, stroke)
                    | _ -> ())

                if style.PointRadius > 0f then
                    for point in List.choose id placed do
                        canvas.DrawRoundedRect(
                            { X = point.X - style.PointRadius
                              Y = point.Y - style.PointRadius
                              Width = style.PointRadius * 2f
                              Height = style.PointRadius * 2f },
                            style.PointRadius,
                            Some { Color = color },
                            None
                        ))
        |> Semantics.withDefaults
            { Semantics.Default with
                Role = Some(Role.Custom "chart")
                Name = Some(series |> List.map _.Name |> String.concat ", ") }

    /// One series of values with no labels, in the theme's accent.
    let create (name: string) (values: float list) (props: Prop list) : Element =
        createWith
            LineChartStyle.Default
            [ { Name = name
                Values = values |> List.map Some
                Color = None } ]
            props
