namespace Fenix.Controls

open System
open Fenix.Core
open Fenix.Render
open Fenix.Layout
open Fenix.Dsl
open Fenix.Platform
open Fenix.Controls.Editor

module TextInput =

    let private padding = 8f

    let private isEnabled (element: Element) =
        match element.Extra.TryFind "controls.isEnabled" with
        | Some(:? bool as enabled) -> enabled
        | _ -> true

    let private flag key (element: Element) =
        match element.Extra.TryFind key with
        | Some(:? bool as value) -> value
        | _ -> false

    let private textWidth
        (measure: string -> TextStyle -> TextMetrics)
        (style: TextStyle)
        (text: string)
        (column: int)
        =
        let column = max 0 (min column text.Length)

        if column = 0 then
            0f
        else
            (measure (text.Substring(0, column)) style).Width

    let private columnAt (measure: string -> TextStyle -> TextMetrics) (style: TextStyle) (text: string) (x: float32) =
        let widths =
            Array.init (text.Length + 1) (fun column -> textWidth measure style text column)

        let mutable low = 0
        let mutable high = widths.Length - 1

        while low < high do
            let middle = (low + high) / 2

            if widths.[middle] < x then
                low <- middle + 1
            else
                high <- middle

        if low = 0 then
            0
        elif low >= widths.Length then
            widths.Length - 1
        else
            let before = x - widths.[low - 1]
            let after = widths.[low] - x

            if before <= after then low - 1 else low

    let create
        (theme: ExtendedTheme)
        (text: string)
        (placeholder: string)
        (props: Prop list)
        (onChanged: string -> unit)
        : Element =
        let mutable session = Editing.ofText text
        let mutable scrollX = 0f
        let mutable lastRect = None
        let mutable lastMeasure = None
        let mutable lastStyle = None
        let mutable pressedColumn = None

        let defaultKey =
            if String.IsNullOrEmpty placeholder then
                "textInput"
            else
                "textInput." + placeholder

        let elem =
            { Element.Default with
                Kind = TextInput
                Text = Some text
                Key = Some defaultKey }

        let elem = List.fold (fun e p -> p e) elem props

        let selectionStart = session.Anchor |> Option.defaultValue session.Caret

        let extra =
            let stateful =
                elem.Extra
                |> fun m -> m.Add(Keys.caretPos, box session.Caret.Column)
                |> fun m -> m.Add(Keys.selectionStart, box selectionStart.Column)
                |> fun m -> m.Add(Keys.selectionEnd, box session.Caret.Column)
                |> fun m -> m.Add(Keys.scrollX, box 0f)
                |> fun m -> m.Add(ElementKeys.Placeholder, box placeholder)

            if stateful.ContainsKey ElementKeys.Cursor then
                stateful
            else
                stateful.Add(ElementKeys.Cursor, box (if isEnabled elem then Cursor.Text else Cursor.Default))

        let currentText () = Editing.text session

        let displayValue (value: string) =
            if flag "controls.masked" elem && not (String.IsNullOrEmpty value) then
                String.replicate value.Length "•"
            else
                value

        let apply (updated: EditState) =
            let textChanged = Editing.text updated <> currentText ()

            if
                textChanged
                || updated.Caret <> session.Caret
                || updated.Anchor <> session.Anchor
            then
                session <- updated

            if textChanged then
                onChanged (Editing.text updated)

        let renderCallback
            (canvas: ICanvas)
            (element: Element)
            (result: LayoutResult)
            (mt: string -> TextStyle -> TextMetrics)
            =
            let ts = element.TextStyle |> Option.defaultValue (toTextStyle theme.Text.Primary)
            let enabled = isEnabled element
            let hovered = enabled && flag ElementKeys.IsHovered element
            let pressed = enabled && flag ElementKeys.IsPressed element
            let value = currentText ()
            let isEmpty = String.IsNullOrEmpty value
            let measured = displayValue value
            let displayText = if isEmpty then placeholder else measured

            let textColor =
                if not enabled then
                    { ts with
                        Color = theme.Interactive.DisabledForeground }
                elif isEmpty then
                    { ts with
                        Color = theme.Text.Secondary.Color }
                else
                    ts

            let textSize = mt displayText textColor
            let baseline = TextLayout.centeredBaseline result.Rect textSize
            let textTop = baseline - textSize.Baseline
            let contentLeft = result.Rect.X + padding
            let contentWidth = max 0f (result.Rect.Width - padding * 2f)
            let caretColumn = max 0 (min session.Caret.Column value.Length)
            let caretOffset = textWidth mt ts measured caretColumn
            let fullWidth = textWidth mt ts measured value.Length
            let maxScroll = max 0f (fullWidth - contentWidth)

            let focused =
                match element.Extra.TryFind ElementKeys.IsFocused with
                | Some(:? bool as value) -> value
                | _ -> false

            if focused then
                if caretOffset < scrollX then
                    scrollX <- caretOffset
                elif caretOffset > scrollX + contentWidth then
                    scrollX <- caretOffset - contentWidth

            scrollX <- max 0f (min maxScroll scrollX)

            lastRect <- Some result.Rect
            lastMeasure <- Some mt
            lastStyle <- Some ts

            let borderColor =
                if not enabled then theme.Interactive.DisabledForeground
                elif pressed then theme.Interactive.PressedBorder
                elif hovered then theme.Interactive.HoverBorder
                else theme.Border.Default

            let backgroundColor =
                if enabled then
                    theme.Input.Background
                else
                    theme.Interactive.DisabledBackground

            canvas.DrawRoundedRect(
                result.Rect,
                theme.CornerRadius,
                Some { Color = backgroundColor },
                Some
                    { Width = theme.BorderWidth
                      Color = borderColor }
            )

            canvas.PushClip(
                { X = contentLeft
                  Y = result.Rect.Y
                  Width = contentWidth
                  Height = result.Rect.Height }
            )

            let originX = contentLeft - scrollX

            Editing.selection session
            |> Option.iter (fun selection ->
                let normalized = Selection.normalize selection
                let startColumn = max 0 (min normalized.Start.Column value.Length)
                let endColumn = max 0 (min normalized.End.Column value.Length)
                let startX = textWidth mt ts measured startColumn
                let endX = textWidth mt ts measured endColumn

                canvas.DrawRect(
                    { X = originX + startX
                      Y = textTop
                      Width = max 0f (endX - startX)
                      Height = textSize.Height },
                    Some { Color = theme.Accent.Subtle },
                    None
                ))

            canvas.DrawText(displayText, { X = originX; Y = baseline }, textColor)

            if focused && enabled then
                let caretX = originX + caretOffset

                canvas.DrawLine(
                    { X = caretX; Y = textTop },
                    { X = caretX
                      Y = textTop + textSize.Height },
                    { Width = 1f
                      Color = theme.Input.Caret }
                )

            canvas.PopClip()

        let columnAtPoint (point: Point) =
            match lastRect, lastMeasure, lastStyle with
            | Some rect, Some mt, Some style ->
                let value = displayValue (currentText ())
                let x = point.X - (rect.X + padding) + scrollX
                Some(columnAt mt style value x)
            | _ -> None

        let handlePointerDown (point: Point) =
            if isEnabled elem then
                columnAtPoint point
                |> Option.iter (fun column ->
                    session <- Editing.moveCaret false { Line = 0; Column = column } session
                    pressedColumn <- Some column)

        let handlePointerMove (point: Point) =
            if isEnabled elem then
                match pressedColumn with
                | Some _ ->
                    columnAtPoint point
                    |> Option.iter (fun column ->
                        session <- Editing.moveCaret true { Line = 0; Column = column } session)
                | None -> ()

        let handlePointerUp (point: Point) =
            if isEnabled elem then
                handlePointerMove point

            pressedColumn <- None

        let handleText (newText: string) =
            if isEnabled elem then
                let updated =
                    if newText = "\b" then
                        Editing.deleteBackward session
                    else
                        Editing.insertText newText session

                apply updated

        let handleKey (key: Key) (modifiers: KeyModifiers) =
            if isEnabled elem then
                let selecting = modifiers.Shift

                let updated =
                    match key with
                    | Key.Backspace when modifiers.Ctrl -> Editing.deleteWordLeft session
                    | Key.Backspace -> Editing.deleteBackward session
                    | Key.Delete when modifiers.Ctrl -> Editing.deleteWordRight session
                    | Key.Delete -> Editing.deleteForward session
                    | Key.ArrowLeft when modifiers.Ctrl -> Editing.moveWordLeft selecting session
                    | Key.ArrowLeft -> Editing.moveLeft selecting session
                    | Key.ArrowRight when modifiers.Ctrl -> Editing.moveWordRight selecting session
                    | Key.ArrowRight -> Editing.moveRight selecting session
                    | Key.Home when modifiers.Ctrl -> Editing.moveToDocumentStart selecting session
                    | Key.Home -> Editing.moveToLineStart selecting session
                    | Key.End when modifiers.Ctrl -> Editing.moveToDocumentEnd selecting session
                    | Key.End -> Editing.moveToLineEnd selecting session
                    | Key.KeyA when modifiers.Ctrl -> Editing.selectAll session
                    | _ -> session

                apply updated

        let copyText () =
            match Editing.copy session with
            | Some payload, _ -> payload.Text
            | None, _ -> ""

        let cutText () =
            match Editing.cut session with
            | Some payload, updated ->
                apply updated
                payload.Text
            | None, _ -> ""

        let pasteText (value: string) =
            if isEnabled elem then
                apply (Editing.pasteText value session)

        let enabled = isEnabled elem
        let masked = flag "controls.masked" elem

        { elem with
            Extra = extra
            Theme = Some theme
            OnTextChanged = Some handleText
            OnKeyDown = Some handleKey
            OnCopy = if masked then None else Some copyText
            OnCut = if masked then None else Some cutText
            OnPaste = Some pasteText
            OnClick = if enabled then Some(fun () -> ()) else None
            OnPointerDown = Some handlePointerDown
            OnPointerMove = Some handlePointerMove
            OnPointerUp = Some handlePointerUp
            RenderCallback = Some renderCallback
            OnFocus = if enabled then Some(fun () -> ()) else None
            OnBlur = if enabled then Some(fun () -> ()) else None }
