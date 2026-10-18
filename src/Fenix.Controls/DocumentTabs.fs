namespace Fenix.Controls

open Fenix.Core
open Fenix.Render
open Fenix.Layout
open Fenix.Dsl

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
                Key = Some "documentTabs" }

        let elem = List.fold (fun e p -> p e) elem props
        let extra = elem.Extra |> fun m -> m.Add(Keys.activeTabIndex, box activeTabId)

        let renderCallback
            (canvas: ICanvas)
            (element: Element)
            (result: LayoutResult)
            (mt: string -> TextStyle -> TextMetrics)
            =
            let rect = result.Rect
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

            canvas.DrawRect(
                { X = rect.X
                  Y = rect.Y
                  Width = rect.Width
                  Height = tabHeight },
                Some { Color = theme.Surface },
                None
            )

            canvas.DrawLine(
                { X = rect.X
                  Y = rect.Y + tabHeight - 1f },
                { X = rect.X + rect.Width
                  Y = rect.Y + tabHeight - 1f },
                { Width = 1f
                  Color = theme.Border.Default }
            )

            let mutable x = rect.X

            for tab in tabs do
                let titleMetrics = mt tab.Title ts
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
                      Y = rect.Y
                      Width = tabWidth
                      Height = tabHeight }

                let isActive = tab.Id = activeTabId
                let bgColor = if isActive then theme.Background else theme.Surface
                canvas.DrawRect(tabRect, Some { Color = bgColor }, None)

                let textX = x + 8f + dirtySpace
                let displayTs = if isActive then activeTs else inactiveTs
                let displayMetrics = mt tab.Title displayTs

                canvas.DrawText(
                    tab.Title,
                    { X = textX
                      Y = TextLayout.lineBaseline rect.Y tabHeight displayMetrics },
                    displayTs
                )

                if isActive then
                    canvas.DrawRect(
                        { X = x
                          Y = rect.Y + tabHeight - 2f
                          Width = tabWidth
                          Height = 2f },
                        Some { Color = theme.Accent.Primary },
                        None
                    )

                let mutable contentX = x + 8f

                if tab.IsDirty then
                    let dotX = contentX + dirtyDotSize / 2f
                    let dotY = rect.Y + tabHeight / 2f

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

                if tab.IsCloseable then
                    let btnX = x + tabWidth - closeBtnSize - closeBtnPadding
                    let btnY = rect.Y + (tabHeight - closeBtnSize) / 2f
                    let closeMetrics = mt "x" closeTs

                    canvas.DrawText(
                        "x",
                        { X = btnX + 3f
                          Y =
                            TextLayout.centeredBaseline
                                { X = btnX
                                  Y = btnY
                                  Width = closeBtnSize
                                  Height = closeBtnSize }
                                closeMetrics },
                        closeTs
                    )

                x <- x + tabWidth

            let newTabRect =
                { X = x
                  Y = rect.Y
                  Width = newTabWidth
                  Height = tabHeight }

            let newTabMetrics = mt "+" ts

            canvas.DrawText(
                "+",
                { X = x + (newTabWidth - newTabMetrics.Width) / 2f
                  Y = TextLayout.centeredBaseline newTabRect newTabMetrics },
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

        let handleClick () =
            let activeId =
                elem.Extra.TryFind(Keys.activeTabIndex)
                |> Option.map (fun v -> v :?> string)
                |> Option.defaultValue ""

            let activeIdx =
                tabs |> List.tryFindIndex (fun t -> t.Id = activeId) |> Option.defaultValue 0

            let newIdx = (activeIdx + 1) % max 1 tabs.Length

            if tabs.Length > 0 then
                onTabClick tabs.[newIdx].Id

        { elem with
            Extra = extra
            Theme = Some theme
            RenderCallback = Some renderCallback
            OnClick = Some handleClick }
