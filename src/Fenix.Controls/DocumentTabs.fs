namespace Fenix.Controls

open Fenix.Core
open Fenix.Render
open Fenix.Layout
open Fenix.Dsl
open Fenix.Platform

type TabItem =
    { Id: string
      Title: string
      IsDirty: bool
      IsCloseable: bool }

module DocumentTabs =
    let private tabHeight = 36f
    let private closeBtnSize = 16f
    let private closeBtnPadding = 4f
    let private dirtyDotSize = 6f
    let private newTabWidth = 32f

    type HitTarget =
        | TabHit of string
        | CloseHit of string
        | NewTabHit

    type TabLayout =
        { Tab: TabItem
          Rect: Rect
          CloseRect: Rect option }

    let private dimensionOr (fallback: float32) (dimension: Dim option) =
        match dimension with
        | Some(Dim.Px value) when value > 0f -> value
        | _ -> fallback

    let private defaultRect (element: Element) =
        { X = 0f
          Y = 0f
          Width = dimensionOr 600f element.Style.Width
          Height = dimensionOr tabHeight element.Style.Height }

    let closeButtonRect (tabRect: Rect) : Rect =
        let size = closeBtnSize + closeBtnPadding * 2f

        { X = tabRect.X + tabRect.Width - size
          Y = tabRect.Y + (tabHeight - size) / 2f
          Width = size
          Height = size }

    let layoutTabs
        (bounds: Rect)
        (measureText: string -> TextStyle -> TextMetrics)
        (style: TextStyle)
        (tabs: TabItem list)
        : TabLayout list =
        let mutable x = bounds.X

        [ for tab in tabs do
              let titleMetrics = measureText tab.Title style
              let textWidth = titleMetrics.Width

              let closeSpace =
                  if tab.IsCloseable then
                      closeBtnSize + closeBtnPadding * 2f
                  else
                      0f

              let dirtySpace = if tab.IsDirty then dirtyDotSize + 4f else 0f
              let tabWidth = max 80f (textWidth + closeSpace + dirtySpace + 16f)

              let tabRect =
                  { X = x
                    Y = bounds.Y
                    Width = tabWidth
                    Height = tabHeight }

              let closeRect =
                  if tab.IsCloseable then
                      Some(closeButtonRect tabRect)
                  else
                      None

              x <- x + tabWidth

              { Tab = tab
                Rect = tabRect
                CloseRect = closeRect } ]

    let newTabRect (bounds: Rect) (layouts: TabLayout list) : Rect =
        let x =
            layouts
            |> List.tryLast
            |> Option.map (fun layout -> layout.Rect.X + layout.Rect.Width)
            |> Option.defaultValue bounds.X

        { X = x
          Y = bounds.Y
          Width = newTabWidth
          Height = tabHeight }

    let hitTest (bounds: Rect) (layouts: TabLayout list) (point: Point) : HitTarget option =
        if not (bounds.Contains point) then
            None
        elif (newTabRect bounds layouts).Contains point then
            Some NewTabHit
        else
            layouts
            |> List.tryPick (fun layout ->
                match layout.CloseRect with
                | Some closeRect when closeRect.Contains point -> Some(CloseHit layout.Tab.Id)
                | _ when layout.Rect.Contains point -> Some(TabHit layout.Tab.Id)
                | _ -> None)

    let private approximateMeasure (text: string) (style: TextStyle) : TextMetrics =
        { Width = float32 text.Length * style.Size * 0.6f
          Height = style.Size
          Baseline = style.Size * 0.8f }

    let create
        (theme: ExtendedTheme)
        (tabs: TabItem list)
        (activeTabId: string)
        (props: Prop list)
        (onTabClick: string -> unit)
        (onCloseTab: string -> unit)
        (onNewTab: unit -> unit)
        : Element =
        let elem =
            { Element.Default with
                Kind = Custom "DocumentTabs"
                Style =
                    { LayoutProps.Default with
                        Height = Some(Dim.Px tabHeight) }
                Key = Some "documentTabs" }

        let elem = List.fold (fun e p -> p e) elem props
        let extra = elem.Extra.Add(Keys.activeTabIndex, box activeTabId)

        let textStyle =
            elem.TextStyle |> Option.defaultValue (toTextStyle theme.Text.Secondary)

        let mutable renderedRect: Rect option = None
        let mutable renderedLayouts: TabLayout list option = None
        let mutable pending: HitTarget option = None

        let bounds () =
            renderedRect |> Option.defaultValue (defaultRect elem)

        let layouts () =
            renderedLayouts
            |> Option.defaultWith (fun () -> layoutTabs (bounds ()) approximateMeasure textStyle tabs)

        let renderCallback
            (canvas: ICanvas)
            (element: Element)
            (result: LayoutResult)
            (mt: string -> TextStyle -> TextMetrics)
            =
            let rect = result.Rect
            renderedRect <- Some rect
            let ts = element.TextStyle |> Option.defaultValue (toTextStyle theme.Text.Secondary)

            let activeTs =
                { ts with
                    Color = theme.Text.Primary.Color
                    Bold = true }

            let inactiveTs =
                { ts with
                    Color = theme.Text.Secondary.Color }

            let closeTs =
                { ts with
                    Size = 10f
                    Color = theme.Text.Secondary.Color }

            let tabLayouts = layoutTabs rect mt ts tabs
            renderedLayouts <- Some tabLayouts

            canvas.DrawRect(
                { X = rect.X
                  Y = rect.Y
                  Width = rect.Width
                  Height = tabHeight },
                Some { Color = theme.Surface },
                None
            )

            for layout in tabLayouts do
                let tab = layout.Tab
                let tabRect = layout.Rect
                let isActive = tab.Id = activeTabId
                let bgColor = if isActive then theme.Background else theme.Surface
                canvas.DrawRect(tabRect, Some { Color = bgColor }, None)

                let dirtySpace = if tab.IsDirty then dirtyDotSize + 4f else 0f
                let textX = tabRect.X + 8f + dirtySpace
                let displayTs = if isActive then activeTs else inactiveTs
                let displayMetrics = mt tab.Title displayTs

                canvas.DrawText(
                    tab.Title,
                    { X = textX
                      Y = TextLayout.lineBaseline tabRect.Y tabHeight displayMetrics },
                    displayTs
                )

                if isActive then
                    canvas.DrawRect(
                        { X = tabRect.X
                          Y = tabRect.Y + tabHeight - 2f
                          Width = tabRect.Width
                          Height = 2f },
                        Some { Color = theme.Accent.Primary },
                        None
                    )

                let mutable contentX = tabRect.X + 8f

                if tab.IsDirty then
                    let dotX = contentX + dirtyDotSize / 2f
                    let dotY = tabRect.Y + tabHeight / 2f

                    canvas.DrawRoundedRect(
                        { X = contentX
                          Y = dotY - dirtyDotSize / 2f
                          Width = dirtyDotSize
                          Height = dirtyDotSize },
                        dirtyDotSize / 2f,
                        Some { Color = theme.Warning },
                        None
                    )

                    contentX <- contentX + dirtyDotSize + 4f

                match layout.CloseRect with
                | Some closeRect ->
                    let buttonRect =
                        { X = closeRect.X + closeBtnPadding
                          Y = closeRect.Y + closeBtnPadding
                          Width = closeBtnSize
                          Height = closeBtnSize }

                    let closeMetrics = mt "x" closeTs

                    canvas.DrawText(
                        "x",
                        { X = buttonRect.X + 3f
                          Y = TextLayout.centeredBaseline buttonRect closeMetrics },
                        closeTs
                    )
                | None -> ()

            let addRect = newTabRect rect tabLayouts
            let newTabMetrics = mt "+" ts

            canvas.DrawText(
                "+",
                { X = addRect.X + (newTabWidth - newTabMetrics.Width) / 2f
                  Y = TextLayout.centeredBaseline addRect newTabMetrics },
                ts
            )

            canvas.DrawLine(
                { X = rect.X
                  Y = rect.Y + tabHeight - 1f },
                { X = rect.X + rect.Width
                  Y = rect.Y + tabHeight - 1f },
                { Width = 1f
                  Color = theme.Border.Default }
            )

        let handlePointerDown (point: Point) =
            pending <- hitTest (bounds ()) (layouts ()) point

        let handleClick () =
            match pending with
            | Some(TabHit id) ->
                pending <- None
                onTabClick id
            | Some(CloseHit id) ->
                pending <- None
                onCloseTab id
            | Some NewTabHit ->
                pending <- None
                onNewTab ()
            | None -> ()

        { elem with
            Extra = extra
            Theme = Some theme
            RenderCallback = Some renderCallback
            OnClick = Some handleClick
            OnPointerDown = Some handlePointerDown
            OnKeyDown =
                Some(fun key _ ->
                    let activeIndex = tabs |> List.tryFindIndex (fun tab -> tab.Id = activeTabId)

                    match key, activeIndex with
                    | ArrowLeft, Some index when index > 0 -> onTabClick tabs.[index - 1].Id
                    | ArrowRight, Some index when index < tabs.Length - 1 -> onTabClick tabs.[index + 1].Id
                    | _ -> ()) }
        |> Accessibility.focusable true
        |> Semantics.withDefaults
            { Semantics.Default with
                Role = Some Role.TabList
                Items =
                    tabs
                    |> List.map (fun tab ->
                        { Semantics.item (if tab.IsDirty then tab.Title + " (modified)" else tab.Title) with
                            Selected = (tab.Id = activeTabId) }) }
