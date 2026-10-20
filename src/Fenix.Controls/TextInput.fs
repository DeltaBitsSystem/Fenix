namespace Fenix.Controls

open Fenix.Core
open Fenix.Render
open Fenix.Layout
open Fenix.Dsl
open Fenix.Platform
open Fenix.Controls.Editor

module TextInput =


    let create
        (theme: ExtendedTheme)
        (text: string)
        (placeholder: string)
        (props: Prop list)
        (onChanged: string -> unit)
        : Element =
        let mutable session = Editing.ofText text

        let defaultKey =
            if System.String.IsNullOrEmpty placeholder then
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
            elem.Extra
            |> fun m -> m.Add(Keys.caretPos, box session.Caret.Column)
            |> fun m -> m.Add(Keys.selectionStart, box selectionStart.Column)
            |> fun m -> m.Add(Keys.selectionEnd, box session.Caret.Column)

        let renderCallback
            (canvas: ICanvas)
            (element: Element)
            (result: LayoutResult)
            (mt: string -> TextStyle -> TextMetrics)
            =
            let ts = element.TextStyle |> Option.defaultValue (toTextStyle theme.Text.Primary)

            let displayText =
                if System.String.IsNullOrEmpty(text) then
                    placeholder
                else
                    text

            let textColor =
                if System.String.IsNullOrEmpty(text) then
                    { ts with
                        Color = theme.Input.Placeholder }
                else
                    ts

            let textSize = mt displayText textColor
            let x = result.Rect.X + 8f
            let baseline = TextLayout.centeredBaseline result.Rect textSize

            canvas.DrawRoundedRect(
                result.Rect,
                theme.CornerRadius,
                Some { Color = theme.Input.Background },
                Some
                    { Width = theme.BorderWidth
                      Color = theme.Border.Default }
            )

            canvas.DrawText(displayText, { X = x; Y = baseline }, textColor)

            let caretPos = min session.Caret.Column displayText.Length
            let beforeCaret = displayText.Substring(0, caretPos)
            let caretWidth = mt beforeCaret textColor
            let caretX = x + caretWidth.Width
            let textTop = baseline - textSize.Baseline

            canvas.DrawLine(
                { X = caretX; Y = textTop },
                { X = caretX
                  Y = textTop + textSize.Height },
                { Width = 1f
                  Color = theme.Input.Caret }
            )

        let handleText (newText: string) =
            let updated =
                if newText = "\b" then
                    Editing.deleteBackward session
                else
                    Editing.insertText newText session

            let current = Editing.text session

            if Editing.text updated <> current then
                session <- updated
                onChanged (Editing.text updated)

        let handleKey (key: Key) (modifiers: KeyModifiers) =
            let selecting = modifiers.Shift

            let updated =
                match key with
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

            if updated.Caret <> session.Caret || updated.Anchor <> session.Anchor then
                session <- updated

        let copyText () =
            match Editing.copy session with
            | Some payload, _ -> payload.Text
            | None, _ -> ""

        let cutText () =
            match Editing.cut session with
            | Some payload, updated ->
                session <- updated
                onChanged (Editing.text updated)
                payload.Text
            | None, _ -> ""

        let pasteText (value: string) =
            let updated = Editing.pasteText value session

            if Editing.text updated <> Editing.text session then
                session <- updated
                onChanged (Editing.text updated)

        { elem with
            Extra = extra
            Theme = Some theme
            OnTextChanged = Some handleText
            OnKeyDown = Some handleKey
            OnCopy = Some copyText
            OnCut = Some cutText
            OnPaste = Some pasteText
            RenderCallback = Some renderCallback
            OnFocus = Some(fun () -> ())
            OnBlur = Some(fun () -> ()) }
