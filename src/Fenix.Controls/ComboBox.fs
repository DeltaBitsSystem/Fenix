namespace Fenix.Controls

open Fenix.Core
open Fenix.Render
open Fenix.Layout
open Fenix.Dsl

module ComboBox =


    let create
        (theme: ExtendedTheme)
        (items: string list)
        (selectedIndex: int)
        (props: Prop list)
        (onChanged: int -> unit)
        : Element =
        let elem =
            { Element.Default with
                Kind = ComboBox
                Key = Some("combo." + string selectedIndex) }

        let elem = List.fold (fun e p -> p e) elem props

        let extra =
            elem.Extra
            |> fun m -> m.Add(Keys.selectedindex, box selectedIndex)
            |> fun m -> m.Add(Keys.isOpen, box false)

        let renderCallback
            (canvas: ICanvas)
            (element: Element)
            (result: LayoutResult)
            (mt: string -> TextStyle -> TextMetrics)
            =
            let ts = element.TextStyle |> Option.defaultValue (toTextStyle theme.Text.Primary)

            let displayText =
                if selectedIndex >= 0 && selectedIndex < items.Length then
                    items.[selectedIndex]
                else
                    ""

            canvas.DrawRoundedRect(
                result.Rect,
                theme.CornerRadius,
                Some { Color = theme.Input.Background },
                Some
                    { Width = theme.BorderWidth
                      Color = theme.Border.Default }
            )

            let textSize = mt displayText ts

            canvas.DrawText(
                displayText,
                { X = result.Rect.X + 8f
                  Y = TextLayout.centeredBaseline result.Rect textSize },
                ts
            )

            let arrowX = result.Rect.X + result.Rect.Width - 20f
            let arrowTs = { ts with Size = 12f }
            let arrowMetrics = mt "v" arrowTs

            canvas.DrawText(
                "v",
                { X = arrowX
                  Y = TextLayout.centeredBaseline result.Rect arrowMetrics },
                arrowTs
            )

            let isOpen =
                element.Extra.TryFind(Keys.isOpen)
                |> Option.map (fun v -> v :?> bool)
                |> Option.defaultValue false

            if isOpen then
                let itemHeight = 28f
                let mutable y = result.Rect.Y + result.Rect.Height

                for i = 0 to items.Length - 1 do
                    let itemRect =
                        { X = result.Rect.X
                          Y = y
                          Width = result.Rect.Width
                          Height = itemHeight }

                    let bg =
                        if i = selectedIndex then
                            { Color = theme.Accent.Primary }
                        else
                            { Color = theme.SurfaceRaised }

                    canvas.DrawRect(itemRect, Some bg, None)
                    let itemTextSize = mt items.[i] ts

                    canvas.DrawText(
                        items.[i],
                        { X = itemRect.X + 8f
                          Y = TextLayout.lineBaseline itemRect.Y itemHeight itemTextSize },
                        ts
                    )

                    y <- y + itemHeight

        { elem with
            Extra = extra
            Theme = Some theme
            RenderCallback = Some renderCallback
            OnClick =
                Some(fun () ->
                    let isOpen =
                        elem.Extra.TryFind(Keys.isOpen)
                        |> Option.map (fun v -> v :?> bool)
                        |> Option.defaultValue false

                    elem.Extra.Add(Keys.isOpen, box (not isOpen)) |> ignore) }
