namespace Fenix.Controls

open System
open Fenix.Core
open Fenix.Dsl

/// Colors and segmentation of a level meter; unset colors use the theme's
/// Success, Warning and Danger, and unlit segments use the default border. Zones are fractions of the full
/// scale: below `WarnAt` uses `Normal`, below `DangerAt` uses `Warn`.
type LevelMeterStyle =
    { Segments: int
      SegmentGap: float32
      WarnAt: float32
      DangerAt: float32
      Normal: Color option
      Warn: Color option
      Danger: Color option
      Unlit: Color option }

    static member Default =
        { Segments = 24
          SegmentGap = 3f
          WarnAt = 0.7f
          DangerAt = 0.9f
          Normal = None
          Warn = None
          Danger = None
          Unlit = None }

/// A segmented horizontal level meter (audio levels, progress in steps).
/// `level` and `peak` are fractions from 0 to 1; values outside are clamped.
module LevelMeter =
    /// Maps decibels (-60..0 by default) to the 0..1 scale the meter draws.
    let fromDecibels (floorDb: float32) (db: float32) =
        if Single.IsNaN db || db <= floorDb then 0f
        elif db >= 0f then 1f
        else (db - floorDb) / -floorDb

    let createWith (style: LevelMeterStyle) (level: float32) (peak: float32 option) (props: Prop list) : Element =
        let clamp value =
            if Single.IsNaN value then 0f else Math.Clamp(value, 0f, 1f)

        let level = clamp level
        let peak = peak |> Option.map clamp

        Drawing.create ([ Props.height 14f ] @ props) (fun context ->
            let theme = context.Theme
            let bounds = context.Bounds
            let count = max 1 style.Segments
            let gap = style.SegmentGap

            let segmentWidth =
                (bounds.Width - gap * float32 (count - 1)) / float32 count |> max 1f

            let lit = int (MathF.Round(level * float32 count))

            let peakIndex =
                peak |> Option.map (fun p -> min (count - 1) (int (p * float32 count)))

            let radius = min 2f (segmentWidth / 2f)

            for index in 0 .. count - 1 do
                let position = (float32 index + 0.5f) / float32 count

                let zone =
                    if position >= style.DangerAt then
                        style.Danger |> Option.defaultValue theme.Danger
                    elif position >= style.WarnAt then
                        style.Warn |> Option.defaultValue theme.Warning
                    else
                        style.Normal |> Option.defaultValue theme.Success

                let isLit = index < lit || peakIndex = Some index

                let color =
                    if isLit then
                        zone
                    else
                        style.Unlit |> Option.defaultValue theme.Border.Default

                context.Canvas.DrawRoundedRect(
                    { X = bounds.X + float32 index * (segmentWidth + gap)
                      Y = bounds.Y
                      Width = segmentWidth
                      Height = bounds.Height },
                    radius,
                    Some { Color = color },
                    None
                ))
        |> Semantics.withDefaults
            { Semantics.Default with
                Role = Some Role.Slider
                Value = Some(sprintf "%.0f%%" (level * 100f))
                Range =
                    Some
                        { Minimum = 0f
                          Maximum = 1f
                          Current = level } }

    let create (level: float32) (props: Prop list) =
        createWith LevelMeterStyle.Default level None props
