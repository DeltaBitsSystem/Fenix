namespace Fenix.Controls

open Fenix.Core
open Fenix.Render
open Fenix.Layout
open Fenix.Dsl

module ListView =


    let create
        (theme: ExtendedTheme)
        (items: string list)
        (selectedIndex: int)
        (props: Prop list)
        (onSelected: int -> unit)
        : Element =
        let elem =
            { Element.Default with
                Kind = ListView
                Key = Some "listview" }

        let elem = List.fold (fun e p -> p e) elem props
        let extra = elem.Extra.Add(Keys.selectedindex, box selectedIndex)

        let renderCallback
            (canvas: ICanvas)
            (element: Element)
            (result: LayoutResult)
            (mt: string -> TextStyle -> TextMetrics)
            =
            let ts = element.TextStyle |> Option.defaultValue (toTextStyle theme.Text.Primary)
            canvas.DrawRect(result.Rect, Some { Color = theme.Surface }, None)
            let itemHeight = 32f
            let mutable y = result.Rect.Y

            for i = 0 to items.Length - 1 do
                let itemRect =
                    { X = result.Rect.X
                      Y = y
                      Width = result.Rect.Width
                      Height = itemHeight }

                let bg =
                    if i = selectedIndex then
                        { Color = theme.Accent.Subtle }
                    else
                        { Color = theme.Surface }

                canvas.DrawRect(itemRect, Some bg, None)
                let textSize = mt items.[i] ts

                canvas.DrawText(
                    items.[i],
                    { X = itemRect.X + 8f
                      Y = TextLayout.lineBaseline itemRect.Y itemHeight textSize },
                    ts
                )

                y <- y + itemHeight

        { elem with
            Extra = extra
            Theme = Some theme
            RenderCallback = Some renderCallback
            OnClick = Some(fun () -> ()) }
