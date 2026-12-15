namespace Fenix.Controls

open System
open Fenix.Core
open Fenix.Render
open Fenix.Layout
open Fenix.Dsl
open Fenix.Platform
open Fenix.Controls.Editor

module TextInput =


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

    [<Sealed>]
    type private TextInputRuntime(text: string) =
        member val Session = Editing.ofText text with get, set
        member val ModelText = text with get, set
        member val ScrollX = 0f with get, set
        member val LastRect: Rect option = None with get, set
        member val LastMeasure: (string -> TextStyle -> TextMetrics) option = None with get, set
        member val LastStyle: TextStyle option = None with get, set
        member val LastPadding = 8f with get, set
        member val PressedColumn: int option = None with get, set

    let private createCore
        (forcedTheme: Theme option)
        (text: string)
        (placeholder: string)
        (props: Prop list)
        (onChanged: string -> unit)
        : Element =
        let cell = StateCell("textInput")

        let runtime () =
            cell.GetOrCreate(fun () -> TextInputRuntime text)

        let elem =
            { Element.Default with
                Kind = TextInput
                Text = Some text }

        let elem = List.fold (fun e p -> p e) elem props

        let submitHandler =
            elem.Extra.TryFind ElementKeys.OnSubmit
            |> Option.bind (fun value ->
                match value with
                | :? (unit -> unit) as handler -> Some handler
                | _ -> None)

        let selectionStart =
            (runtime ()).Session.Anchor |> Option.defaultValue (runtime ()).Session.Caret

        let extra =
            let stateful =
                elem.Extra
                |> fun m -> m.Add(Keys.caretPos, box (runtime ()).Session.Caret.Column)
                |> fun m -> m.Add(Keys.selectionStart, box selectionStart.Column)
                |> fun m -> m.Add(Keys.selectionEnd, box (runtime ()).Session.Caret.Column)
                |> fun m -> m.Add(Keys.scrollX, box 0f)
                |> fun m -> m.Add(ElementKeys.Placeholder, box placeholder)
                |> fun m -> m.Add(ElementKeys.StateBinder, ControlState.bindOf cell)

            if stateful.ContainsKey ElementKeys.Cursor then
                stateful
            else
                stateful.Add(ElementKeys.Cursor, box (if isEnabled elem then Cursor.Text else Cursor.Default))

        let currentText () = Editing.text (runtime ()).Session

        let displayValue (value: string) =
            if flag "controls.masked" elem && not (String.IsNullOrEmpty value) then
                String.replicate value.Length "•"
            else
                value

        let apply (updated: EditState) =
            let textChanged = Editing.text updated <> currentText ()

            if
                textChanged
                || updated.Caret <> (runtime ()).Session.Caret
                || updated.Anchor <> (runtime ()).Session.Anchor
            then
                (runtime ()).Session <- updated

            if textChanged then
                onChanged (Editing.text updated)

        let renderCallback
            (canvas: ICanvas)
            (element: Element)
            (result: LayoutResult)
            (mt: string -> TextStyle -> TextMetrics)
            =
            let rt = runtime ()

            let theme =
                element.Theme
                |> Option.orElse forcedTheme
                |> Option.defaultValue ExtendedTheme.Default

            let padding = theme.Input.Padding.Left

            if rt.ModelText <> text then
                if Editing.text rt.Session <> text then
                    rt.Session <- Editing.ofText text

                rt.ModelText <- text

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
                        Color = theme.Input.DisabledText }
                elif isEmpty then
                    { ts with
                        Color = theme.Input.Placeholder }
                else
                    ts

            let textSize = mt displayText textColor
            let baseline = TextLayout.centeredBaseline result.Rect textSize
            let textTop = baseline - textSize.Baseline
            let contentLeft = result.Rect.X + padding
            let contentWidth = max 0f (result.Rect.Width - padding * 2f)
            let caretColumn = max 0 (min (runtime ()).Session.Caret.Column value.Length)
            let caretOffset = textWidth mt ts measured caretColumn
            let fullWidth = textWidth mt ts measured value.Length
            let maxScroll = max 0f (fullWidth - contentWidth)

            let focused =
                match element.Extra.TryFind ElementKeys.IsFocused with
                | Some(:? bool as value) -> value
                | _ -> false

            if focused then
                if caretOffset < (runtime ()).ScrollX then
                    (runtime ()).ScrollX <- caretOffset
                elif caretOffset > (runtime ()).ScrollX + contentWidth then
                    (runtime ()).ScrollX <- caretOffset - contentWidth

            (runtime ()).ScrollX <- max 0f (min maxScroll (runtime ()).ScrollX)

            (runtime ()).LastRect <- Some result.Rect
            (runtime ()).LastMeasure <- Some mt
            (runtime ()).LastStyle <- Some ts
            (runtime ()).LastPadding <- padding

            let invalid =
                match element.Extra.TryFind "controls.invalid" with
                | Some(:? bool as value) -> value
                | _ -> false

            let borderColor =
                if not enabled then theme.Input.DisabledText
                elif invalid then theme.Danger
                elif focused then theme.Input.FocusBorder
                elif pressed then theme.Input.FocusBorder
                elif hovered then theme.Input.HoverBorder
                else theme.Input.Border

            let backgroundColor =
                if enabled then
                    theme.Input.Background
                else
                    theme.Input.DisabledBackground

            canvas.DrawRoundedRect(
                result.Rect,
                theme.Input.Radius,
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

            let originX = contentLeft - (runtime ()).ScrollX

            Editing.selection (runtime ()).Session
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
                    Some { Color = theme.Input.Selection },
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
            match (runtime ()).LastRect, (runtime ()).LastMeasure, (runtime ()).LastStyle with
            | Some rect, Some mt, Some style ->
                let value = displayValue (currentText ())
                let x = point.X - (rect.X + (runtime ()).LastPadding) + (runtime ()).ScrollX
                Some(columnAt mt style value x)
            | _ -> None

        let handlePointerDown (point: Point) =
            if isEnabled elem then
                columnAtPoint point
                |> Option.iter (fun column ->
                    (runtime ()).Session <- Editing.moveCaret false { Line = 0; Column = column } (runtime ()).Session
                    (runtime ()).PressedColumn <- Some column)

        let handlePointerMove (point: Point) =
            if isEnabled elem then
                match (runtime ()).PressedColumn with
                | Some _ ->
                    columnAtPoint point
                    |> Option.iter (fun column ->
                        (runtime ()).Session <-
                            Editing.moveCaret true { Line = 0; Column = column } (runtime ()).Session)
                | None -> ()

        let handlePointerUp (point: Point) =
            if isEnabled elem then
                handlePointerMove point

            (runtime ()).PressedColumn <- None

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
                if key = Key.Enter && not modifiers.Shift && submitHandler.IsSome then
                    submitHandler.Value()
                else
                    let selecting = modifiers.Shift

                    let updated =
                        match key with
                        | Key.Backspace when modifiers.Ctrl -> Editing.deleteWordLeft (runtime ()).Session
                        | Key.Backspace -> Editing.deleteBackward (runtime ()).Session
                        | Key.Delete when modifiers.Ctrl -> Editing.deleteWordRight (runtime ()).Session
                        | Key.Delete -> Editing.deleteForward (runtime ()).Session
                        | Key.ArrowLeft when modifiers.Ctrl -> Editing.moveWordLeft selecting (runtime ()).Session
                        | Key.ArrowLeft -> Editing.moveLeft selecting (runtime ()).Session
                        | Key.ArrowRight when modifiers.Ctrl -> Editing.moveWordRight selecting (runtime ()).Session
                        | Key.ArrowRight -> Editing.moveRight selecting (runtime ()).Session
                        | Key.Home when modifiers.Ctrl -> Editing.moveToDocumentStart selecting (runtime ()).Session
                        | Key.Home -> Editing.moveToLineStart selecting (runtime ()).Session
                        | Key.End when modifiers.Ctrl -> Editing.moveToDocumentEnd selecting (runtime ()).Session
                        | Key.End -> Editing.moveToLineEnd selecting (runtime ()).Session
                        | Key.KeyA when modifiers.Ctrl -> Editing.selectAll (runtime ()).Session
                        | _ -> (runtime ()).Session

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

        let enabled = isEnabled elem
        let masked = flag "controls.masked" elem

        { elem with
            Extra = extra
            Theme = forcedTheme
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
        |> Semantics.withDefaults
            { Semantics.Default with
                Role = Some Role.TextBox
                Name = if placeholder = "" then None else Some placeholder
                Value = if masked then None else Some text
                Invalid =
                    match elem.Extra.TryFind "controls.invalid" with
                    | Some(:? bool as value) -> value
                    | _ -> false }

    let create
        (theme: ExtendedTheme)
        (text: string)
        (placeholder: string)
        (props: Prop list)
        (onChanged: string -> unit)
        : Element =
        createCore (Some theme) text placeholder props onChanged

    /// Props-first form: the theme comes from the injected tree, never passed. Prefer this in
    /// new code; `create` stays for callers that already hold a theme value.
    let createInContext (text: string) (placeholder: string) (props: Prop list) (onChanged: string -> unit) : Element =
        createCore None text placeholder props onChanged
