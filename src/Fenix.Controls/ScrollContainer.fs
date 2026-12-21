namespace Fenix.Controls

open System.Numerics
open Fenix.Core
open Fenix.Render
open Fenix.Layout
open Fenix.Dsl

module ScrollContainer =
    type private ScrollEntry =
        { OffsetX: float32
          OffsetY: float32
          ContentWidth: float32
          ContentHeight: float32
          ViewportWidth: float32
          ViewportHeight: float32 }

    [<Sealed>]
    type private ScrollSlot(initial: ScrollEntry) =
        member val Entry = initial with get, set
        member val Dragging = false with get, set
        member val DragStartY = 0f with get, set
        member val DragStartOffset = 0f with get, set

    let private scrollbarWidth = 8f
    let private scrollbarMargin = 2f
    let private minimumThumb = 24f
    let private thumbRadius = 3f

    /// One wheel notch arrives as a single unit from the platform. Treat it as
    /// a comfortable page step instead of a single pixel; precise trackpad
    /// deltas already come in pixels and pass through unchanged.
    let wheelStep = 56f

    let wheelPixels (delta: float32) =
        if abs delta <= 1.5f then delta * wheelStep else delta

    let maxOffset (contentExtent: float32) (viewportExtent: float32) = max 0f (contentExtent - viewportExtent)

    let clampOffset (offset: float32) (contentExtent: float32) (viewportExtent: float32) =
        max 0f (min offset (maxOffset contentExtent viewportExtent))

    let visibleRange (offset: float32) (viewportExtent: float32) (itemExtent: float32) (itemCount: int) =
        if itemCount <= 0 || itemExtent <= 0f || viewportExtent <= 0f then
            (0, 0)
        else
            let contentExtent = itemExtent * float32 itemCount
            let top = clampOffset offset contentExtent viewportExtent
            let bottom = min contentExtent (top + viewportExtent)
            let first = max 0 (min itemCount (int (floor (top / itemExtent))))
            let last = max first (min itemCount (int (ceil (bottom / itemExtent))))
            (first, last)

    let scrollbarThumb (track: Rect) (offset: float32) (contentExtent: float32) (viewportExtent: float32) =
        if contentExtent <= viewportExtent || track.Width <= 0f || track.Height <= 0f then
            None
        else
            let ratio = viewportExtent / contentExtent
            let height = min track.Height (max minimumThumb (track.Height * ratio))
            let maximum = maxOffset contentExtent viewportExtent
            let travel = max 0f (track.Height - height)

            let position =
                if maximum <= 0f then
                    0f
                else
                    clampOffset offset contentExtent viewportExtent / maximum

            Some
                { X = track.X
                  Y = track.Y + travel * position
                  Width = track.Width
                  Height = height }

    let private scrollbarTrack (rect: Rect) =
        { X = rect.X + rect.Width - scrollbarWidth - scrollbarMargin
          Y = rect.Y + scrollbarMargin
          Width = scrollbarWidth
          Height = max 0f (rect.Height - scrollbarMargin * 2f) }

    let private paintedContentExtent (rect: Rect) (result: LayoutResult) =
        let padding = result.Node.Layout.Padding

        result.Children
        |> Array.fold
            (fun (width, height) child ->
                (max width (child.Rect.Right - rect.X + padding.Right),
                 max height (child.Rect.Bottom - rect.Y + padding.Bottom)))
            (0f, 0f)

    let private readFloat (key: string) (extra: Map<string, obj>) =
        match extra.TryFind key with
        | Some(:? float32 as value) -> value
        | _ -> 0f

    let create (props: Prop list) (children: Element list) : Element =
        let baseElem =
            { Element.Default with
                Kind = ScrollContainer
                Children = children
                Style =
                    { Element.Default.Style with
                        Direction = Direction.Column
                        Overflow = Overflow.Scroll } }

        let configured = List.fold (fun e p -> p e) baseElem props
        let cell = StateCell("scrollContainer")
        let initialX = readFloat Keys.scrollX configured.Extra
        let initialY = readFloat Keys.scrollY configured.Extra

        let initial =
            { OffsetX = initialX
              OffsetY = initialY
              ContentWidth = 0f
              ContentHeight = 0f
              ViewportWidth = 0f
              ViewportHeight = 0f }

        let slot () =
            cell.GetOrCreate(fun () -> ScrollSlot initial)

        let current = (slot ()).Entry
        let mutable renderedRect: Rect option = None

        let scrollbarGeometry () =
            match renderedRect with
            | None -> None
            | Some rect ->
                let entry = (slot ()).Entry
                let track = scrollbarTrack rect

                scrollbarThumb track entry.OffsetY entry.ContentHeight entry.ViewportHeight
                |> Option.map (fun thumb -> track, thumb)

        let scrollbarContains (point: Point) =
            match scrollbarGeometry () with
            | Some(track, _) -> track.Contains point
            | None -> false

        let beginScrollbar (point: Point) =
            match scrollbarGeometry () with
            | None -> ()
            | Some(track, thumb) ->
                let target = (slot ()).Entry

                if thumb.Contains point then
                    let dragged = slot ()
                    dragged.Dragging <- true
                    dragged.DragStartY <- point.Y
                    dragged.DragStartOffset <- target.OffsetY
                elif track.Contains point then
                    let direction = if point.Y < thumb.Y then -1f else 1f
                    let next = target.OffsetY + direction * target.ViewportHeight * 0.9f

                    (slot ()).Entry <-
                        { target with
                            OffsetY = clampOffset next target.ContentHeight target.ViewportHeight }

        let moveScrollbar (point: Point) =
            let dragged = slot ()

            if dragged.Dragging then
                match scrollbarGeometry () with
                | Some(track, thumb) ->
                    let stored = dragged.Entry
                    let travel = max 1f (track.Height - thumb.Height)
                    let maximum = maxOffset stored.ContentHeight stored.ViewportHeight

                    let next =
                        dragged.DragStartOffset + (point.Y - dragged.DragStartY) / travel * maximum

                    dragged.Entry <-
                        { stored with
                            OffsetY = clampOffset next stored.ContentHeight stored.ViewportHeight }
                | None -> ()

        let endScrollbar (point: Point) =
            moveScrollbar point
            (slot ()).Dragging <- false

        let extra =
            configured.Extra
            |> fun m -> m.Add(Keys.scrollX, box current.OffsetX)
            |> fun m -> m.Add(Keys.scrollY, box current.OffsetY)
            |> fun m -> m.Add(ElementKeys.ScrollbarHit, box (fun (point: Point) -> scrollbarContains point))

        let renderCallback
            (canvas: ICanvas)
            (element: Element)
            (result: LayoutResult)
            (mt: string -> TextStyle -> TextMetrics)
            =
            let theme = element.Theme |> Option.defaultValue Theme.Default
            let rect = result.Rect
            renderedRect <- Some rect
            let contentWidth, contentHeight = paintedContentExtent rect result
            let stored = (slot ()).Entry
            let offsetX = clampOffset stored.OffsetX contentWidth rect.Width
            let offsetY = clampOffset stored.OffsetY contentHeight rect.Height

            (slot ()).Entry <-
                { OffsetX = offsetX
                  OffsetY = offsetY
                  ContentWidth = contentWidth
                  ContentHeight = contentHeight
                  ViewportWidth = rect.Width
                  ViewportHeight = rect.Height }

            match element.Gradient, element.Background with
            | Some gradient, _ -> canvas.DrawRectGradient(rect, gradient, element.Border)
            | _, Some background -> canvas.DrawRect(rect, Some background, element.Border)
            | None, None ->
                element.Border
                |> Option.iter (fun border -> canvas.DrawRect(rect, None, Some border))

            canvas.PushClip(rect)

            let translated = offsetX <> 0f || offsetY <> 0f

            if translated then
                canvas.PushTransform(Matrix3x2.CreateTranslation(-offsetX, -offsetY))

            let mutable index = 0

            for child in element.Children do
                if index < result.Children.Length then
                    Paint.paint mt canvas child result.Children.[index]
                    index <- index + 1

            if translated then
                canvas.PopTransform()

            canvas.PopClip()

            let track = scrollbarTrack rect

            match scrollbarThumb track offsetY contentHeight rect.Height with
            | Some thumb ->
                canvas.DrawRoundedRect(track, thumbRadius, Some { Color = theme.SurfaceRaised }, None)
                canvas.DrawRoundedRect(thumb, thumbRadius, Some { Color = theme.Text.Secondary.Color }, None)
            | None -> ()

        let handleScroll (delta: float32) =
            let stored = (slot ()).Entry
            let delta = wheelPixels delta

            let next =
                if stored.ViewportHeight <= 0f then
                    max 0f (stored.OffsetY - delta)
                else
                    clampOffset (stored.OffsetY - delta) stored.ContentHeight stored.ViewportHeight

            (slot ()).Entry <- { stored with OffsetY = next }

        let scrollOffset () =
            let entry = (slot ()).Entry
            { X = entry.OffsetX; Y = entry.OffsetY }

        { configured with
            Extra =
                extra
                    .Add(ElementKeys.StateBinder, ControlState.bindOf cell)
                    .Add(ElementKeys.ScrollOffset, box scrollOffset)
            RenderCallback = Some renderCallback
            OnScroll = Some handleScroll
            OnPointerDown = Some beginScrollbar
            OnPointerMove = Some moveScrollbar
            OnPointerUp = Some endScrollbar }
