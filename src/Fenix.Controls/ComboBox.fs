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

    let private windowMargin = 4f

    /// The rows an area has room for, at least one.
    let visibleRows (area: Rect) =
        max 1 (int ((area.Height + 0.5f) / itemHeight))

    /// Where the open list goes: under the control when it fits there, otherwise on the side with
    /// more room, and always inside the window. A list longer than its side scrolls.
    let listArea (window: Size) (control: Rect) (labelWidth: float32) (itemCount: int) : Rect =
        let below = window.Height - windowMargin - (control.Y + control.Height)
        let above = control.Y - windowMargin
        let wanted = float32 itemCount * itemHeight
        let down = wanted <= below || below >= above
        let room = if down then below else above
        let rows = max 1 (min itemCount (int (room / itemHeight)))
        let height = float32 rows * itemHeight
        let width = min (window.Width - windowMargin * 2f) (max control.Width labelWidth)

        { X = max windowMargin (min control.X (window.Width - windowMargin - width))
          Y =
            if down then
                control.Y + control.Height
            else
                control.Y - height
          Width = width
          Height = height }

    /// The item under `point` in a list that takes `area` and shows `firstRow` at its top.
    let itemAt (area: Rect) (firstRow: int) (itemCount: int) (point: Point) =
        if not (area.Contains point) then
            None
        else
            let index = firstRow + int ((point.Y - area.Y) / itemHeight)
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

    /// The longest prefix of `text` that fits `maxWidth`, suffixed with "..." when
    /// truncated.
    let fitText (measure: string -> TextStyle -> TextMetrics) (style: TextStyle) (maxWidth: float32) (text: string) =
        if maxWidth <= 0f || text = "" then
            ""
        elif (measure text style).Width <= maxWidth then
            text
        else
            let mutable count = text.Length

            while count > 0 && (measure (text.Substring(0, count) + "...") style).Width > maxWidth do
                count <- count - 1

            text.Substring(0, count) + "..."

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

    /// Pairs each label with its index, for callers that track the selection by position.
    let indexed (labels: string list) =
        labels |> List.mapi (fun index label -> label, index)

    /// What the runtime keeps of a combo box, so a page that is built again while the list is open
    /// does not close it.
    [<Sealed>]
    type private ListState() =
        member val IsOpen = false with get, set
        member val Highlighted = -1 with get, set
        member val FirstRow = 0 with get, set
        member val LabelWidth = 0f with get, set
        /// Rows shown the last time the list was drawn.
        member val Rows = 1 with get, set

    /// A drop-down choice over `(label, value)` pairs. While closed it shows the selected label,
    /// or `placeholder` when nothing is selected, truncated with an ellipsis to the available
    /// width; open it shows every label, clickable and reachable with the arrow keys.
    let create
        (items: (string * 'T) list)
        (selected: 'T option)
        (placeholder: string)
        (props: Prop list)
        (onChanged: 'T -> unit)
        : Element =
        let labels = items |> List.map fst

        let selectedIndex =
            selected
            |> Option.bind (fun value ->
                items
                |> List.tryFindIndex (fun (_, candidate) -> Unchecked.equals candidate value))
            |> Option.defaultValue -1

        let cell = StateCell "controls.combobox"
        let state () = cell.GetOrCreate ListState
        let mutable displayIndex = selectedIndex

        let elem = { Element.Default with Kind = ComboBox }

        let elem = List.fold (fun e p -> p e) elem props

        let extra =
            let stateful =
                elem.Extra
                |> fun m -> m.Add(Keys.selectedindex, box selectedIndex)
                |> fun m -> m.Add(Keys.isOpen, box false)

            if stateful.ContainsKey ElementKeys.Cursor then
                stateful
            else
                stateful.Add(ElementKeys.Cursor, box (if isEnabled elem then Cursor.Hand else Cursor.Default))

        let isOpen () =
            isEnabled elem && not labels.IsEmpty && (state ()).IsOpen

        /// Scrolls the list just enough to show a row.
        let reveal (index: int) =
            let list = state ()

            if index < list.FirstRow then
                list.FirstRow <- max 0 index
            elif index >= list.FirstRow + list.Rows then
                list.FirstRow <- index - list.Rows + 1

        let highlight (index: int) =
            (state ()).Highlighted <- index
            reveal index

        let closeDropdown () =
            let list = state ()
            list.IsOpen <- false
            list.Highlighted <- -1

        let openDropdown () =
            let list = state ()
            list.IsOpen <- true
            list.FirstRow <- 0
            list.Rows <- labels.Length
            list.Highlighted <- initialHighlight labels.Length displayIndex

        let select (index: int) =
            if index >= 0 && index < items.Length then
                let value = snd items.[index]
                let changed = displayIndex <> index
                displayIndex <- index
                closeDropdown ()

                if changed then
                    onChanged value

        let renderCallback
            (canvas: ICanvas)
            (element: Element)
            (result: LayoutResult)
            (mt: string -> TextStyle -> TextMetrics)
            =
            let theme = element.Theme |> Option.defaultValue Theme.Default
            let enabled = isEnabled element
            let hovered = enabled && flag ElementKeys.IsHovered element
            let pressed = enabled && flag ElementKeys.IsPressed element

            let baseStyle =
                element.TextStyle |> Option.defaultValue (toTextStyle theme.Text.Primary)

            let ts =
                if enabled then
                    baseStyle
                else
                    { baseStyle with
                        Color = theme.Interactive.DisabledForeground }

            let hasSelection = displayIndex >= 0 && displayIndex < labels.Length

            let displayText = if hasSelection then labels.[displayIndex] else placeholder

            let textStyle =
                if hasSelection then
                    ts
                else
                    { ts with
                        Color = theme.Input.Placeholder }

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

            let available = max 0f (result.Rect.Width - 36f)
            let shown = fitText mt textStyle available displayText
            let textSize = mt shown textStyle

            canvas.DrawText(
                shown,
                { X = result.Rect.X + 8f
                  Y = TextLayout.centeredBaseline result.Rect textSize },
                textStyle
            )

            let arrowX = result.Rect.X + result.Rect.Width - 18f
            let arrowY = result.Rect.Y + result.Rect.Height / 2f

            let chevron =
                { Width = 1.5f
                  Color = (if enabled then theme.Text.Secondary.Color else ts.Color) }

            canvas.DrawLine({ X = arrowX - 4f; Y = arrowY - 2f }, { X = arrowX; Y = arrowY + 2f }, chevron)
            canvas.DrawLine({ X = arrowX; Y = arrowY + 2f }, { X = arrowX + 4f; Y = arrowY - 2f }, chevron)

            if isOpen () then
                (state ()).LabelWidth <-
                    labels
                    |> List.fold (fun widest label -> max widest (mt label ts).Width) 0f
                    |> fun widest -> widest + 24f

        let paintList (theme: Theme) (canvas: ICanvas) (area: Rect) =
            let list = state ()
            let rows = visibleRows area

            if rows <> list.Rows then
                list.Rows <- rows
                reveal list.Highlighted

            list.FirstRow <- max 0 (min list.FirstRow (labels.Length - rows))

            let style = elem.TextStyle |> Option.defaultValue (toTextStyle theme.Text.Primary)

            let measure text style = canvas.MeasureText(text, style)
            canvas.DrawRect(area, Some { Color = theme.SurfaceRaised }, None)

            for row in 0 .. min rows (labels.Length - list.FirstRow) - 1 do
                let index = list.FirstRow + row

                let rect =
                    { X = area.X
                      Y = area.Y + float32 row * itemHeight
                      Width = area.Width
                      Height = itemHeight }

                if index = displayIndex then
                    canvas.DrawRect(rect, Some { Color = theme.Accent.Primary }, None)
                elif index = list.Highlighted then
                    canvas.DrawRect(rect, Some { Color = theme.Accent.Subtle }, None)

                let itemStyle =
                    if index = displayIndex then
                        { style with
                            Color = theme.Text.OnAccent.Color }
                    else
                        style

                let itemText = fitText measure itemStyle (max 0f (rect.Width - 16f)) labels.[index]
                let itemSize = measure itemText itemStyle

                canvas.DrawText(
                    itemText,
                    { X = rect.X + 8f
                      Y = TextLayout.lineBaseline rect.Y itemHeight itemSize },
                    itemStyle
                )

            if rows < labels.Length then
                let share = area.Height / float32 labels.Length

                canvas.DrawRect(
                    { X = area.X + area.Width - 4f
                      Y = area.Y + share * float32 list.FirstRow
                      Width = 3f
                      Height = share * float32 rows },
                    Some { Color = theme.Text.Secondary.Color },
                    None
                )

            canvas.DrawRect(
                area,
                None,
                Some
                    { Color = theme.Border.Default
                      Width = theme.BorderWidth }
            )

        let rowUnder (area: Rect) (point: Point) =
            itemAt area (state ()).FirstRow labels.Length point

        let popup: Popup =
            { IsOpen = isOpen
              Area = fun window control -> listArea window control (state ()).LabelWidth labels.Length
              Paint = paintList
              Hover =
                fun area point ->
                    rowUnder area point
                    |> Option.iter (fun index -> (state ()).Highlighted <- index)
              Choose = fun area point -> rowUnder area point |> Option.iter select
              Scroll =
                fun area pixels ->
                    let list = state ()
                    let rows = visibleRows area
                    let moved = int (round (pixels / itemHeight))
                    let step = if moved = 0 then sign pixels else moved
                    list.FirstRow <- max 0 (min (list.FirstRow - step) (labels.Length - rows))
              Close = closeDropdown }

        let handlePointerDown (_: Point) =
            if isEnabled elem then
                if isOpen () then closeDropdown () else openDropdown ()

        let handleKey (key: Key) (_modifiers: KeyModifiers) =
            if isEnabled elem then
                match keyboardAction (isOpen ()) labels.Length (state ()).Highlighted displayIndex key with
                | NoAction -> ()
                | OpenDropdown -> openDropdown ()
                | MoveHighlight index -> highlight index
                | CommitSelection index -> select index
                | CloseDropdown -> closeDropdown ()

        let enabled = isEnabled elem

        { elem with
            Extra = extra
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
            OnKeyDown = Some handleKey }
        |> ControlState.attach cell
        |> Popup.attach popup
        |> Semantics.withDefaults
            { Semantics.Default with
                Role = Some Role.ComboBox
                Name = if placeholder = "" then None else Some placeholder
                Value =
                    if selectedIndex >= 0 && selectedIndex < labels.Length then
                        Some labels.[selectedIndex]
                    else
                        None
                Expanded = Some false
                Items =
                    labels
                    |> List.mapi (fun index label ->
                        { Semantics.item label with
                            Selected = (index = selectedIndex) }) }
