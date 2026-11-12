namespace Fenix.Controls

open Fenix.Core
open Fenix.Render
open Fenix.Layout
open Fenix.Dsl
open Fenix.Platform

module Slider =
    let clampValue (minVal: float32) (maxVal: float32) (value: float32) =
        let low = min minVal maxVal
        let high = max minVal maxVal
        max low (min high value)

    let normalizeValue (minVal: float32) (maxVal: float32) (value: float32) =
        if maxVal > minVal then
            (clampValue minVal maxVal value - minVal) / (maxVal - minVal)
        else
            0f

    let valueAtX (trackX: float32) (trackWidth: float32) (minVal: float32) (maxVal: float32) (x: float32) =
        if trackWidth <= 0f || maxVal <= minVal then
            minVal
        else
            let ratio = max 0f (min 1f ((x - trackX) / trackWidth))
            clampValue minVal maxVal (minVal + ratio * (maxVal - minVal))

    let xAtValue (trackX: float32) (trackWidth: float32) (minVal: float32) (maxVal: float32) (value: float32) =
        trackX + trackWidth * normalizeValue minVal maxVal value

    let keyboardStep (minVal: float32) (maxVal: float32) =
        if maxVal > minVal then (maxVal - minVal) / 100f else 0f

    let valueForKey (minVal: float32) (maxVal: float32) (value: float32) (key: Key) =
        let step = keyboardStep minVal maxVal

        match key with
        | ArrowLeft
        | ArrowDown -> Some(clampValue minVal maxVal (value - step))
        | ArrowRight
        | ArrowUp -> Some(clampValue minVal maxVal (value + step))
        | Home -> Some(clampValue minVal maxVal minVal)
        | End -> Some(clampValue minVal maxVal maxVal)
        | _ -> None

    let private isEnabled (element: Element) =
        match element.Extra.TryFind "controls.isEnabled" with
        | Some(:? bool as enabled) -> enabled
        | _ -> true

    let private flag key (element: Element) =
        match element.Extra.TryFind key with
        | Some(:? bool as value) -> value
        | _ -> false

    let private dimensionOr (fallback: float32) (dimension: Dim option) =
        match dimension with
        | Some(Dim.Px value) when value > 0f -> value
        | _ -> fallback

    let private defaultRect (element: Element) =
        { X = 0f
          Y = 0f
          Width = dimensionOr 100f element.Style.Width
          Height = dimensionOr 20f element.Style.Height }

    let create
        (theme: ExtendedTheme)
        (value: float32)
        (minVal: float32)
        (maxVal: float32)
        (props: Prop list)
        (onChanged: float32 -> unit)
        : Element =
        let initialValue = clampValue minVal maxVal value
        let mutable currentValue = initialValue
        let mutable renderedRect: Rect option = None

        let elem =
            { Element.Default with
                Kind = Slider
                Key = Some "slider" }

        let elem = List.fold (fun e p -> p e) elem props

        let extra =
            let stateful = elem.Extra.Add(Keys.sliderValue, box initialValue)

            if stateful.ContainsKey ElementKeys.Cursor then
                stateful
            else
                stateful.Add(ElementKeys.Cursor, box (if isEnabled elem then Cursor.Hand else Cursor.Default))

        let emit (next: float32) =
            if next <> currentValue then
                currentValue <- next
                onChanged next
                elem.OnValueChanged |> Option.iter (fun handler -> handler next)

        let bounds () =
            renderedRect |> Option.defaultValue (defaultRect elem)

        let setValueFromX (x: float32) =
            let rect = bounds ()
            valueAtX rect.X rect.Width minVal maxVal x |> emit

        let renderCallback
            (canvas: ICanvas)
            (element: Element)
            (result: LayoutResult)
            (_mt: string -> TextStyle -> TextMetrics)
            =
            renderedRect <- Some result.Rect
            let enabled = isEnabled element
            let hovered = enabled && flag ElementKeys.IsHovered element
            let pressed = enabled && flag ElementKeys.IsPressed element
            let trackHeight = theme.Slider.Height
            let trackRadius = trackHeight / 2f
            let trackY = result.Rect.Y + (result.Rect.Height - trackHeight) / 2f

            let trackRect =
                { X = result.Rect.X
                  Y = trackY
                  Width = result.Rect.Width
                  Height = trackHeight }

            let trackColor =
                if not enabled then theme.Slider.DisabledTrack
                elif pressed then theme.Interactive.PressedBackground
                elif hovered then theme.Interactive.HoverBackground
                else theme.Slider.Track

            canvas.DrawRoundedRect(trackRect, trackRadius, Some { Color = trackColor }, None)

            let normalized = normalizeValue minVal maxVal currentValue
            let filledWidth = result.Rect.Width * normalized

            let filledRect =
                { X = result.Rect.X
                  Y = trackY
                  Width = filledWidth
                  Height = trackHeight }

            let fillColor =
                if not enabled then theme.Slider.DisabledFill
                elif pressed then theme.Accent.Hover
                elif hovered then theme.Accent.Hover
                else theme.Slider.Fill

            canvas.DrawRoundedRect(filledRect, trackRadius, Some { Color = fillColor }, None)
            let thumbR = theme.Slider.ThumbSize / 2f
            let thumbX = result.Rect.X + filledWidth
            let thumbY = trackY + trackHeight / 2f

            let thumbColor =
                if not enabled then theme.Slider.DisabledThumb
                elif pressed then theme.Slider.ThumbPressed
                elif hovered then theme.Slider.ThumbHover
                else theme.Slider.Thumb

            canvas.DrawRoundedRect(
                { X = thumbX - thumbR
                  Y = thumbY - thumbR
                  Width = thumbR * 2f
                  Height = thumbR * 2f },
                thumbR,
                Some { Color = thumbColor },
                None
            )

        let handlePointer (point: Point) =
            if isEnabled elem then
                setValueFromX point.X

        let handleKey (key: Key) (_modifiers: KeyModifiers) =
            if isEnabled elem then
                valueForKey minVal maxVal currentValue key |> Option.iter emit

        let enabled = isEnabled elem

        { elem with
            Extra = extra
            Theme = Some theme
            RenderCallback = Some renderCallback
            OnClick = if enabled then Some(fun () -> ()) else None
            OnFocus =
                if not enabled then
                    None
                else
                    match elem.OnFocus with
                    | Some handler -> Some handler
                    | None -> Some(fun () -> ())
            OnBlur =
                if not enabled then
                    None
                else
                    match elem.OnBlur with
                    | Some handler -> Some handler
                    | None -> Some(fun () -> ())
            OnPointerDown = Some handlePointer
            OnPointerMove = Some handlePointer
            OnPointerUp = Some handlePointer
            OnKeyDown = Some handleKey }
        |> Semantics.withDefaults
            { Semantics.Default with
                Role = Some Role.Slider
                Value = Some(string initialValue)
                Range =
                    Some
                        { Minimum = minVal
                          Maximum = maxVal
                          Current = initialValue } }
