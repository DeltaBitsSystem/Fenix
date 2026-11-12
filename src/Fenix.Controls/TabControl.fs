namespace Fenix.Controls

open Fenix.Core
open Fenix.Render
open Fenix.Layout
open Fenix.Dsl
open Fenix.Platform

module TabControl =
    let tabHeight = 36f

    let private dimensionOr (fallback: float32) (dimension: Dim option) =
        match dimension with
        | Some(Dim.Px value) when value > 0f -> value
        | _ -> fallback

    let private defaultRect (element: Element) =
        { X = 0f
          Y = 0f
          Width = dimensionOr 400f element.Style.Width
          Height = dimensionOr 200f element.Style.Height }

    let tabHeaderRect (bounds: Rect) (tabCount: int) (index: int) : Rect option =
        if tabCount <= 0 || index < 0 || index >= tabCount || bounds.Width <= 0f then
            None
        else
            let tabWidth = bounds.Width / float32 tabCount

            Some
                { X = bounds.X + tabWidth * float32 index
                  Y = bounds.Y
                  Width = tabWidth
                  Height = tabHeight }

    let tabAt (bounds: Rect) (tabCount: int) (point: Point) : int option =
        if tabCount <= 0 || bounds.Width <= 0f then
            None
        elif point.Y < bounds.Y || point.Y >= bounds.Y + tabHeight then
            None
        else
            let tabWidth = bounds.Width / float32 tabCount
            let offset = point.X - bounds.X

            if offset < 0f || offset >= bounds.Width then
                None
            else
                let index = int (offset / tabWidth)

                if index >= 0 && index < tabCount then Some index else None

    let tabKey (controlKey: string) (index: int) = controlKey + ".tab." + string index

    let create
        (theme: ExtendedTheme)
        (tabs: (string * Element) list)
        (activeIndex: int)
        (props: Prop list)
        (onTabChanged: int -> unit)
        : Element =
        let elem =
            { Element.Default with
                Kind = TabControl
                Style =
                    { LayoutProps.Default with
                        Direction = Direction.Column }
                Key = Some "tabs" }

        let elem = List.fold (fun e p -> p e) elem props

        let elem =
            { elem with
                Style =
                    { elem.Style with
                        Padding =
                            { elem.Style.Padding with
                                Top = elem.Style.Padding.Top + tabHeight } } }

        let extra = elem.Extra.Add(Keys.activeTabIndex, box activeIndex)
        let controlKey = elem.Key |> Option.defaultValue "tabs"
        let mutable renderedRect: Rect option = None
        let mutable pendingIndex: int option = None

        let pageAt index =
            tabs
            |> List.tryItem index
            |> Option.map snd
            |> Option.map (fun page ->
                { page with
                    Key = page.Key |> Option.orElse (Some(tabKey controlKey index))
                    Style =
                        { page.Style with
                            Grow = if page.Style.Grow <= 0f then 1f else page.Style.Grow } })

        let children = pageAt activeIndex |> Option.toList

        let bounds () =
            renderedRect |> Option.defaultValue (defaultRect elem)

        let renderCallback
            (canvas: ICanvas)
            (element: Element)
            (result: LayoutResult)
            (mt: string -> TextStyle -> TextMetrics)
            =
            renderedRect <- Some result.Rect
            let ts = element.TextStyle |> Option.defaultValue (toTextStyle theme.Text.Primary)
            let tabCount = tabs.Length

            for i = 0 to tabCount - 1 do
                match tabHeaderRect result.Rect tabCount i with
                | Some headerRect ->
                    let active = i = activeIndex

                    let bg =
                        if active then
                            { Color = theme.Tab.Selected.Background }
                        else
                            { Color = theme.Surface }

                    canvas.DrawRect(headerRect, Some bg, None)
                    let label = fst tabs.[i]

                    let headerStyle =
                        if active then
                            { ts with
                                Color = theme.Tab.Selected.Foreground }
                        else
                            { ts with
                                Color = theme.Tab.Normal.Foreground }

                    let headerTextSize = mt label headerStyle

                    canvas.DrawText(
                        label,
                        { X = headerRect.X + (headerRect.Width - headerTextSize.Width) / 2f
                          Y = TextLayout.centeredBaseline headerRect headerTextSize },
                        headerStyle
                    )
                | None -> ()

            match element.Children with
            | child :: _ when result.Children.Length > 0 -> Paint.paint mt canvas child result.Children.[0]
            | _ -> ()

        let handlePointerDown (point: Point) =
            pendingIndex <- tabAt (bounds ()) tabs.Length point

        let handleClick () =
            match pendingIndex with
            | Some index when index >= 0 && index < tabs.Length && index <> activeIndex ->
                pendingIndex <- None
                onTabChanged index
            | _ -> pendingIndex <- None

        { elem with
            Children = children
            Extra = extra
            Theme = Some theme
            RenderCallback = Some renderCallback
            OnClick = Some handleClick
            OnPointerDown = Some handlePointerDown
            OnKeyDown =
                Some(fun key _ ->
                    match key with
                    | ArrowLeft when activeIndex > 0 -> onTabChanged (activeIndex - 1)
                    | ArrowRight when activeIndex < tabs.Length - 1 -> onTabChanged (activeIndex + 1)
                    | _ -> ()) }
        |> Accessibility.focusable true
        |> Semantics.withDefaults
            { Semantics.Default with
                Role = Some Role.TabList
                Items =
                    tabs
                    |> List.mapi (fun index (label, _) ->
                        { Semantics.item label with
                            Selected = (index = activeIndex) }) }
