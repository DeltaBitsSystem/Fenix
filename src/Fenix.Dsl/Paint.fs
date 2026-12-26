namespace Fenix.Dsl

open Fenix.Core
open Fenix.Layout
open Fenix.Render

module Paint =

    let private flag key (element: Element) =
        match element.Extra.TryFind key with
        | Some(:? bool as value) -> value
        | _ -> false

    let private isEnabled (element: Element) =
        match element.Extra.TryFind "controls.isEnabled" with
        | Some(:? bool as enabled) -> enabled
        | _ -> true

    let private mix (overlay: Color) (weight: float32) (baseColor: Color) =
        let weight = max 0f (min 1f weight)

        let channel (start': byte) (finish: byte) =
            byte (float32 start' + (float32 finish - float32 start') * weight + 0.5f)

        { R = channel baseColor.R overlay.R
          G = channel baseColor.G overlay.G
          B = channel baseColor.B overlay.B
          A = channel baseColor.A overlay.A }

    let private paintTextBlock
        (measureText: string -> TextStyle -> TextMetrics)
        (canvas: ICanvas)
        (data: TextBlockData)
        (rect: Rect)
        =
        let gutterWidth = if data.ShowLineNumbers then data.LineNumberWidth else 0f
        let contentX = rect.X + gutterWidth
        let contentWidth = max 0f (rect.Width - gutterWidth)
        let mutable lineY = rect.Y

        let mutable lineNum = 1

        let flushLine (lineRuns: (string * TextStyle) list) =
            if data.CurrentLine >= 0 && lineNum - 1 = data.CurrentLine then
                canvas.DrawRect(
                    { X = rect.X
                      Y = lineY
                      Width = rect.Width
                      Height = data.LineHeight },
                    Some { Color = data.CurrentLineHighlight },
                    None
                )

            if data.ShowLineNumbers then
                let numText = sprintf "%3d" lineNum

                let numStyle =
                    { FontFamily = "Consolas, Courier New, monospace"
                      Size = 12f
                      Color = data.LineNumberColor
                      Bold = false
                      Italic = false }

                let numMetrics = measureText numText numStyle
                let numY = lineY + (data.LineHeight - numMetrics.Height) / 2f + numMetrics.Baseline

                canvas.DrawText(
                    numText,
                    { X = contentX - data.LineNumberWidth + (data.LineNumberWidth - numMetrics.Width) / 2f
                      Y = numY },
                    numStyle
                )

            let mutable x = contentX

            for (txt, style) in List.rev lineRuns do
                if txt.Length > 0 then
                    let metrics = measureText txt style
                    let y = lineY + (data.LineHeight - metrics.Height) / 2f + metrics.Baseline
                    canvas.DrawText(txt, { X = x; Y = y }, style)
                    x <- x + metrics.Width

            lineY <- lineY + data.LineHeight
            lineNum <- lineNum + 1

        let mutable pendingRuns = []

        if not data.Wrap then
            for run in data.Runs do
                if run.Text.Contains('\n') then
                    let parts = run.Text.Split('\n')

                    for i = 0 to parts.Length - 1 do
                        if i > 0 then
                            flushLine pendingRuns
                            pendingRuns <- []

                        if parts.[i].Length > 0 then
                            pendingRuns <- (parts.[i], run.Style) :: pendingRuns
                else
                    pendingRuns <- (run.Text, run.Style) :: pendingRuns
        else
            let mutable currentWidth = 0f

            let pushWord (word: string) (style: TextStyle) =
                let wm = measureText word style

                if
                    pendingRuns.Length > 0
                    && currentWidth + wm.Width > contentWidth
                    && wm.Width <= contentWidth
                then
                    flushLine pendingRuns
                    pendingRuns <- []
                    currentWidth <- 0f

                pendingRuns <- (word, style) :: pendingRuns
                currentWidth <- currentWidth + wm.Width

            for run in data.Runs do
                let segments = run.Text.Split('\n')

                for s = 0 to segments.Length - 1 do
                    if s > 0 then
                        flushLine pendingRuns
                        pendingRuns <- []
                        currentWidth <- 0f

                    let seg = segments.[s]

                    if seg.Length > 0 then
                        let words = seg.Split(' ')

                        for wi = 0 to words.Length - 1 do
                            let word =
                                if wi < words.Length - 1 then
                                    words.[wi] + " "
                                else
                                    words.[wi]

                            if word.Length > 0 then
                                pushWord word run.Style

        if pendingRuns |> List.isEmpty |> not then
            flushLine pendingRuns

    let private truncateText
        (measureText: string -> TextStyle -> TextMetrics)
        (text: string)
        (style: TextStyle)
        (maxWidth: float32)
        (forceEllipsis: bool)
        : string =
        let ellipsis = "..."
        let ellipsisW = measureText ellipsis style

        if maxWidth <= 0f then
            ""
        elif not forceEllipsis && (measureText text style).Width <= maxWidth then
            text
        elif ellipsisW.Width >= maxWidth then
            ""
        else
            let mutable lo = 0
            let mutable hi = text.Length
            let mutable best = ""

            while lo <= hi do
                let mid = (lo + hi) / 2

                if mid <= text.Length then
                    let candidate = text.Substring(0, mid) + ellipsis

                    if (measureText candidate style).Width <= maxWidth then
                        best <- candidate
                        lo <- mid + 1
                    else
                        hi <- mid - 1

            best

    let private sideBorder (key: string) (element: Element) =
        match element.Extra.TryFind key with
        | Some(:? StrokeStyle as border) -> Some border
        | _ -> None

    /// Per-side borders are independent of the all-around `Border` stroke:
    /// they paint inside the rect so a row separator does not widen layout.
    let private paintSideBorders (canvas: ICanvas) (element: Element) (rect: Rect) =
        let radius = element.CornerRadius |> Option.defaultValue 0f
        let inset = min (radius / 2f) (min rect.Width rect.Height / 2f)

        match sideBorder ElementKeys.BorderTop element with
        | Some border ->
            let y = rect.Y + border.Width / 2f

            canvas.DrawLine({ X = rect.X + inset; Y = y }, { X = rect.Right - inset; Y = y }, border)
        | None -> ()

        match sideBorder ElementKeys.BorderBottom element with
        | Some border ->
            let y = rect.Bottom - border.Width / 2f

            canvas.DrawLine({ X = rect.X + inset; Y = y }, { X = rect.Right - inset; Y = y }, border)
        | None -> ()

        match sideBorder ElementKeys.BorderLeft element with
        | Some border ->
            let x = rect.X + border.Width / 2f

            canvas.DrawLine({ X = x; Y = rect.Y + inset }, { X = x; Y = rect.Bottom - inset }, border)
        | None -> ()

        match sideBorder ElementKeys.BorderRight element with
        | Some border ->
            let x = rect.Right - border.Width / 2f

            canvas.DrawLine({ X = x; Y = rect.Y + inset }, { X = x; Y = rect.Bottom - inset }, border)
        | None -> ()

    let private opacityOf (element: Element) =
        match element.Extra.TryFind ElementKeys.Opacity with
        | Some(:? float32 as value) -> value
        | _ -> 1f

    let rec paint
        (measureText: string -> TextStyle -> TextMetrics)
        (canvas: ICanvas)
        (element: Element)
        (result: LayoutResult)
        =
        let opacity = opacityOf element

        // A fully transparent subtree costs nothing to skip; a partial one is drawn once into a
        // layer and composited, the only way children that overlap fade as one shape.
        if opacity <= 0.001f then
            ()
        elif opacity < 0.999f then
            canvas.PushLayer
                { LayerOptions.Default with
                    Opacity = opacity }

            paintContent measureText canvas element result
            canvas.PopLayer()
        else
            paintContent measureText canvas element result

    and private paintContent
        (measureText: string -> TextStyle -> TextMetrics)
        (canvas: ICanvas)
        (element: Element)
        (result: LayoutResult)
        =
        match element.RenderCallback with
        | Some render -> render canvas element result measureText
        | None ->
            let theme = element.Theme |> Option.defaultValue Theme.Default
            let isButton = element.Kind = Button
            let enabled = isEnabled element
            let hovered = enabled && flag ElementKeys.IsHovered element
            let pressed = enabled && flag ElementKeys.IsPressed element
            let dragOver = enabled && flag ElementKeys.IsDragOver element

            let dragOverFill =
                if dragOver then
                    match element.Extra.TryFind ElementKeys.DragOverBackground with
                    | Some(:? FillStyle as fill) -> Some fill
                    | _ -> None
                else
                    None

            let dragOverStroke =
                if dragOver then
                    match element.Extra.TryFind ElementKeys.DragOverBorder with
                    | Some(:? StrokeStyle as stroke) -> Some stroke
                    | _ -> None
                else
                    None

            let visualState =
                if not enabled then ThemeControlState.Disabled
                elif pressed then ThemeControlState.Pressed
                elif hovered then ThemeControlState.Hover
                else ThemeControlState.Normal

            let buttonControl = theme.Buttons.For(ButtonVariant.ofElement element)
            let buttonStyle = buttonControl.For visualState

            let tint color =
                if pressed then
                    mix theme.Interactive.PressedBackground 0.45f color
                elif hovered then
                    mix theme.Interactive.HoverBackground 0.3f color
                else
                    color

            let gradient =
                if dragOverFill.IsSome then
                    None
                elif isButton && not enabled then
                    None
                elif isButton then
                    element.Gradient
                    |> Option.map (fun value ->
                        { value with
                            Stops = value.Stops |> Array.map (fun stop -> { stop with Color = tint stop.Color }) })
                else
                    element.Gradient

            let background =
                match dragOverFill with
                | Some fill -> Some fill
                | None ->
                    if isButton then
                        if not enabled then
                            Some { Color = buttonStyle.Background }
                        elif element.Gradient.IsNone && element.Background.IsNone then
                            if buttonStyle.Background.A = 0uy then
                                None
                            else
                                Some { Color = buttonStyle.Background }
                        else
                            element.Background
                            |> Option.map (fun value -> { value with Color = tint value.Color })
                    else
                        element.Background

            let border =
                match dragOverStroke with
                | Some stroke -> Some stroke
                | None ->
                    if isButton then
                        let themeBorder =
                            if buttonStyle.Border.A = 0uy then
                                None
                            else
                                Some
                                    { Width = theme.BorderWidth
                                      Color = buttonStyle.Border }

                        if not enabled then
                            element.Border
                            |> Option.map (fun value ->
                                { value with
                                    Color = buttonStyle.Border })
                            |> Option.orElse themeBorder
                        elif pressed || hovered then
                            Some
                                { Width =
                                    element.Border
                                    |> Option.map (fun value -> value.Width)
                                    |> Option.defaultValue theme.BorderWidth
                                  Color = buttonStyle.Border }
                        else
                            element.Border |> Option.orElse themeBorder
                    else
                        element.Border

            let cornerRadius =
                match element.CornerRadius with
                | Some radius -> Some radius
                | None when isButton -> Some buttonControl.Radius
                | None -> None

            element.Shadow
            |> Option.iter (fun shadow ->
                match cornerRadius with
                | Some r -> canvas.DrawRoundedRectShadow(result.Rect, r, shadow, None, None)
                | None -> canvas.DrawRectShadow(result.Rect, shadow, None, None))

            match gradient, background with
            | Some value, _ ->
                match cornerRadius with
                | Some r -> canvas.DrawRoundedRectGradient(result.Rect, r, value, border)
                | None -> canvas.DrawRectGradient(result.Rect, value, border)
            | _, Some bg ->
                match cornerRadius with
                | Some r -> canvas.DrawRoundedRect(result.Rect, r, Some bg, border)
                | None -> canvas.DrawRect(result.Rect, Some bg, border)
            | None, None -> ()

            border
            |> Option.iter (fun br ->
                if background.IsNone && gradient.IsNone then
                    match cornerRadius with
                    | Some r -> canvas.DrawRoundedRect(result.Rect, r, None, Some br)
                    | None -> canvas.DrawRect(result.Rect, None, Some br))

            paintSideBorders canvas element result.Rect

            match element.Extra.TryFind ElementKeys.SceneViewport, canvas with
            | Some(:? string as sceneKey), (:? ISceneViewportCanvas as viewportCanvas) ->
                viewportCanvas.DrawSceneViewport(sceneKey, result.Rect, defaultArg cornerRadius 0f)
            | _ -> ()

            match element.Kind, element.Image with
            | Image, Some handle -> canvas.DrawImage(handle, result.Rect)
            | _ -> ()

            match element.Kind, element.TextBlockData with
            | TextBlock, Some data -> paintTextBlock measureText canvas data result.Rect
            | _ ->

                let textStyle =
                    let baseStyle =
                        element.TextStyle
                        |> Option.defaultValue (
                            if isButton then
                                { toTextStyle theme.Text.Primary with
                                    Color = buttonStyle.Foreground }
                            else
                                toTextStyle theme.Text.Primary
                        )

                    if isButton && not enabled then
                        { baseStyle with
                            Color = buttonStyle.Foreground }
                    else
                        baseStyle

                match element.Text with
                | Some txt ->
                    let align =
                        match element.Extra.TryFind("textAlign") with
                        | Some(:? TextAlign as a) -> a
                        | _ -> TextAlign.Center

                    let wrap =
                        match element.Extra.TryFind ElementKeys.TextWrap with
                        | Some(:? bool as value) -> value
                        | _ -> false

                    let maxLines =
                        match element.Extra.TryFind ElementKeys.TextMaxLines with
                        | Some(:? int as value) -> value
                        | _ -> 0

                    let horizontalPadding = element.Style.Padding.Left + element.Style.Padding.Right
                    let maxWidth = max 0f (result.Rect.Width - horizontalPadding)
                    let lines = TextLayout.breakLines measureText textStyle wrap maxWidth txt
                    let overflows = maxLines > 0 && lines.Length > maxLines
                    let visible = if overflows then List.take maxLines lines else lines
                    let metrics = measureText (if visible.IsEmpty then "" else visible.Head) textStyle
                    let lineHeight = metrics.Height
                    let totalHeight = lineHeight * float32 visible.Length
                    let padding = element.Style.Padding
                    let contentHeight = result.Rect.Height - padding.Top - padding.Bottom
                    let startY = result.Rect.Y + padding.Top + (contentHeight - totalHeight) / 2f

                    visible
                    |> List.iteri (fun index line ->
                        let display =
                            if overflows && index = visible.Length - 1 then
                                truncateText measureText line textStyle maxWidth true
                            elif not wrap then
                                truncateText measureText line textStyle maxWidth false
                            else
                                line

                        let textSize = measureText display textStyle

                        let x =
                            match align with
                            | TextAlign.Left -> result.Rect.X + element.Style.Padding.Left
                            | TextAlign.Center ->
                                result.Rect.X
                                + padding.Left
                                + (result.Rect.Width - horizontalPadding - textSize.Width) / 2f
                            | TextAlign.Right ->
                                result.Rect.X + result.Rect.Width - textSize.Width - element.Style.Padding.Right

                        let y = startY + float32 index * lineHeight + textSize.Baseline

                        canvas.DrawText(display, { X = x; Y = y }, textStyle))
                | _ -> ()

        if element.RenderCallback.IsNone then
            let mutable childElems = element.Children
            let mutable i = 0
            let childResults = result.Children

            while i < childResults.Length && not (List.isEmpty childElems) do
                paint measureText canvas childElems.Head childResults.[i]
                childElems <- childElems.Tail
                i <- i + 1

        let focused =
            match element.Extra.TryFind ElementKeys.IsFocused with
            | Some(:? bool as value) -> value
            | _ -> false

        if focused && not (element.Extra.ContainsKey ElementKeys.DrawsOwnFocus) then
            let theme = element.Theme |> Option.defaultValue Theme.Default
            let offset = theme.Focus.Offset

            let ring =
                { X = result.Rect.X + offset
                  Y = result.Rect.Y + offset
                  Width = max 0f (result.Rect.Width - offset * 2f)
                  Height = max 0f (result.Rect.Height - offset * 2f) }

            canvas.DrawRoundedRect(
                ring,
                theme.Focus.Radius,
                None,
                Some
                    { Width = theme.Focus.Width
                      Color = theme.Focus.Color }
            )
