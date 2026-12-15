namespace Fenix.Controls

open System
open Fenix.Core
open Fenix.Render
open Fenix.Layout
open Fenix.Dsl
open Fenix.Platform
open Fenix.Controls.Editor

/// A multi-line text field: logical lines wrap to the available width, Enter inserts a
/// newline, the caret scrolls into view and the mouse wheel scrolls. The value is the
/// caller's; the session (caret, selection, scroll) is view state kept by the runtime.
/// The theme comes from the injected tree, never from an argument.
module TextArea =
    type private VisualLine =
        { LogicalLine: int
          StartColumn: int
          Text: string }

    let private wrapLine
        (measure: string -> TextStyle -> TextMetrics)
        (style: TextStyle)
        (width: float32)
        (logicalLine: int)
        (text: string)
        : VisualLine list =
        if text = "" || width <= 0f then
            [ { LogicalLine = logicalLine
                StartColumn = 0
                Text = text } ]
        else
            let segments = ResizeArray<VisualLine>()
            let mutable start = 0

            while start < text.Length do
                let remaining = text.Substring(start)

                if (measure remaining style).Width <= width then
                    segments.Add(
                        { LogicalLine = logicalLine
                          StartColumn = start
                          Text = remaining }
                    )

                    start <- text.Length
                else
                    let mutable count = 0

                    let fits count =
                        count <= remaining.Length
                        && (measure (remaining.Substring(0, count)) style).Width <= width

                    let mutable count = 0

                    while fits (count + 1) do
                        count <- count + 1

                    let count = max 1 count

                    let breakAt =
                        let prefix = remaining.Substring(0, count)
                        let space = prefix.LastIndexOf(' ')
                        if space > 0 then space else count

                    segments.Add(
                        { LogicalLine = logicalLine
                          StartColumn = start
                          Text = remaining.Substring(0, breakAt) }
                    )

                    start <- start + breakAt

                    if start < text.Length && text.[start] = ' ' then
                        start <- start + 1

            if segments.Count = 0 then
                segments.Add(
                    { LogicalLine = logicalLine
                      StartColumn = 0
                      Text = "" }
                )

            List.ofSeq segments

    let private visualLines
        (measure: string -> TextStyle -> TextMetrics)
        (style: TextStyle)
        (width: float32)
        (buffer: TextBuffer)
        : VisualLine list =
        [ for line in 0 .. buffer.Lines.Length - 1 do
              yield! wrapLine measure style width line buffer.Lines.[line] ]

    let private caretRow (lines: VisualLine list) (caret: Position) =
        let mutable found = 0

        for index, line in List.indexed lines do
            if line.LogicalLine = caret.Line && caret.Column >= line.StartColumn then
                found <- index

        found

    let private columnInSegment
        (measure: string -> TextStyle -> TextMetrics)
        (style: TextStyle)
        (segment: VisualLine)
        (x: float32)
        =
        let text = segment.Text
        let mutable column = text.Length
        let mutable found = false

        for index in 1 .. text.Length do
            if not found && (measure (text.Substring(0, index)) style).Width >= x then
                column <- index - 1
                found <- true

        if column < text.Length then
            let before = x - (measure (text.Substring(0, column)) style).Width

            let after = (measure (text.Substring(0, column + 1)) style).Width - x

            if after < before then column + 1 else column
        else
            column

    [<Sealed>]
    type private TextAreaRuntime(text: string) =
        member val Session = Editing.ofText text with get, set
        member val ModelText = text with get, set
        member val ScrollY = 0f with get, set
        member val LastRect: Rect option = None with get, set
        member val LastMeasure: (string -> TextStyle -> TextMetrics) option = None with get, set
        member val LastStyle: TextStyle option = None with get, set
        member val LastLines: VisualLine list = [] with get, set
        member val LastLineHeight = 16f with get, set
        member val LastContentTop = 0f with get, set
        member val LastContentLeft = 0f with get, set
        member val LastMaxScroll = 0f with get, set
        member val Pressed: bool = false with get, set

    let private isEnabled (element: Element) =
        match element.Extra.TryFind "controls.isEnabled" with
        | Some(:? bool as enabled) -> enabled
        | _ -> true

    let private flag key (element: Element) =
        match element.Extra.TryFind key with
        | Some(:? bool as value) -> value
        | _ -> false

    let create (text: string) (placeholder: string) (props: Prop list) (onChanged: string -> unit) : Element =
        let cell = StateCell("textArea")

        let runtime () =
            cell.GetOrCreate(fun () -> TextAreaRuntime text)

        let elem =
            { Element.Default with
                Kind = TextInput
                Text = Some text }

        let elem = List.fold (fun e p -> p e) elem ([ Props.height 96f ] @ props)

        let currentText () = Editing.text (runtime ()).Session

        let apply (updated: EditState) =
            let changed = Editing.text updated <> currentText ()

            if
                changed
                || updated.Caret <> (runtime ()).Session.Caret
                || updated.Anchor <> (runtime ()).Session.Anchor
            then
                (runtime ()).Session <- updated

            if changed then
                onChanged (Editing.text updated)

        let renderCallback
            (canvas: ICanvas)
            (element: Element)
            (result: LayoutResult)
            (mt: string -> TextStyle -> TextMetrics)
            =
            let rt = runtime ()
            let theme = element.Theme |> Option.defaultValue ExtendedTheme.Default
            let paddingLeft = theme.Input.Padding.Left
            let paddingTop = theme.Input.Padding.Top
            let paddingRight = theme.Input.Padding.Right
            let paddingBottom = theme.Input.Padding.Bottom

            if rt.ModelText <> text then
                if Editing.text rt.Session <> text then
                    rt.Session <- Editing.ofText text

                rt.ModelText <- text

            let enabled = isEnabled element
            let hovered = enabled && flag ElementKeys.IsHovered element
            let pressed = enabled && flag ElementKeys.IsPressed element

            let focused =
                match element.Extra.TryFind ElementKeys.IsFocused with
                | Some(:? bool as value) -> value
                | _ -> false

            let invalid =
                match element.Extra.TryFind "controls.invalid" with
                | Some(:? bool as value) -> value
                | _ -> false

            let baseStyle =
                element.TextStyle |> Option.defaultValue (toTextStyle theme.Text.Primary)

            let style =
                if enabled then
                    baseStyle
                else
                    { baseStyle with
                        Color = theme.Input.DisabledText }

            let contentLeft = result.Rect.X + paddingLeft
            let contentTop = result.Rect.Y + paddingTop
            let contentWidth = max 0f (result.Rect.Width - paddingLeft - paddingRight)
            let contentHeight = max 0f (result.Rect.Height - paddingTop - paddingBottom)

            let lines = visualLines mt style contentWidth rt.Session.Buffer
            let sample = mt "Ag" style
            let lineHeight = max 4f sample.Height
            let totalHeight = float32 lines.Length * lineHeight
            let maxScroll = max 0f (totalHeight - contentHeight)

            let caret = rt.Session.Caret
            let row = caretRow lines caret

            if focused then
                let rowTop = float32 row * lineHeight

                if rowTop < rt.ScrollY then
                    rt.ScrollY <- rowTop
                elif rowTop + lineHeight > rt.ScrollY + contentHeight then
                    rt.ScrollY <- rowTop + lineHeight - contentHeight

            rt.ScrollY <- Math.Clamp(rt.ScrollY, 0f, maxScroll)
            rt.LastRect <- Some result.Rect
            rt.LastMeasure <- Some mt
            rt.LastStyle <- Some style
            rt.LastLines <- lines
            rt.LastLineHeight <- lineHeight
            rt.LastContentTop <- contentTop
            rt.LastContentLeft <- contentLeft
            rt.LastMaxScroll <- maxScroll

            let borderColor =
                if not enabled then theme.Input.DisabledText
                elif invalid then theme.Danger
                elif focused || pressed then theme.Input.FocusBorder
                elif hovered then theme.Input.HoverBorder
                else theme.Input.Border

            canvas.DrawRoundedRect(
                result.Rect,
                theme.Input.Radius,
                Some
                    { Color =
                        if enabled then
                            theme.Input.Background
                        else
                            theme.Input.DisabledBackground },
                Some
                    { Width = theme.BorderWidth
                      Color = borderColor }
            )

            canvas.PushClip(
                { X = contentLeft
                  Y = contentTop
                  Width = contentWidth
                  Height = contentHeight }
            )

            let value = currentText ()
            let isEmpty = value = ""

            let selection = Editing.selection rt.Session |> Option.map Selection.normalize

            let textWidthOf (text: string) = (mt text style).Width

            for rowIndex, line in List.indexed lines do
                let y = contentTop - rt.ScrollY + float32 rowIndex * lineHeight

                if y + lineHeight >= contentTop && y <= contentTop + contentHeight then
                    let metrics = mt line.Text style

                    selection
                    |> Option.iter (fun selected ->
                        let startColumn =
                            if line.LogicalLine = selected.Start.Line then
                                max line.StartColumn (line.StartColumn + (selected.Start.Column - line.StartColumn))
                            else
                                line.StartColumn

                        let endColumn =
                            if line.LogicalLine = selected.End.Line then
                                selected.End.Column
                            else
                                line.StartColumn + line.Text.Length

                        let fromColumn = max line.StartColumn (min startColumn endColumn)
                        let toColumn = max fromColumn (min (line.StartColumn + line.Text.Length) endColumn)

                        if
                            toColumn > fromColumn
                            && line.LogicalLine >= selected.Start.Line
                            && line.LogicalLine <= selected.End.Line
                        then
                            canvas.DrawRect(
                                { X =
                                    contentLeft
                                    + textWidthOf (line.Text.Substring(0, fromColumn - line.StartColumn).TrimEnd())
                                  Y = y
                                  Width =
                                    textWidthOf (
                                        line.Text.Substring(fromColumn - line.StartColumn, toColumn - fromColumn)
                                    )
                                  Height = lineHeight },
                                Some { Color = theme.Input.Selection },
                                None
                            ))

                    let displayStyle =
                        if isEmpty then
                            { style with
                                Color = theme.Input.Placeholder }
                        else
                            style

                    let displayText = if isEmpty && rowIndex = 0 then placeholder else line.Text

                    canvas.DrawText(
                        displayText,
                        { X = contentLeft
                          Y = TextLayout.lineBaseline y lineHeight metrics },
                        displayStyle
                    )

            if focused && enabled then
                let line = lines.[row]

                let column =
                    max line.StartColumn (min caret.Column (line.StartColumn + line.Text.Length))

                let caretX =
                    contentLeft + textWidthOf (line.Text.Substring(0, column - line.StartColumn))

                let caretY = contentTop - rt.ScrollY + float32 row * lineHeight

                canvas.DrawLine(
                    { X = caretX; Y = caretY },
                    { X = caretX; Y = caretY + lineHeight },
                    { Width = 1f
                      Color = theme.Input.Caret }
                )

            canvas.PopClip()

        let positionAt (point: Point) =
            match (runtime ()).LastRect, (runtime ()).LastMeasure, (runtime ()).LastStyle with
            | Some _, Some mt, Some style ->
                let rt = runtime ()
                let rowF = (point.Y - rt.LastContentTop + rt.ScrollY) / rt.LastLineHeight
                let row = max 0 (min (rt.LastLines.Length - 1) (int rowF))

                if rt.LastLines.IsEmpty then
                    { Line = 0; Column = 0 }
                else
                    let line = rt.LastLines.[row]
                    let x = point.X - rt.LastContentLeft
                    let column = line.StartColumn + columnInSegment mt style line x

                    { Line = line.LogicalLine
                      Column = max line.StartColumn (min column (line.StartColumn + line.Text.Length)) }
            | _ -> { Line = 0; Column = 0 }

        let handlePointerDown (point: Point) =
            if isEnabled elem then
                let position = positionAt point
                (runtime ()).Session <- Editing.moveCaret false position (runtime ()).Session
                (runtime ()).Pressed <- true

        let handlePointerMove (point: Point) =
            if isEnabled elem && (runtime ()).Pressed then
                (runtime ()).Session <- Editing.moveCaret true (positionAt point) (runtime ()).Session

        let handlePointerUp (point: Point) =
            if isEnabled elem then
                handlePointerMove point

            (runtime ()).Pressed <- false

        let handleText (newText: string) =
            if isEnabled elem then
                let updated =
                    if newText = "\b" then
                        Editing.deleteBackward (runtime ()).Session
                    else
                        Editing.insertText newText (runtime ()).Session

                apply updated

        let handleKey (key: Key) (modifiers: KeyModifiers) =
            if isEnabled elem then
                let selecting = modifiers.Shift
                let session = (runtime ()).Session

                let updated =
                    match key with
                    | Key.Enter -> Editing.insertText "\n" session
                    | Key.Backspace when modifiers.Ctrl -> Editing.deleteWordLeft session
                    | Key.Backspace -> Editing.deleteBackward session
                    | Key.Delete when modifiers.Ctrl -> Editing.deleteWordRight session
                    | Key.Delete -> Editing.deleteForward session
                    | Key.ArrowLeft when modifiers.Ctrl -> Editing.moveWordLeft selecting session
                    | Key.ArrowLeft -> Editing.moveLeft selecting session
                    | Key.ArrowRight when modifiers.Ctrl -> Editing.moveWordRight selecting session
                    | Key.ArrowRight -> Editing.moveRight selecting session
                    | Key.ArrowUp -> Editing.moveUp selecting session
                    | Key.ArrowDown -> Editing.moveDown selecting session
                    | Key.Home when modifiers.Ctrl -> Editing.moveToDocumentStart selecting session
                    | Key.Home -> Editing.moveToLineStart selecting session
                    | Key.End when modifiers.Ctrl -> Editing.moveToDocumentEnd selecting session
                    | Key.End -> Editing.moveToLineEnd selecting session
                    | Key.KeyA when modifiers.Ctrl -> Editing.selectAll session
                    | _ -> session

                apply updated

        let copyText () =
            match Editing.copy (runtime ()).Session with
            | Some payload, _ -> payload.Text
            | None, _ -> ""

        let cutText () =
            match Editing.cut (runtime ()).Session with
            | Some payload, updated ->
                apply updated
                payload.Text
            | None, _ -> ""

        let pasteText (value: string) =
            if isEnabled elem then
                apply (Editing.pasteText value (runtime ()).Session)

        let handleScroll (delta: float32) =
            let rt = runtime ()
            rt.ScrollY <- Math.Clamp(rt.ScrollY - delta * rt.LastLineHeight, 0f, rt.LastMaxScroll)

        let enabled = isEnabled elem

        let invalid =
            match elem.Extra.TryFind "controls.invalid" with
            | Some(:? bool as value) -> value
            | _ -> false

        let extra = elem.Extra.Add(ElementKeys.StateBinder, ControlState.bindOf cell)

        let extra =
            if extra.ContainsKey ElementKeys.Cursor then
                extra
            else
                extra.Add(ElementKeys.Cursor, box (if enabled then Cursor.Text else Cursor.Default))

        { elem with
            Extra = extra
            OnTextChanged = Some handleText
            OnKeyDown = Some handleKey
            OnCopy = Some copyText
            OnCut = Some cutText
            OnPaste = Some pasteText
            OnClick = if enabled then Some(fun () -> ()) else None
            OnPointerDown = Some handlePointerDown
            OnPointerMove = Some handlePointerMove
            OnPointerUp = Some handlePointerUp
            OnScroll = Some handleScroll
            RenderCallback = Some renderCallback
            OnFocus = if enabled then Some(fun () -> ()) else None
            OnBlur = if enabled then Some(fun () -> ()) else None }
        |> Semantics.withDefaults
            { Semantics.Default with
                Role = Some Role.TextBox
                Name = if placeholder = "" then None else Some placeholder
                Value = Some text
                Invalid = invalid }
