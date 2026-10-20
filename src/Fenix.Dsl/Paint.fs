namespace Fenix.Dsl

open Fenix.Core
open Fenix.Layout
open Fenix.Render

module Paint =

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
        : string =
        let ellipsis = "..."
        let ellipsisW = measureText ellipsis style

        if maxWidth <= 0f || ellipsisW.Width >= maxWidth then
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

    let rec paint
        (measureText: string -> TextStyle -> TextMetrics)
        (canvas: ICanvas)
        (element: Element)
        (result: LayoutResult)
        =
        match element.RenderCallback with
        | Some render -> render canvas element result measureText
        | None ->
            let theme = element.Theme |> Option.defaultValue ExtendedTheme.Default

            element.Shadow
            |> Option.iter (fun shadow ->
                match element.CornerRadius with
                | Some r -> canvas.DrawRoundedRectShadow(result.Rect, r, shadow, None, None)
                | None -> canvas.DrawRectShadow(result.Rect, shadow, None, None))

            match element.Gradient, element.Background with
            | Some gradient, _ ->
                match element.CornerRadius with
                | Some r -> canvas.DrawRoundedRectGradient(result.Rect, r, gradient, element.Border)
                | None -> canvas.DrawRectGradient(result.Rect, gradient, element.Border)
            | _, Some bg ->
                match element.CornerRadius with
                | Some r -> canvas.DrawRoundedRect(result.Rect, r, Some bg, element.Border)
                | None -> canvas.DrawRect(result.Rect, Some bg, element.Border)
            | None, None -> ()

            element.Border
            |> Option.iter (fun br ->
                if element.Background.IsNone && element.Gradient.IsNone then
                    match element.CornerRadius with
                    | Some r -> canvas.DrawRoundedRect(result.Rect, r, None, Some br)
                    | None -> canvas.DrawRect(result.Rect, None, Some br))

            match element.Kind, element.TextBlockData with
            | TextBlock, Some data -> paintTextBlock measureText canvas data result.Rect
            | _ ->

                let textStyle =
                    element.TextStyle |> Option.defaultValue (toTextStyle theme.Text.Primary)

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

                    let maxWidth = max 0f (result.Rect.Width - 8f)
                    let lines = TextLayout.breakLines measureText textStyle wrap maxWidth txt
                    let overflows = maxLines > 0 && lines.Length > maxLines
                    let visible = if overflows then List.take maxLines lines else lines
                    let metrics = measureText (if visible.IsEmpty then "" else visible.Head) textStyle
                    let lineHeight = metrics.Height
                    let totalHeight = lineHeight * float32 visible.Length
                    let startY = result.Rect.Y + (result.Rect.Height - totalHeight) / 2f

                    visible
                    |> List.iteri (fun index line ->
                        let display =
                            if overflows && index = visible.Length - 1 then
                                truncateText measureText line textStyle maxWidth
                            elif not wrap then
                                truncateText measureText line textStyle maxWidth
                            else
                                line

                        let textSize = measureText display textStyle

                        let x =
                            match align with
                            | TextAlign.Left -> result.Rect.X + 4f
                            | TextAlign.Center -> result.Rect.X + (result.Rect.Width - textSize.Width) / 2f
                            | TextAlign.Right -> result.Rect.X + result.Rect.Width - textSize.Width - 4f

                        let y = startY + float32 index * lineHeight + textSize.Baseline

                        canvas.DrawText(display, { X = x; Y = y }, textStyle))
                | _ -> ()

        if element.RenderCallback.IsNone then
            let mutable childElems = element.Children
            let mutable i = 0
            let childResults = result.Children

            while not (List.isEmpty childElems) do
                match childElems with
                | ce :: rest when i < childResults.Length ->
                    paint measureText canvas ce childResults.[i]
                    childElems <- rest
                    i <- i + 1
                | _ -> ()

        let focused =
            match element.Extra.TryFind ElementKeys.IsFocused with
            | Some(:? bool as value) -> value
            | _ -> false

        if focused then
            let theme = element.Theme |> Option.defaultValue ExtendedTheme.Default

            let ring =
                { X = result.Rect.X + 1f
                  Y = result.Rect.Y + 1f
                  Width = max 0f (result.Rect.Width - 2f)
                  Height = max 0f (result.Rect.Height - 2f) }

            canvas.DrawRect(
                ring,
                None,
                Some
                    { Width = 2f
                      Color = theme.Accent.Primary }
            )
