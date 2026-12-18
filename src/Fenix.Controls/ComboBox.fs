namespace Fenix.Controls

open Fenix.Core
open Fenix.Render
open Fenix.Layout
open Fenix.Dsl
open Fenix.Platform

module ComboBox =
    type KeyAction =
        | NoAction
        | OpenDropdown
        | MoveHighlight of int
        | CommitSelection of int
        | CloseDropdown

    let itemHeight = 28f

    let itemRect (bounds: Rect) (index: int) =
        { X = bounds.X
          Y = bounds.Y + bounds.Height + float32 index * itemHeight
          Width = bounds.Width
          Height = itemHeight }

    let itemAt (bounds: Rect) (itemCount: int) (point: Point) =
        if itemCount <= 0 then
            None
        else
            let insideWidth = point.X >= bounds.X && point.X <= bounds.X + bounds.Width
            let localY = point.Y - (bounds.Y + bounds.Height)

            if not insideWidth || localY < 0f then
                None
            else
                let index = int (localY / itemHeight)

                if index >= 0 && index < itemCount then Some index else None

    let moveHighlight (itemCount: int) (current: int) (delta: int) =
        if itemCount <= 0 then
            None
        elif delta > 0 then
            Some(
                if current < 0 then
                    0
                else
                    min (itemCount - 1) (current + delta)
            )
        elif delta < 0 then
            Some(
                if current < 0 || current >= itemCount then
                    itemCount - 1
                else
                    max 0 (current + delta)
            )
        else
            Some(max 0 (min (itemCount - 1) current))

    let initialHighlight (itemCount: int) (selected: int) =
        if itemCount <= 0 then -1
        elif selected >= 0 && selected < itemCount then selected
        else 0

    let keyboardAction (isOpen: bool) (itemCount: int) (highlighted: int) (selected: int) (key: Key) : KeyAction =
        let commitIndex =
            if highlighted >= 0 && highlighted < itemCount then
                highlighted
            else
                initialHighlight itemCount selected

        let move delta =
            moveHighlight itemCount highlighted delta
            |> Option.map MoveHighlight
            |> Option.defaultValue NoAction

        if itemCount <= 0 then
            NoAction
        else
            match key with
            | Escape when isOpen -> CloseDropdown
            | Enter
            | Space -> if isOpen then CommitSelection commitIndex else OpenDropdown
            | ArrowDown -> if isOpen then move 1 else OpenDropdown
            | ArrowUp -> if isOpen then move -1 else OpenDropdown
            | Home when isOpen -> MoveHighlight 0
            | End when isOpen -> MoveHighlight(itemCount - 1)
            | _ -> NoAction

    let private isEnabled (element: Element) =
        match element.Extra.TryFind "controls.isEnabled" with
        | Some(:? bool as enabled) -> enabled
        | _ -> true

    let private flag key (element: Element) =
        match element.Extra.TryFind key with
        | Some(:? bool as value) -> value
        | _ -> false

    let private dimensionOr (fallback: float32) (dimension: Dim option) =
        match dimension with
        | Some(Dim.Px value) when value > 0f -> value
        | _ -> fallback

    let private defaultRect (element: Element) =
        { X = 0f
          Y = 0f
          Width = dimensionOr 100f element.Style.Width
          Height = dimensionOr 32f element.Style.Height }

    let create
        (theme: ExtendedTheme)
        (items: string list)
        (selectedIndex: int)
        (props: Prop list)
        (onChanged: int -> unit)
        : Element =
        let mutable isOpen = false
        let mutable highlighted = -1
        let mutable displayIndex = selectedIndex
        let mutable renderedRect: Rect option = None

        let elem =
            { Element.Default with
                Kind = ComboBox
                Key = Some "combo" }

        let elem = List.fold (fun e p -> p e) elem props

        let extra =
            let stateful =
                elem.Extra
                |> fun m -> m.Add(Keys.selectedindex, box selectedIndex)
                |> fun m -> m.Add(Keys.isOpen, box false)

            if stateful.ContainsKey ElementKeys.Cursor then
                stateful
            else
                stateful.Add(ElementKeys.Cursor, box (if isEnabled elem then Cursor.Text else Cursor.Default))

        let bounds () =
            renderedRect |> Option.defaultValue (defaultRect elem)

        let closeDropdown () =
            isOpen <- false
            highlighted <- -1

        let openDropdown () =
            isOpen <- true
            highlighted <- initialHighlight items.Length displayIndex

        let select (index: int) =
            if index >= 0 && index < items.Length then
                let changed = index <> displayIndex
                displayIndex <- index
                closeDropdown ()

                if changed then
                    onChanged index

        let renderCallback
            (canvas: ICanvas)
            (element: Element)
            (result: LayoutResult)
            (mt: string -> TextStyle -> TextMetrics)
            =
            renderedRect <- Some result.Rect
            let enabled = isEnabled element
            let hovered = enabled && flag ElementKeys.IsHovered element
            let pressed = enabled && flag ElementKeys.IsPressed element

            let ts =
                let baseStyle =
                    element.TextStyle |> Option.defaultValue (toTextStyle theme.Text.Primary)

                if enabled then
                    baseStyle
                else
                    { baseStyle with
                        Color = theme.Interactive.DisabledForeground }

            let displayText =
                if displayIndex >= 0 && displayIndex < items.Length then
                    items.[displayIndex]
                else
                    ""

            let backgroundColor =
                if not enabled then theme.Interactive.DisabledBackground
                elif pressed then theme.Interactive.PressedBackground
                elif hovered then theme.Interactive.HoverBackground
                else theme.Input.Background

            let borderColor =
                if not enabled then theme.Interactive.DisabledForeground
                elif pressed then theme.Interactive.PressedBorder
                elif hovered then theme.Interactive.HoverBorder
                else theme.Border.Default

            canvas.DrawRoundedRect(
                result.Rect,
                theme.CornerRadius,
                Some { Color = backgroundColor },
                Some
                    { Width = theme.BorderWidth
                      Color = borderColor }
            )

            let textSize = mt displayText ts

            canvas.DrawText(
                displayText,
                { X = result.Rect.X + 8f
                  Y = TextLayout.centeredBaseline result.Rect textSize },
                ts
            )

            let cx = result.Rect.X + result.Rect.Width - 14f
            let cy = result.Rect.Y + result.Rect.Height * 0.5f
            let pb = PathBuilder()
            pb.MoveTo { X = cx - 4f; Y = cy - 2f }
            pb.LineTo { X = cx; Y = cy + 2.5f }
            pb.LineTo { X = cx + 4f; Y = cy - 2f }
            canvas.DrawPath(pb.Build(), None, Some { Width = 1.6f; Color = ts.Color })

            if isOpen then
                for i = 0 to items.Length - 1 do
                    let rect = itemRect result.Rect i

                    let bg =
                        if i = displayIndex then { Color = theme.Accent.Primary }
                        elif i = highlighted then { Color = theme.Accent.Subtle }
                        else { Color = theme.SurfaceRaised }

                    canvas.DrawRect(rect, Some bg, None)
                    let itemTextSize = mt items.[i] ts

                    canvas.DrawText(
                        items.[i],
                        { X = rect.X + 8f
                          Y = TextLayout.lineBaseline rect.Y itemHeight itemTextSize },
                        ts
                    )

        let handlePointerDown (point: Point) =
            if isEnabled elem then
                if isOpen then
                    match itemAt (bounds ()) items.Length point with
                    | Some index -> select index
                    | None -> closeDropdown ()
                else
                    openDropdown ()

        let handlePointerMove (point: Point) =
            if isEnabled elem && isOpen then
                match itemAt (bounds ()) items.Length point with
                | Some index -> highlighted <- index
                | None -> ()

        let handlePointerUp (point: Point) =
            if isEnabled elem && isOpen then
                match itemAt (bounds ()) items.Length point with
                | Some index -> select index
                | None -> ()

        let handleKey (key: Key) (_modifiers: KeyModifiers) =
            if isEnabled elem then
                match keyboardAction isOpen items.Length highlighted displayIndex key with
                | NoAction -> ()
                | OpenDropdown -> openDropdown ()
                | MoveHighlight index -> highlighted <- index
                | CommitSelection index -> select index
                | CloseDropdown -> closeDropdown ()

        let enabled = isEnabled elem

        { elem with
            Extra = extra
            Theme = Some theme
            RenderCallback = Some renderCallback
            OnClick =
                if not enabled then
                    None
                else
                    match elem.OnClick with
                    | Some handler -> Some handler
                    | None -> Some(fun () -> ())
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
                    Some(fun () ->
                        closeDropdown ()
                        elem.OnBlur |> Option.iter (fun handler -> handler ()))
            OnPointerDown = Some handlePointerDown
            OnPointerMove = Some handlePointerMove
            OnPointerUp = Some handlePointerUp
            OnKeyDown = Some handleKey }
        |> Semantics.withDefaults
            { Semantics.Default with
                Role = Some Role.ComboBox
                Value = items |> List.tryItem selectedIndex
                Expanded = Some false
                Items =
                    items
                    |> List.mapi (fun index label ->
                        { Semantics.item label with
                            Selected = (index = selectedIndex) }) }
