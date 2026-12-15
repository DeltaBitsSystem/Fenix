namespace Fenix.Controls

open System
open Fenix.Core
open Fenix.Dsl

/// Colours and segmentation of a progress bar; unset colours use the theme (accent fill,
/// default border track). `Segments` above zero draws discrete segments instead of a
/// continuous fill. `Target` is a fraction of the full scale (0 to 1) drawn as a marker.
type ProgressBarStyle =
    { Segments: int
      SegmentGap: float32
      Fill: Color option
      Track: Color option
      Target: float32 option }

    static member Default =
        { Segments = 0
          SegmentGap = 3f
          Fill = None
          Track = None
          Target = None }

/// A horizontal progress bar. `value` and `maximum` are in the caller's units; the bar
/// shows their ratio and reports it through semantics. Values outside the range clamp.
module ProgressBar =
    let fraction (value: float32) (maximum: float32) =
        if Single.IsNaN value || Single.IsNaN maximum || maximum <= 0f then
            0f
        else
            Math.Clamp(value / maximum, 0f, 1f)

    let createWith (style: ProgressBarStyle) (value: float32) (maximum: float32) (props: Prop list) : Element =
        let ratio = fraction value maximum

        Drawing.create ([ Props.height 14f ] @ props) (fun context ->
            let theme = context.Theme
            let bounds = context.Bounds
            let canvas = context.Canvas
            let trackColor = style.Track |> Option.defaultValue theme.Border.Default
            let fillColor = style.Fill |> Option.defaultValue theme.Accent.Primary
            let radius = min 7f (bounds.Height / 2f)

            canvas.DrawRoundedRect(bounds, radius, Some { Color = trackColor }, None)

            if style.Segments > 0 then
                let count = style.Segments
                let gap = style.SegmentGap

                let segmentWidth =
                    (bounds.Width - gap * float32 (count - 1)) / float32 count |> max 1f

                let lit = int (MathF.Round(ratio * float32 count))

                for index in 0 .. count - 1 do
                    if index < lit then
                        canvas.DrawRoundedRect(
                            { X = bounds.X + float32 index * (segmentWidth + gap)
                              Y = bounds.Y
                              Width = segmentWidth
                              Height = bounds.Height },
                            min radius (segmentWidth / 2f),
                            Some { Color = fillColor },
                            None
                        )
            elif ratio > 0f then
                canvas.DrawRoundedRect(
                    { bounds with
                        Width = bounds.Width * ratio },
                    radius,
                    Some { Color = fillColor },
                    None
                )

            style.Target
            |> Option.iter (fun target ->
                let target = Math.Clamp(target, 0f, 1f)
                let x = bounds.X + bounds.Width * target

                canvas.DrawLine(
                    { X = x; Y = bounds.Y - 2f },
                    { X = x
                      Y = bounds.Y + bounds.Height + 2f },
                    { Width = 2f
                      Color = theme.Text.Primary.Color }
                )))
        |> Semantics.withDefaults
            { Semantics.Default with
                Role = Some(Role.Custom "progressbar")
                Value = Some(sprintf "%.0f%%" (ratio * 100f))
                Range =
                    Some
                        { Minimum = 0f
                          Maximum = maximum
                          Current = if maximum > 0f then Math.Clamp(value, 0f, maximum) else 0f } }

    let create (value: float32) (maximum: float32) (props: Prop list) : Element =
        createWith ProgressBarStyle.Default value maximum props

/// A meter: a progress bar with a target marker at `target` (a fraction of the scale).
module Meter =
    let create (value: float32) (maximum: float32) (target: float32 option) (props: Prop list) : Element =
        ProgressBar.createWith
            { ProgressBarStyle.Default with
                Target = target }
            value
            maximum
            props

    let createWith (style: ProgressBarStyle) (value: float32) (maximum: float32) (props: Prop list) : Element =
        ProgressBar.createWith style value maximum props
