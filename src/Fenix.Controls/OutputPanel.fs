namespace Fenix.Controls

open Fenix.Core
open Fenix.Render
open Fenix.Layout
open Fenix.Dsl

type OutputKind =
    | Info
    | Warning
    | Error
    | Build
    | Debug

type OutputMessage =
    { Timestamp: string
      Kind: OutputKind
      Text: string }

module OutputPanel =
    let private headerHeight = 32f
    let private lineHeight = 22f
    let private iconWidth = 16f

    let private kindColor (theme: ExtendedTheme) (kind: OutputKind) =
        match kind with
        | Info -> theme.Text.Secondary.Color
        | Warning -> theme.Warning
        | Error -> theme.Danger
        | Build -> theme.Success
        | Debug -> theme.Accent.Primary

    let private kindIcon (kind: OutputKind) =
        match kind with
        | Info -> "i"
        | Warning -> "!"
        | Error -> "x"
        | Build -> ">"
        | Debug -> "?"

    let create
        (theme: ExtendedTheme)
        (messages: OutputMessage list)
        (props: Prop list)
        (onClear: unit -> unit)
        : Element =
        let elem =
            { Element.Default with
                Kind = Custom "OutputPanel"
                Key = Some "outputPanel" }

        let elem = List.fold (fun e p -> p e) elem props
        let extra = elem.Extra |> fun m -> m.Add(Keys.outputScrollY, box 0f)

        let renderCallback
            (canvas: ICanvas)
            (element: Element)
            (result: LayoutResult)
            (mt: string -> TextStyle -> TextMetrics)
            =
            let rect = result.Rect

            let headerTs =
                { toTextStyle theme.Text.Primary with
                    Bold = true
                    Size = 13f }

            let monoTs =
                { FontFamily = "Consolas, Courier New, monospace"
                  Size = 12f
                  Color = theme.Text.Secondary.Color
                  Bold = false
                  Italic = false }
                : TextStyle

            let clearTs = { monoTs with Size = 11f }

            canvas.DrawRect(
                { X = rect.X
                  Y = rect.Y
                  Width = rect.Width
                  Height = headerHeight },
                Some { Color = theme.Surface },
                None
            )

            let headerMetrics = mt "Output" headerTs

            canvas.DrawText(
                "Output",
                { X = rect.X + 8f
                  Y = TextLayout.lineBaseline rect.Y headerHeight headerMetrics },
                headerTs
            )

            let clearText = "Clear"
            let clearMetrics = mt clearText clearTs

            canvas.DrawText(
                clearText,
                { X = rect.X + rect.Width - clearMetrics.Width - 8f
                  Y = TextLayout.lineBaseline rect.Y headerHeight clearMetrics },
                clearTs
            )

            canvas.DrawLine(
                { X = rect.X
                  Y = rect.Y + headerHeight - 1f },
                { X = rect.X + rect.Width
                  Y = rect.Y + headerHeight - 1f },
                { Width = 1f
                  Color = theme.Border.Default }
            )

            canvas.PushClip(
                { X = rect.X
                  Y = rect.Y + headerHeight
                  Width = rect.Width
                  Height = rect.Height - headerHeight }
            )

            let scrollY =
                element.Extra.TryFind(Keys.outputScrollY)
                |> Option.map (fun v -> v :?> float32)
                |> Option.defaultValue 0f

            let contentY = rect.Y + headerHeight - scrollY
            let mutable y = contentY

            for msg in messages do
                if y + lineHeight > rect.Y + headerHeight - lineHeight then
                    let color = kindColor theme msg.Kind

                    let iconTs =
                        { monoTs with
                            Color = color
                            Bold = true }

                    let iconMetrics = mt (kindIcon msg.Kind) iconTs

                    canvas.DrawText(
                        kindIcon msg.Kind,
                        { X = rect.X + 8f
                          Y = TextLayout.lineBaseline y lineHeight iconMetrics },
                        iconTs
                    )

                    let tsMetrics = mt msg.Timestamp monoTs

                    let timestampTs =
                        { monoTs with
                            Color = theme.Text.Secondary.Color }

                    let timestampMetrics = mt msg.Timestamp timestampTs

                    canvas.DrawText(
                        msg.Timestamp,
                        { X = rect.X + iconWidth + 8f
                          Y = TextLayout.lineBaseline y lineHeight timestampMetrics },
                        timestampTs
                    )

                    let msgTs =
                        { monoTs with
                            Color = kindColor theme msg.Kind }

                    let messageMetrics = mt msg.Text msgTs

                    canvas.DrawText(
                        msg.Text,
                        { X = rect.X + iconWidth + tsMetrics.Width + 16f
                          Y = TextLayout.lineBaseline y lineHeight messageMetrics },
                        msgTs
                    )

                y <- y + lineHeight

            canvas.PopClip()

        let handleClear () = onClear ()

        { elem with
            Extra = extra
            Theme = Some theme
            RenderCallback = Some renderCallback
            OnClick = Some handleClear
            OnScroll =
                Some(fun delta ->
                    let currentY =
                        elem.Extra.TryFind(Keys.outputScrollY)
                        |> Option.map (fun v -> v :?> float32)
                        |> Option.defaultValue 0f

                    elem.Extra.Add(Keys.outputScrollY, box (currentY + delta)) |> ignore) }
