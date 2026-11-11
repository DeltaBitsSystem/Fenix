module Fenix.Controls.Tests.DataGridTests

open Expecto
open Fenix.Core
open Fenix.Render
open Fenix.Layout
open Fenix.Dsl
open Fenix.Dsl.Props
open Fenix.Controls
open Fenix.Platform

let theme = ExtendedTheme.Default

type private CanvasCall =
    | DrawnText of string
    | DrawnRect of Rect * FillStyle option

type private RecordingCanvas() =
    let calls = ResizeArray<CanvasCall>()

    member _.Calls = List.ofSeq calls

    interface ICanvas with
        member _.Clear _ = ()
        member _.DrawRect(rect, fill, _) = calls.Add(DrawnRect(rect, fill))
        member _.DrawRoundedRect(_, _, _, _) = ()
        member _.DrawLine(_, _, _) = ()
        member _.DrawText(text, _, _) = calls.Add(DrawnText text)

        member _.MeasureText(text, style) =
            { Width = float32 text.Length * style.Size * 0.6f
              Height = style.Size
              Baseline = style.Size * 0.8f }

        member _.DrawImage(_, _) = ()
        member _.PushClip _ = ()
        member _.PopClip() = ()
        member _.PushTransform _ = ()
        member _.PopTransform() = ()
        member _.Save() = 0
        member _.RestoreTo _ = ()
        member _.DrawRectGradient(_, _, _) = ()
        member _.DrawRoundedRectGradient(_, _, _, _) = ()
        member _.DrawRectShadow(_, _, _, _) = ()
        member _.DrawRoundedRectShadow(_, _, _, _, _) = ()
        member _.DrawPath(_, _, _) = ()
        member _.PushLayer _ = ()
        member _.PopLayer() = ()
        member _.DrawImage(_, _, _) = ()

let layoutResult rect : LayoutResult =
    { Node = Unchecked.defaultof<LayoutNode>
      Rect = rect
      Children = [||] }

let private render (element: Element) (rect: Rect) =
    let canvas = RecordingCanvas()

    let measure text style =
        (canvas :> ICanvas).MeasureText(text, style)

    match element.RenderCallback with
    | Some callback -> callback (canvas :> ICanvas) element (layoutResult rect) measure
    | None -> failwith "DataGrid must expose a render callback"

    canvas

let private area =
    { X = 0f
      Y = 0f
      Width = 300f
      Height = 200f }

let private virtualArea =
    { X = 0f
      Y = 0f
      Width = 300f
      Height = DataGrid.headerHeight + DataGrid.rowHeight * 2f }

let private noModifiers =
    { Ctrl = false
      Shift = false
      Alt = false
      Meta = false }

let private pointerDown (element: Element) x y =
    element.OnPointerDown.Value { X = x; Y = y }

let private pointerMove (element: Element) x y =
    element.OnPointerMove.Value { X = x; Y = y }

let private pointerUp (element: Element) x y =
    element.OnPointerUp.Value { X = x; Y = y }

let private drawnTexts (canvas: RecordingCanvas) =
    canvas.Calls
    |> List.choose (function
        | DrawnText text -> Some text
        | _ -> None)

let private selectionRects (canvas: RecordingCanvas) =
    canvas.Calls
    |> List.choose (function
        | DrawnRect(rect, Some fill) when fill.Color = theme.Accent.Subtle -> Some rect
        | _ -> None)

let private disabled: Prop =
    fun element ->
        { element with
            Extra = element.Extra.Add("controls.isEnabled", box false) }

let private columns =
    [ { Header = "Name"
        Width = 100f
        accessor = fun value -> string value }
      { Header = "Kind"
        Width = 80f
        accessor = fun value -> string value } ]

let private rows = [ box "Alpha"; box "Beta"; box "Gamma" ]

let private manyRows = [ for index in 0..99 -> box (sprintf "Row %d" index) ]

let tests =
    testList
        "DataGrid"
        [ test "DataGrid.create returns Element with Kind = DataGrid" {
              let cols =
                  [ { Header = "Name"
                      Width = 100f
                      accessor = fun (o: obj) -> string o } ]

              let rows: obj list = [ box "row1" ]
              let elem = DataGrid.create theme cols rows []
              Expect.equal elem.Kind DataGrid "Kind should be DataGrid"
          }

          test "DataGrid.create stores columns and rows in Extra" {
              let cols =
                  [ { Header = "Col"
                      Width = 50f
                      accessor = fun (o: obj) -> string o } ]

              let rows: obj list = [ box "data" ]
              let elem = DataGrid.create theme cols rows []
              Expect.isTrue (elem.Extra.ContainsKey("columns")) "Extra should contain columns"
              Expect.isTrue (elem.Extra.ContainsKey("rows")) "Extra should contain rows"
          }

          test "DataGrid.create with empty columns and rows" {
              let cols: DataColumn list = []
              let rows: obj list = []
              let elem = DataGrid.create theme cols rows []
              Expect.equal elem.Kind DataGrid "Kind should be DataGrid with empty data"
          }

          test "DataGrid.create applies props" {
              let cols: DataColumn list = []
              let rows: obj list = []
              let elem = DataGrid.create theme cols rows [ width 400f ]
              Expect.equal elem.Style.Width (Some(Dim.Px 400f)) "Width prop should be applied"
          }

          test "DataGrid.create sets Theme" {
              let cols: DataColumn list = []
              let rows: obj list = []
              let elem = DataGrid.create theme cols rows []
              Expect.isSome elem.Theme "Theme should be set"
          }

          test "DataGrid.create sets Key" {
              let cols: DataColumn list = []
              let rows: obj list = []
              let elem = DataGrid.create theme cols rows []
              Expect.isNone elem.Key "Key should be assigned by tree identity"
          }

          test "DataGrid.create wires pointer, scroll and keyboard handlers" {
              let elem = DataGrid.create theme columns rows [ key "grid-handlers" ]
              Expect.isSome elem.OnPointerDown "OnPointerDown should be set"
              Expect.isSome elem.OnPointerMove "OnPointerMove should be set"
              Expect.isSome elem.OnPointerUp "OnPointerUp should be set"
              Expect.isSome elem.OnScroll "OnScroll should be set"
              Expect.isSome elem.OnKeyDown "OnKeyDown should be set"
              Expect.isSome elem.OnClick "A grid should be focusable"
          }

          test "DataGrid.columnAt maps x to a column and stops at the content edge" {
              let widths = [| 100f; 80f |]
              Expect.equal (DataGrid.columnAt widths area 50f) (Some 0) "The first column should be hit"
              Expect.equal (DataGrid.columnAt widths area 120f) (Some 1) "The second column should be hit"
              Expect.equal (DataGrid.columnAt widths area 179f) (Some 1) "The second column should end at x=180"
              Expect.isNone (DataGrid.columnAt widths area 180f) "The content edge should miss"
              Expect.isNone (DataGrid.columnAt [||] area 10f) "An empty grid should miss"
          }

          test "DataGrid.resizeBoundaryAt finds column edges inside the handle tolerance" {
              let widths = [| 100f; 80f |]
              Expect.equal (DataGrid.resizeBoundaryAt widths area 100f) (Some 0) "The first edge should be hit"
              Expect.equal (DataGrid.resizeBoundaryAt widths area 180f) (Some 1) "The second edge should be hit"

              Expect.equal
                  (DataGrid.resizeBoundaryAt widths area 97f)
                  (Some 0)
                  "The handle should tolerate nearby points"

              Expect.isNone (DataGrid.resizeBoundaryAt widths area 140f) "A point between edges should miss"
              Expect.isNone (DataGrid.resizeBoundaryAt [||] area 100f) "An empty grid should have no edges"
          }

          test "DataGrid.rowAt skips the header and applies the scroll offset" {
              Expect.isNone (DataGrid.rowAt area 0f 10 { X = 50f; Y = 16f }) "The header is not a row"
              Expect.equal (DataGrid.rowAt area 0f 10 { X = 50f; Y = 40f }) (Some 0) "The first body row should be hit"

              Expect.equal (DataGrid.rowAt area 0f 10 { X = 50f; Y = 70f }) (Some 1) "The second body row should be hit"

              Expect.equal
                  (DataGrid.rowAt area 28f 10 { X = 50f; Y = 40f })
                  (Some 1)
                  "A scrolled grid should shift row hit testing"

              Expect.isNone (DataGrid.rowAt area 0f 2 { X = 50f; Y = 120f }) "A point past the rows should miss"
          }

          test "DataGrid.visibleRange culls rows for large row counts" {
              Expect.equal (DataGrid.visibleRange 100 0f 56f) (0, 2) "The first screen should hold two rows"

              Expect.equal (DataGrid.visibleRange 100 56f 56f) (2, 4) "The second screen should start at row 2"

              Expect.equal (DataGrid.visibleRange 100 2744f 56f) (98, 100) "The last screen should clamp"
              Expect.equal (DataGrid.visibleRange 0 0f 56f) (0, 0) "An empty grid has no range"
          }

          test "DataGrid.clampScrollOffset keeps the offset inside the content" {
              Expect.equal (DataGrid.maxScrollOffset 100 56f) 2744f "The maximum offset should be the overflow"
              Expect.equal (DataGrid.clampScrollOffset 100 56f -5f) 0f "Negative offsets should clamp to zero"
              Expect.equal (DataGrid.clampScrollOffset 100 56f 99999f) 2744f "Large offsets should clamp to the end"
          }

          test "DataGrid.nextSort toggles the direction of the active column" {
              Expect.equal (DataGrid.nextSort None 2) (2, Ascending) "A new column should sort ascending"
              Expect.equal (DataGrid.nextSort (Some(2, Ascending)) 2) (2, Descending) "The same column should toggle"
              Expect.equal (DataGrid.nextSort (Some(2, Descending)) 2) (2, Ascending) "The toggle should cycle"

              Expect.equal
                  (DataGrid.nextSort (Some(2, Ascending)) 0)
                  (0, Ascending)
                  "A new column should start ascending"
          }

          test "DataGrid click selects a row and a column" {
              let selectedRows = ResizeArray<int>()
              let selectedColumns = ResizeArray<int>()

              let elem =
                  DataGrid.create
                      theme
                      columns
                      rows
                      [ key "grid-select"
                        DataGrid.onRowSelected (fun index -> selectedRows.Add index)
                        DataGrid.onColumnSelected (fun index -> selectedColumns.Add index) ]

              render elem area |> ignore
              pointerDown elem 50f 40f

              Expect.equal (List.ofSeq selectedRows) [ 0 ] "The first row should be selected"
              Expect.equal (List.ofSeq selectedColumns) [ 0 ] "The first column should be selected"

              let rects = render elem area |> selectionRects

              Expect.isTrue
                  (rects |> List.exists (fun rect -> rect.Y >= DataGrid.headerHeight))
                  "A selected row should paint"
          }

          test "DataGrid clicking another cell moves row and column selection" {
              let selectedRows = ResizeArray<int>()
              let selectedColumns = ResizeArray<int>()

              let elem =
                  DataGrid.create
                      theme
                      columns
                      rows
                      [ key "grid-move"
                        DataGrid.onRowSelected (fun index -> selectedRows.Add index)
                        DataGrid.onColumnSelected (fun index -> selectedColumns.Add index) ]

              render elem area |> ignore
              pointerDown elem 50f 40f
              pointerDown elem 120f 70f

              Expect.equal (List.ofSeq selectedRows) [ 0; 1 ] "The second row should be selected"
              Expect.equal (List.ofSeq selectedColumns) [ 0; 1 ] "The second column should be selected"
          }

          test "DataGrid header click invokes the sort hook and toggles the direction" {
              let sorted = ResizeArray<int * SortDirection>()
              let store = ControlStateStore()

              let elem =
                  DataGrid.create
                      theme
                      columns
                      rows
                      [ key "grid-sort"
                        DataGrid.onSort (fun (column, direction) -> sorted.Add(column, direction)) ]
                  |> ControlState.resolve store

              render elem area |> ignore
              pointerDown elem 50f 16f
              pointerDown elem 50f 16f

              Expect.equal
                  (List.ofSeq sorted)
                  [ (0, Ascending); (0, Descending) ]
                  "The header should report both directions"

              Expect.equal
                  (DataGrid.sortState store "grid-sort")
                  (Some(0, Descending))
                  "The grid should keep the sort state"
          }

          test "DataGrid header click selects the column" {
              let selectedColumns = ResizeArray<int>()

              let elem =
                  DataGrid.create
                      theme
                      columns
                      rows
                      [ key "grid-header"
                        DataGrid.onColumnSelected (fun index -> selectedColumns.Add index) ]

              render elem area |> ignore
              pointerDown elem 120f 16f

              Expect.equal (List.ofSeq selectedColumns) [ 1 ] "The header click should select the second column"
          }

          test "DataGrid dragging a column boundary resizes the column" {
              let resized = ResizeArray<int * float32>()
              let store = ControlStateStore()

              let elem =
                  DataGrid.create
                      theme
                      columns
                      rows
                      [ key "grid-resize"
                        DataGrid.onColumnResized (fun column width -> resized.Add(column, width)) ]
                  |> ControlState.resolve store

              render elem area |> ignore
              pointerDown elem 100f 16f
              pointerMove elem 130f 16f
              pointerUp elem 130f 16f

              Expect.equal (List.ofSeq resized) [ (0, 130f) ] "The first column should report its new width"

              Expect.equal
                  (DataGrid.columnWidths store "grid-resize")
                  [| 130f; 80f |]
                  "The grid should keep the resized widths"
          }

          test "DataGrid column resize clamps to the minimum width" {
              let resized = ResizeArray<int * float32>()

              let elem =
                  DataGrid.create
                      theme
                      columns
                      rows
                      [ key "grid-resize-min"
                        DataGrid.onColumnResized (fun column width -> resized.Add(column, width)) ]

              render elem area |> ignore
              pointerDown elem 100f 16f
              pointerMove elem 0f 16f
              pointerUp elem 0f 16f

              Expect.equal (List.ofSeq resized) [ (0, DataGrid.minColumnWidth) ] "The width should clamp"
          }

          test "DataGrid resize does not select or sort" {
              let selectedColumns = ResizeArray<int>()
              let sorted = ResizeArray<int * SortDirection>()

              let elem =
                  DataGrid.create
                      theme
                      columns
                      rows
                      [ key "grid-resize-select"
                        DataGrid.onColumnSelected (fun index -> selectedColumns.Add index)
                        DataGrid.onSort (fun (column, direction) -> sorted.Add(column, direction)) ]

              render elem area |> ignore
              pointerDown elem 100f 16f
              pointerMove elem 120f 16f
              pointerUp elem 120f 16f

              Expect.isEmpty selectedColumns "Resizing should not select a column"
              Expect.isEmpty sorted "Resizing should not sort"
          }

          test "DataGrid virtualizes large row counts to the visible window" {
              let cols =
                  [ { Header = "Name"
                      Width = 200f
                      accessor = fun value -> string value } ]

              let elem = DataGrid.create theme cols manyRows [ key "grid-virtual" ]

              let texts = render elem virtualArea |> drawnTexts
              Expect.contains texts "Name" "The header should always paint"
              Expect.contains texts "Row 0" "The first visible row should paint"
              Expect.contains texts "Row 1" "The second visible row should paint"
              Expect.isFalse (List.contains "Row 2" texts) "Rows below the viewport should be culled"
          }

          test "DataGrid wheel scrolling moves the virtual window" {
              let cols =
                  [ { Header = "Name"
                      Width = 200f
                      accessor = fun value -> string value } ]

              let elem = DataGrid.create theme cols manyRows [ key "grid-scroll" ]

              render elem virtualArea |> ignore
              elem.OnScroll.Value -28f
              let texts = render elem virtualArea |> drawnTexts

              Expect.contains texts "Row 1" "The scroll should advance one row"
              Expect.contains texts "Row 2" "The next row should become visible"
              Expect.isFalse (List.contains "Row 0" texts) "The first row should leave the viewport"
          }

          test "DataGrid scrolling clamps at the end" {
              let cols =
                  [ { Header = "Name"
                      Width = 200f
                      accessor = fun value -> string value } ]

              let elem = DataGrid.create theme cols manyRows [ key "grid-scroll-end" ]

              render elem virtualArea |> ignore
              elem.OnScroll.Value -100000f
              let texts = render elem virtualArea |> drawnTexts

              Expect.contains texts "Row 98" "The final window should start with row 98"
              Expect.contains texts "Row 99" "The final row should stay visible"
          }

          test "DataGrid selectedRow and selectedColumn props seed the selection" {
              let elem =
                  DataGrid.create
                      theme
                      columns
                      rows
                      [ key "grid-seed"; DataGrid.selectedRow 1; DataGrid.selectedColumn 1 ]

              let storedRow =
                  elem.Extra.TryFind("datagrid.selectedRow")
                  |> Option.map (fun value -> value :?> int)

              let storedColumn =
                  elem.Extra.TryFind("datagrid.selectedColumn")
                  |> Option.map (fun value -> value :?> int)

              Expect.equal storedRow (Some 1) "The selected row should be mirrored in Extra"
              Expect.equal storedColumn (Some 1) "The selected column should be mirrored in Extra"

              let rects = render elem area |> selectionRects

              Expect.isTrue
                  (rects |> List.exists (fun rect -> rect.Y >= DataGrid.headerHeight))
                  "The seeded row should paint"
          }

          test "DataGrid keyboard navigation moves row and column selection" {
              let selectedRows = ResizeArray<int>()
              let selectedColumns = ResizeArray<int>()

              let elem =
                  DataGrid.create
                      theme
                      columns
                      rows
                      [ key "grid-keys"
                        DataGrid.onRowSelected (fun index -> selectedRows.Add index)
                        DataGrid.onColumnSelected (fun index -> selectedColumns.Add index) ]

              render elem area |> ignore
              elem.OnKeyDown.Value ArrowDown noModifiers
              elem.OnKeyDown.Value ArrowDown noModifiers
              elem.OnKeyDown.Value ArrowRight noModifiers
              elem.OnKeyDown.Value End noModifiers
              elem.OnKeyDown.Value Home noModifiers

              Expect.equal (List.ofSeq selectedRows) [ 0; 1; 2; 0 ] "Arrow, End and Home should move rows"
              Expect.equal (List.ofSeq selectedColumns) [ 0 ] "ArrowRight should move the column"
          }

          test "DataGrid ignores input when disabled" {
              let selectedRows = ResizeArray<int>()
              let selectedColumns = ResizeArray<int>()
              let sorted = ResizeArray<int * SortDirection>()

              let elem =
                  DataGrid.create
                      theme
                      columns
                      rows
                      [ key "grid-disabled"
                        disabled
                        DataGrid.onRowSelected (fun index -> selectedRows.Add index)
                        DataGrid.onColumnSelected (fun index -> selectedColumns.Add index)
                        DataGrid.onSort (fun (column, direction) -> sorted.Add(column, direction)) ]

              render elem area |> ignore
              pointerDown elem 50f 40f
              pointerDown elem 50f 16f
              elem.OnScroll.Value -100f
              elem.OnKeyDown.Value ArrowDown noModifiers

              Expect.isEmpty selectedRows "A disabled grid should not select rows"
              Expect.isEmpty selectedColumns "A disabled grid should not select columns"
              Expect.isEmpty sorted "A disabled grid should not sort"
              Expect.isNone elem.OnClick "A disabled grid should not be clickable"
          }

          test "DataGrid key prop overrides the stable default" {
              let elem = DataGrid.create theme columns rows [ key "results" ]
              Expect.equal elem.Key (Some "results") "The key prop should win"
          } ]
