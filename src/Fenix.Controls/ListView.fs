namespace Fenix.Controls

open Fenix.Core
open Fenix.Render
open Fenix.Layout
open Fenix.Dsl
open Fenix.Platform

module ListView =
    let rowHeight = 32f
    let virtualizationThreshold = 50
    let scrollbarWidth = 8f

    [<Sealed>]
    type private ListSlot() =
        member val Offset = 0f with get, set

    let maxScrollOffset (itemCount: int) (viewportHeight: float32) =
        max 0f (float32 itemCount * rowHeight - max 0f viewportHeight)

    let clampScrollOffset (itemCount: int) (viewportHeight: float32) (offset: float32) =
        max 0f (min (maxScrollOffset itemCount viewportHeight) offset)

    let scrollOffsetForDelta (itemCount: int) (viewportHeight: float32) (current: float32) (delta: float32) =
        clampScrollOffset itemCount viewportHeight (current - delta)

    let visibleRange (itemCount: int) (scrollOffset: float32) (viewportHeight: float32) : int * int =
        if itemCount <= 0 then
            0, 0
        else
            let offset = max 0f scrollOffset
            let visibleCount = max 1 (int (ceil (viewportHeight / rowHeight)))
            let start = min (itemCount - 1) (int (offset / rowHeight))
            start, min itemCount (start + visibleCount)

    let indexAt (bounds: Rect) (scrollOffset: float32) (itemCount: int) (point: Point) : int option =
        if
            itemCount <= 0
            || point.X < bounds.X
            || point.X > bounds.X + bounds.Width
            || point.Y < bounds.Y
            || point.Y > bounds.Y + bounds.Height
        then
            None
        else
            let localY = point.Y - bounds.Y + max 0f scrollOffset
            let index = int (localY / rowHeight)

            if localY >= 0f && index >= 0 && index < itemCount then
                Some index
            else
                None

    let scrollbarThumb (track: Rect) (itemCount: int) (scrollOffset: float32) (viewportHeight: float32) : Rect option =
        let contentHeight = float32 itemCount * rowHeight

        if itemCount <= 0 || viewportHeight <= 0f || contentHeight <= viewportHeight then
            None
        else
            let thumbHeight =
                min track.Height (max 24f (track.Height * viewportHeight / contentHeight))

            let travel = max 0f (track.Height - thumbHeight)
            let maxOffset = maxScrollOffset itemCount viewportHeight

            let ratio =
                if maxOffset > 0f then
                    max 0f (min 1f (scrollOffset / maxOffset))
                else
                    0f

            Some
                { X = track.X
                  Y = track.Y + travel * ratio
                  Width = track.Width
                  Height = thumbHeight }

    let private isEnabled (element: Element) =
        match element.Extra.TryFind "controls.isEnabled" with
        | Some(:? bool as enabled) -> enabled
        | _ -> true

    let private dimensionOr (fallback: float32) (dimension: Dim option) =
        match dimension with
        | Some(Dim.Px value) when value > 0f -> value
        | _ -> fallback

    let private defaultRect (element: Element) =
        { X = 0f
          Y = 0f
          Width = dimensionOr 200f element.Style.Width
          Height = dimensionOr 200f element.Style.Height }

    let create
        (theme: ExtendedTheme)
        (items: string list)
        (selectedIndex: int)
        (props: Prop list)
        (onSelected: int -> unit)
        : Element =
        let scrollbarWidth = theme.Scrollbar.Width
        let elem = { Element.Default with Kind = ListView }

        let elem = List.fold (fun e p -> p e) elem props
        let cell = StateCell("listview")
        let slot () = cell.GetOrCreate ListSlot
        let itemArray = Array.ofList items

        let extra =
            elem.Extra
            |> fun map -> map.Add(Keys.selectedindex, box selectedIndex)
            |> fun map -> map.Add(Keys.scrollY, box (slot ()).Offset)
            |> fun map -> map.Add(ElementKeys.StateBinder, ControlState.bindOf cell)

        let mutable currentSelected = selectedIndex
        let mutable renderedRect: Rect option = None

        let bounds () =
            renderedRect |> Option.defaultValue (defaultRect elem)

        let viewportHeight () = (bounds ()).Height

        let select (index: int) =
            if index >= 0 && index < itemArray.Length && index <> currentSelected then
                currentSelected <- index
                onSelected index

        let scrollTo offset =
            let next = clampScrollOffset itemArray.Length (viewportHeight ()) offset

            if next <> (slot ()).Offset then
                (slot ()).Offset <- next

        let renderCallback
            (canvas: ICanvas)
            (element: Element)
            (result: LayoutResult)
            (mt: string -> TextStyle -> TextMetrics)
            =
            renderedRect <- Some result.Rect

            let background = element.Background |> Option.defaultValue { Color = theme.Surface }

            canvas.DrawRect(result.Rect, Some background, element.Border)
            canvas.PushClip(result.Rect)

            (slot ()).Offset <- clampScrollOffset itemArray.Length result.Rect.Height (slot ()).Offset
            let currentOffset = (slot ()).Offset

            let ts = element.TextStyle |> Option.defaultValue (toTextStyle theme.Text.Primary)

            let startIndex, endIndex =
                if itemArray.Length <= virtualizationThreshold then
                    0, itemArray.Length
                else
                    visibleRange itemArray.Length currentOffset result.Rect.Height

            for index in startIndex .. endIndex - 1 do
                let itemTop = result.Rect.Y + float32 index * rowHeight - currentOffset

                let itemRect =
                    { X = result.Rect.X
                      Y = itemTop
                      Width = result.Rect.Width
                      Height = rowHeight }

                let itemBackground =
                    if index = currentSelected then
                        { Color = theme.Accent.Subtle }
                    else
                        background

                canvas.DrawRect(itemRect, Some itemBackground, None)

                let itemMetrics = mt itemArray.[index] ts

                canvas.DrawText(
                    itemArray.[index],
                    { X = itemRect.X + 8f
                      Y = TextLayout.lineBaseline itemRect.Y rowHeight itemMetrics },
                    ts
                )

            let track =
                { X = result.Rect.X + result.Rect.Width - scrollbarWidth
                  Y = result.Rect.Y
                  Width = scrollbarWidth
                  Height = result.Rect.Height }

            match scrollbarThumb track itemArray.Length currentOffset result.Rect.Height with
            | Some thumb ->
                canvas.DrawRoundedRect(track, theme.Scrollbar.Radius, Some { Color = theme.Scrollbar.Track }, None)

                canvas.DrawRoundedRect(thumb, theme.Scrollbar.Radius, Some { Color = theme.Scrollbar.Thumb }, None)
            | None -> ()

            element.Children
            |> List.iteri (fun index child ->
                if index < result.Children.Length then
                    Paint.paint mt canvas child result.Children.[index])

            canvas.PopClip()

        let handlePointerDown (point: Point) =
            if isEnabled elem then
                indexAt (bounds ()) (slot ()).Offset itemArray.Length point
                |> Option.iter select

        let handleKey (key: Key) (_modifiers: KeyModifiers) =
            if isEnabled elem then
                let next =
                    match key with
                    | ArrowDown -> Some(if currentSelected < 0 then 0 else currentSelected + 1)
                    | ArrowUp -> Some(if currentSelected <= 0 then 0 else currentSelected - 1)
                    | Home -> Some 0
                    | End -> Some(itemArray.Length - 1)
                    | _ -> None

                next
                |> Option.iter (fun index -> select (max 0 (min (itemArray.Length - 1) index)))

        let handleScroll (delta: float32) =
            if isEnabled elem then
                scrollTo ((slot ()).Offset - ScrollContainer.wheelPixels delta)

        let enabled = isEnabled elem

        { elem with
            Extra = extra
            Theme = Some theme
            RenderCallback = Some renderCallback
            OnClick =
                if enabled then
                    match elem.OnClick with
                    | Some handler -> Some handler
                    | None -> Some(fun () -> ())
                else
                    None
            OnFocus =
                if not enabled then
                    None
                else
                    match elem.OnFocus with
                    | Some handler -> Some handler
                    | None -> Some(fun () -> ())
            OnBlur =
                if not enabled then
                    None
                else
                    match elem.OnBlur with
                    | Some handler -> Some handler
                    | None -> Some(fun () -> ())
            OnPointerDown = Some handlePointerDown
            OnKeyDown = Some handleKey
            OnScroll = Some handleScroll }
        |> Semantics.withDefaults
            { Semantics.Default with
                Role = Some Role.List
                Items =
                    items
                    |> List.mapi (fun index label ->
                        { Semantics.item label with
                            Selected = (index = selectedIndex) }) }
