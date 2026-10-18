namespace Fenix.Controls

open Fenix.Core
open Fenix.Render
open Fenix.Layout
open Fenix.Dsl

module TabControl =


    let create
        (theme: ExtendedTheme)
        (tabs: (string * Element) list)
        (activeIndex: int)
        (props: Prop list)
        (onTabChanged: int -> unit)
        : Element =
        let children = tabs |> List.map snd

        let elem =
            { Element.Default with
                Kind = TabControl
                Children = children
                Key = Some("tabs." + string activeIndex) }

        let elem = List.fold (fun e p -> p e) elem props
        let extra = elem.Extra.Add(Keys.activeTabIndex, box activeIndex)

        let renderCallback
            (canvas: ICanvas)
            (element: Element)
            (result: LayoutResult)
            (mt: string -> TextStyle -> TextMetrics)
            =
            let ts = element.TextStyle |> Option.defaultValue (toTextStyle theme.Text.Primary)
            let tabHeight = 36f
            let tabWidth = result.Rect.Width / float32 tabs.Length

            for i = 0 to tabs.Length - 1 do
                let headerRect =
                    { X = result.Rect.X + tabWidth * float32 i
                      Y = result.Rect.Y
                      Width = tabWidth
                      Height = tabHeight }

                let bg =
                    if i = activeIndex then
                        { Color = theme.Accent.Primary }
                    else
                        { Color = theme.Surface }

                canvas.DrawRect(headerRect, Some bg, None)
                let label = fst tabs.[i]
                let headerTextSize = mt label ts

                canvas.DrawText(
                    label,
                    { X = headerRect.X + (tabWidth - headerTextSize.Width) / 2f
                      Y = TextLayout.centeredBaseline headerRect headerTextSize },
                    ts
                )

            if activeIndex >= 0 && activeIndex < result.Children.Length then
                Paint.paint mt canvas element.Children.[activeIndex] result.Children.[activeIndex]

        { elem with
            Extra = extra
            Theme = Some theme
            RenderCallback = Some renderCallback
            OnClick = Some(fun () -> ()) }
