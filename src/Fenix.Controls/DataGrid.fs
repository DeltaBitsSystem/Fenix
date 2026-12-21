namespace Fenix.Controls

open Fenix.Core
open Fenix.Render
open Fenix.Layout
open Fenix.Dsl
open Fenix.Platform

type SortDirection =
    | Ascending
    | Descending

type DataColumn =
    { Header: string
      Width: float32
      accessor: obj -> string }

module DataGrid =
    let headerHeight = 32f
    let rowHeight = 28f
    let minColumnWidth = 40f
    let resizeHandleWidth = 4f
    let virtualizationThreshold = 50
    let scrollbarWidth = 8f
    let semanticRowLimit = 200

    type private GridSession() =
        member val ScrollY = 0f with get, set
        member val Widths: float32 array = [||] with get, set
        member val ViewportHeight = 0f with get, set
        member val SelectedRow = -1 with get, set
        member val SelectedColumn = -1 with get, set
        member val SortedColumn = -1 with get, set
        member val SortAscending = true with get, set
        member val Dragging = false with get, set
        member val DragColumn = -1 with get, set
        member val DragStartX = 0f with get, set
        member val DragStartWidth = 0f with get, set
        member val AppliedRow: int option = None with get, set
        member val AppliedColumn: int option = None with get, set

    let maxScrollOffset (rowCount: int) (viewportHeight: float32) =
        max 0f (float32 rowCount * rowHeight - max 0f viewportHeight)

    let clampScrollOffset (rowCount: int) (viewportHeight: float32) (offset: float32) =
        max 0f (min (maxScrollOffset rowCount viewportHeight) offset)

    let visibleRange (rowCount: int) (scrollOffset: float32) (viewportHeight: float32) : int * int =
        if rowCount <= 0 then
            0, 0
        else
            let offset = max 0f scrollOffset
            let visibleCount = max 1 (int (ceil (viewportHeight / rowHeight)))
            let start = min (rowCount - 1) (int (offset / rowHeight))
            start, min rowCount (start + visibleCount)

    let columnLeft (widths: float32 array) (index: int) =
        let mutable left = 0f

        for column in 0 .. index - 1 do
            left <- left + widths.[column]

        left

    let columnAt (widths: float32 array) (bounds: Rect) (x: float32) : int option =
        let totalWidth = Array.sum widths

        if widths.Length = 0 || x < bounds.X || x >= bounds.X + totalWidth then
            None
        else
            let mutable left = bounds.X
            let mutable found = None
            let mutable index = 0

            while found.IsNone && index < widths.Length do
                let right = left + widths.[index]

                if x >= left && x < right then
                    found <- Some index

                left <- right
                index <- index + 1

            found

    let resizeBoundaryAt (widths: float32 array) (bounds: Rect) (x: float32) : int option =
        if widths.Length = 0 then
            None
        else
            let mutable right = bounds.X
            let mutable found = None
            let mutable index = 0

            while found.IsNone && index < widths.Length do
                right <- right + widths.[index]

                if abs (x - right) <= resizeHandleWidth then
                    found <- Some index

                index <- index + 1

            found

    let rowAt (bounds: Rect) (scrollOffset: float32) (rowCount: int) (point: Point) : int option =
        let bodyTop = bounds.Y + headerHeight

        if
            rowCount <= 0
            || point.X < bounds.X
            || point.X > bounds.X + bounds.Width
            || point.Y < bodyTop
            || point.Y > bounds.Y + bounds.Height
        then
            None
        else
            let localY = point.Y - bodyTop + max 0f scrollOffset
            let index = int (localY / rowHeight)

            if localY >= 0f && index >= 0 && index < rowCount then
                Some index
            else
                None

    let nextSort (current: (int * SortDirection) option) (column: int) : int * SortDirection =
        match current with
        | Some(sortedColumn, Ascending) when sortedColumn = column -> column, Descending
        | Some(sortedColumn, Descending) when sortedColumn = column -> column, Ascending
        | _ -> column, Ascending

    let onRowSelected (handler: int -> unit) : Prop =
        fun element ->
            { element with
                Extra = element.Extra.Add("datagrid.onRowSelected", box handler) }

    let onColumnSelected (handler: int -> unit) : Prop =
        fun element ->
            { element with
                Extra = element.Extra.Add("datagrid.onColumnSelected", box handler) }

    let onSort (handler: int * SortDirection -> unit) : Prop =
        fun element ->
            { element with
                Extra = element.Extra.Add("datagrid.onSort", box handler) }

    let onColumnResized (handler: int -> float32 -> unit) : Prop =
        fun element ->
            { element with
                Extra = element.Extra.Add("datagrid.onColumnResized", box handler) }

    let selectedRow (index: int) : Prop =
        fun element ->
            { element with
                Extra = element.Extra.Add("datagrid.selectedRow", box index) }

    let selectedColumn (index: int) : Prop =
        fun element ->
            { element with
                Extra = element.Extra.Add("datagrid.selectedColumn", box index) }

    let sortState (store: ControlStateStore) (controlKey: string) : (int * SortDirection) option =
        match store.TryGet<GridSession> controlKey with
        | Some session when session.SortedColumn >= 0 ->
            Some(session.SortedColumn, (if session.SortAscending then Ascending else Descending))
        | _ -> None

    let columnWidths (store: ControlStateStore) (controlKey: string) : float32 array =
        match store.TryGet<GridSession> controlKey with
        | Some session -> Array.copy session.Widths
        | None -> [||]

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
          Width = dimensionOr 320f element.Style.Width
          Height = dimensionOr 200f element.Style.Height }

    let private tryCallback<'T> (name: string) (element: Element) : 'T option =
        match element.Extra.TryFind name with
        | Some value -> Some(unbox<'T> value)
        | None -> None

    let private extraInt (name: string) (element: Element) =
        match element.Extra.TryFind name with
        | Some value -> Some(value :?> int)
        | None -> None

    let create (columns: DataColumn list) (rows: obj list) (props: Prop list) : Element =
        let elem = { Element.Default with Kind = DataGrid }

        let elem = List.fold (fun e p -> p e) elem props
        let cell = StateCell("datagrid")
        let columnArray = Array.ofList columns
        let rowArray = Array.ofList rows
        let requestedRow = extraInt "datagrid.selectedRow" elem
        let requestedColumn = extraInt "datagrid.selectedColumn" elem

        let sync (session: GridSession) =
            if session.Widths.Length <> columnArray.Length then
                session.Widths <- columnArray |> Array.map (fun column -> column.Width)

            if requestedRow <> session.AppliedRow then
                session.AppliedRow <- requestedRow
                requestedRow |> Option.iter (fun index -> session.SelectedRow <- index)

            if requestedColumn <> session.AppliedColumn then
                session.AppliedColumn <- requestedColumn

                requestedColumn |> Option.iter (fun index -> session.SelectedColumn <- index)

        let session () =
            let current = cell.GetOrCreate GridSession
            sync current
            current

        let initial = session ()

        let extra =
            elem.Extra
            |> fun map -> map.Add("columns", box columns)
            |> fun map -> map.Add("rows", box rows)
            |> fun map -> map.Add("datagrid.selectedRow", box initial.SelectedRow)
            |> fun map -> map.Add("datagrid.selectedColumn", box initial.SelectedColumn)
            |> fun map -> map.Add("datagrid.scrollY", box initial.ScrollY)
            |> fun map -> map.Add(ElementKeys.StateBinder, ControlState.bindOf cell)

        let rowSelectedHandler = tryCallback<int -> unit> "datagrid.onRowSelected" elem

        let columnSelectedHandler =
            tryCallback<int -> unit> "datagrid.onColumnSelected" elem

        let sortHandler = tryCallback<int * SortDirection -> unit> "datagrid.onSort" elem

        let resizedHandler =
            tryCallback<int -> float32 -> unit> "datagrid.onColumnResized" elem

        let mutable renderedRect: Rect option = None

        let bounds () =
            renderedRect |> Option.defaultValue (defaultRect elem)

        let viewportHeight () =
            match renderedRect with
            | Some rect -> max 0f (rect.Height - headerHeight)
            | None -> max 0f ((defaultRect elem).Height - headerHeight)

        let selectRow index =
            if index >= 0 && index < rowArray.Length && (session ()).SelectedRow <> index then
                (session ()).SelectedRow <- index
                rowSelectedHandler |> Option.iter (fun handler -> handler index)

        let selectColumn index =
            if index >= 0 && index < columnArray.Length && (session ()).SelectedColumn <> index then
                (session ()).SelectedColumn <- index
                columnSelectedHandler |> Option.iter (fun handler -> handler index)

        let toggleSort column =
            let current =
                if (session ()).SortedColumn >= 0 then
                    Some((session ()).SortedColumn, (if (session ()).SortAscending then Ascending else Descending))
                else
                    None

            let sortedColumn, direction = nextSort current column
            (session ()).SortedColumn <- sortedColumn
            (session ()).SortAscending <- (direction = Ascending)
            sortHandler |> Option.iter (fun handler -> handler (sortedColumn, direction))

        let scrollTo offset =
            let next = clampScrollOffset rowArray.Length (viewportHeight ()) offset

            if next <> (session ()).ScrollY then
                (session ()).ScrollY <- next

        let applyResize (point: Point) =
            if
                (session ()).Dragging
                && (session ()).DragColumn >= 0
                && (session ()).DragColumn < (session ()).Widths.Length
            then
                let width =
                    max minColumnWidth ((session ()).DragStartWidth + point.X - (session ()).DragStartX)

                (session ()).Widths.[(session ()).DragColumn] <- width

        let renderCallback
            (canvas: ICanvas)
            (element: Element)
            (result: LayoutResult)
            (mt: string -> TextStyle -> TextMetrics)
            =
            let theme = element.Theme |> Option.defaultValue Theme.Default
            let scrollbarWidth = theme.Scrollbar.Width
            renderedRect <- Some result.Rect
            let rect = result.Rect
            let widths = (session ()).Widths
            let viewport = max 0f (rect.Height - headerHeight)
            (session ()).ViewportHeight <- viewport
            (session ()).ScrollY <- clampScrollOffset rowArray.Length viewport (session ()).ScrollY

            let ts =
                element.TextStyle
                |> Option.defaultValue
                    { (toTextStyle theme.Text.Primary) with
                        Size = 13f }

            let headerTs =
                { ts with
                    Bold = true
                    Color = theme.Table.HeaderText }

            let headerRect =
                { X = rect.X
                  Y = rect.Y
                  Width = rect.Width
                  Height = headerHeight }

            canvas.DrawRect(rect, Some { Color = theme.Table.RowBackground }, element.Border)
            canvas.PushClip(rect)
            canvas.DrawRect(headerRect, Some { Color = theme.Table.HeaderBackground }, None)

            let mutable x = rect.X

            for index = 0 to columnArray.Length - 1 do
                let column = columnArray.[index]

                let width =
                    if index < widths.Length then
                        widths.[index]
                    else
                        column.Width

                let headerCell =
                    { X = x
                      Y = rect.Y
                      Width = width
                      Height = headerHeight }

                if index = (session ()).SelectedColumn then
                    canvas.DrawRect(headerCell, Some { Color = theme.Table.SelectedBackground }, None)

                let headerMetrics = mt column.Header headerTs

                canvas.DrawText(
                    column.Header,
                    { X = x + 8f
                      Y = TextLayout.lineBaseline rect.Y headerHeight headerMetrics },
                    headerTs
                )

                if index = (session ()).SortedColumn then
                    let marker = if (session ()).SortAscending then "^" else "v"
                    let markerMetrics = mt marker ts

                    canvas.DrawText(
                        marker,
                        { X = x + width - markerMetrics.Width - 8f
                          Y = TextLayout.lineBaseline rect.Y headerHeight markerMetrics },
                        ts
                    )

                x <- x + width

            canvas.DrawLine(
                { X = rect.X
                  Y = rect.Y + headerHeight },
                { X = rect.X + rect.Width
                  Y = rect.Y + headerHeight },
                { Width = theme.BorderWidth
                  Color = theme.Table.Grid }
            )

            let bodyTop = rect.Y + headerHeight

            let startRow, endRow =
                if rowArray.Length <= virtualizationThreshold then
                    0, rowArray.Length
                else
                    visibleRange rowArray.Length (session ()).ScrollY viewport

            for rowIndex in startRow .. endRow - 1 do
                let row = rowArray.[rowIndex]

                let rowTop = bodyTop + float32 rowIndex * rowHeight - (session ()).ScrollY

                let rowRect =
                    { X = rect.X
                      Y = rowTop
                      Width = rect.Width
                      Height = rowHeight }

                let rowBackground =
                    if rowIndex = (session ()).SelectedRow then
                        { Color = theme.Table.SelectedBackground }
                    elif rowIndex % 2 = 0 then
                        { Color = theme.Table.RowBackground }
                    else
                        { Color = theme.Table.AlternateRowBackground }

                canvas.DrawRect(rowRect, Some rowBackground, None)
                let mutable cellX = rect.X

                for columnIndex = 0 to columnArray.Length - 1 do
                    let column = columnArray.[columnIndex]

                    let width =
                        if columnIndex < widths.Length then
                            widths.[columnIndex]
                        else
                            column.Width

                    let cellValue = column.accessor row
                    let cellMetrics = mt cellValue ts

                    canvas.DrawText(
                        cellValue,
                        { X = cellX + 8f
                          Y = TextLayout.lineBaseline rowTop rowHeight cellMetrics },
                        ts
                    )

                    cellX <- cellX + width

            let mutable gridX = rect.X

            for index = 0 to columnArray.Length - 1 do
                let width =
                    if index < widths.Length then
                        widths.[index]
                    else
                        columnArray.[index].Width

                canvas.DrawLine(
                    { X = gridX; Y = rect.Y },
                    { X = gridX
                      Y = bodyTop + float32 rowArray.Length * rowHeight - (session ()).ScrollY },
                    { Width = theme.BorderWidth
                      Color = theme.Border.Default }
                )

                gridX <- gridX + width

            let track =
                { X = rect.X + rect.Width - scrollbarWidth
                  Y = bodyTop
                  Width = scrollbarWidth
                  Height = viewport }

            let contentHeight = float32 rowArray.Length * rowHeight

            if contentHeight > viewport && viewport > 0f then
                let thumbHeight =
                    min track.Height (max 24f (track.Height * viewport / contentHeight))

                let travel = max 0f (track.Height - thumbHeight)
                let maxOffset = maxScrollOffset rowArray.Length viewport

                let ratio =
                    if maxOffset > 0f then
                        max 0f (min 1f ((session ()).ScrollY / maxOffset))
                    else
                        0f

                let thumb =
                    { X = track.X
                      Y = track.Y + travel * ratio
                      Width = track.Width
                      Height = thumbHeight }

                canvas.DrawRoundedRect(track, theme.Scrollbar.Radius, Some { Color = theme.Scrollbar.Track }, None)

                canvas.DrawRoundedRect(thumb, theme.Scrollbar.Radius, Some { Color = theme.Scrollbar.Thumb }, None)

            element.Children
            |> List.iteri (fun index child ->
                if index < result.Children.Length then
                    Paint.paint mt canvas child result.Children.[index])

            canvas.PopClip()

        let handlePointerDown (point: Point) =
            if isEnabled elem then
                let rect = bounds ()

                if point.Y >= rect.Y && point.Y <= rect.Y + headerHeight then
                    match resizeBoundaryAt (session ()).Widths rect point.X with
                    | Some column ->
                        (session ()).Dragging <- true
                        (session ()).DragColumn <- column
                        (session ()).DragStartX <- point.X
                        (session ()).DragStartWidth <- (session ()).Widths.[column]
                    | None ->
                        match columnAt (session ()).Widths rect point.X with
                        | Some column ->
                            selectColumn column
                            toggleSort column
                        | None -> ()
                else
                    match rowAt rect (session ()).ScrollY rowArray.Length point with
                    | Some row ->
                        selectRow row
                        columnAt (session ()).Widths rect point.X |> Option.iter selectColumn
                    | None -> ()

        let handlePointerMove (point: Point) =
            if isEnabled elem then
                applyResize point

        let handlePointerUp (point: Point) =
            if (session ()).Dragging then
                applyResize point
                let column = (session ()).DragColumn

                let width =
                    if column >= 0 && column < (session ()).Widths.Length then
                        (session ()).Widths.[column]
                    else
                        0f

                let changed = width <> (session ()).DragStartWidth
                (session ()).Dragging <- false
                (session ()).DragColumn <- -1

                if changed then
                    resizedHandler |> Option.iter (fun handler -> handler column width)

        let handleKey (key: Key) (_modifiers: KeyModifiers) =
            if isEnabled elem then
                let nextRow =
                    match key with
                    | ArrowDown -> Some((session ()).SelectedRow + 1)
                    | ArrowUp -> Some(max 0 ((session ()).SelectedRow - 1))
                    | Home -> Some 0
                    | End -> Some(rowArray.Length - 1)
                    | _ -> None

                nextRow
                |> Option.iter (fun index -> selectRow (max 0 (min (rowArray.Length - 1) index)))

                let nextColumn =
                    match key with
                    | ArrowRight -> Some((session ()).SelectedColumn + 1)
                    | ArrowLeft -> Some(max 0 ((session ()).SelectedColumn - 1))
                    | _ -> None

                nextColumn
                |> Option.iter (fun index -> selectColumn (max 0 (min (columnArray.Length - 1) index)))

        let handleScroll (delta: float32) =
            if isEnabled elem then
                scrollTo ((session ()).ScrollY - ScrollContainer.wheelPixels delta)

        let enabled = isEnabled elem

        { elem with
            Extra = extra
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
            OnPointerMove = Some handlePointerMove
            OnPointerUp = Some handlePointerUp
            OnKeyDown = Some handleKey
            OnScroll = Some handleScroll }
        |> Semantics.withDefaults
            { Semantics.Default with
                Role = Some Role.Grid
                Headers = columns |> List.map (fun column -> column.Header)
                Description =
                    if rowArray.Length > semanticRowLimit then
                        Some(sprintf "%d of %d rows" semanticRowLimit rowArray.Length)
                    else
                        None
                Items =
                    rows
                    |> List.truncate semanticRowLimit
                    |> List.mapi (fun index row ->
                        let cells = columns |> List.map (fun column -> column.accessor row)

                        { Semantics.item (List.tryHead cells |> Option.defaultValue "") with
                            Selected = (index = initial.SelectedRow)
                            Cells = cells }) }
