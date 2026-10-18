namespace Fenix.Controls

open Fenix.Core
open Fenix.Render
open Fenix.Layout
open Fenix.Dsl

module TextInput =


    let create
        (theme: ExtendedTheme)
        (text: string)
        (placeholder: string)
        (props: Prop list)
        (onChanged: string -> unit)
        : Element =
        let elem =
            { Element.Default with
                Kind = TextInput
                Text = Some text
                Key = Some("textInput." + text) }

        let elem = List.fold (fun e p -> p e) elem props

        let extra =
            elem.Extra
            |> fun m -> m.Add(Keys.caretPos, box 0)
            |> fun m -> m.Add(Keys.selectionStart, box 0)
            |> fun m -> m.Add(Keys.selectionEnd, box 0)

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

            let caretPos =
                element.Extra.TryFind(Keys.caretPos)
                |> Option.map (fun v -> v :?> int)
                |> Option.defaultValue 0

            let beforeCaret = displayText.Substring(0, min caretPos displayText.Length)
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
            if newText = "\b" then
                if text.Length > 0 then
                    onChanged (text.Substring(0, text.Length - 1))
            else
                onChanged (text + newText)

        { elem with
            Extra = extra
            Theme = Some theme
            OnTextChanged = Some handleText
            RenderCallback = Some renderCallback
            OnFocus = Some(fun () -> ())
            OnBlur = Some(fun () -> ()) }
