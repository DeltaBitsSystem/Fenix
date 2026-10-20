namespace Fenix.Controls

open Fenix.Core
open Fenix.Render
open Fenix.Layout
open Fenix.Dsl

module Slider =
    let create
        (theme: ExtendedTheme)
        (value: float32)
        (minVal: float32)
        (maxVal: float32)
        (props: Prop list)
        (onChanged: float32 -> unit)
        : Element =
        let elem =
            { Element.Default with
                Kind = Slider
                Key = Some("slider." + string value) }

        let elem = List.fold (fun e p -> p e) elem props
        let extra = elem.Extra.Add(Keys.sliderValue, box value)

        let renderCallback
            (canvas: ICanvas)
            (element: Element)
            (result: LayoutResult)
            (_mt: string -> TextStyle -> TextMetrics)
            =
            let trackHeight = 4f
            let trackY = result.Rect.Y + (result.Rect.Height - trackHeight) / 2f

            let trackRect =
                { X = result.Rect.X
                  Y = trackY
                  Width = result.Rect.Width
                  Height = trackHeight }

            canvas.DrawRoundedRect(trackRect, 2f, Some { Color = theme.Slider.Track }, None)

            let normalized =
                if maxVal > minVal then
                    (value - minVal) / (maxVal - minVal)
                else
                    0f

            let filledWidth = result.Rect.Width * normalized

            let filledRect =
                { X = result.Rect.X
                  Y = trackY
                  Width = filledWidth
                  Height = trackHeight }

            canvas.DrawRoundedRect(filledRect, 2f, Some { Color = theme.Slider.Fill }, None)
            let thumbR = 8f
            let thumbX = result.Rect.X + filledWidth
            let thumbY = trackY + trackHeight / 2f

            canvas.DrawRoundedRect(
                { X = thumbX - thumbR
                  Y = thumbY - thumbR
                  Width = thumbR * 2f
                  Height = thumbR * 2f },
                thumbR,
                Some { Color = theme.Slider.Thumb },
                None
            )

        { elem with
            Extra = extra
            Theme = Some theme
            RenderCallback = Some renderCallback
            OnClick = Some(fun () -> ()) }
