namespace Fenix.Controls

open Fenix.Core
open Fenix.Render
open Fenix.Layout
open Fenix.Dsl
open Fenix.Platform

type TreeNode =
    { Label: string
      Children: TreeNode list }

module TreeView =
    let rowHeight = 22f
    let indentWidth = 20f
    let horizontalPadding = 8f
    let verticalPadding = 8f

    type VisibleNode =
        { Label: string
          Depth: int
          HasChildren: bool
          IsExpanded: bool }

    let flattenVisible (nodes: TreeNode list) (expanded: Set<string>) : VisibleNode list =
        let rows = ResizeArray<VisibleNode>()

        let rec walk depth (node: TreeNode) =
            let isExpanded = expanded.Contains node.Label

            rows.Add(
                { Label = node.Label
                  Depth = depth
                  HasChildren = not node.Children.IsEmpty
                  IsExpanded = isExpanded }
            )

            if isExpanded then
                node.Children |> List.iter (walk (depth + 1))

        nodes |> List.iter (walk 0)
        List.ofSeq rows

    let rowIndexAt (rows: VisibleNode list) (bounds: Rect) (point: Point) : int option =
        let localY = point.Y - (bounds.Y + verticalPadding)

        if
            rows.IsEmpty
            || point.X < bounds.X
            || point.X > bounds.X + bounds.Width
            || localY < 0f
        then
            None
        else
            let index = int (localY / rowHeight)

            if index >= 0 && index < rows.Length then
                Some index
            else
                None

    let rowAt (rows: VisibleNode list) (bounds: Rect) (point: Point) : VisibleNode option =
        rowIndexAt rows bounds point |> Option.map (fun index -> List.item index rows)

    let isTogglePoint (row: VisibleNode) (bounds: Rect) (point: Point) =
        let toggleRight =
            bounds.X + horizontalPadding + float32 (row.Depth + 1) * indentWidth

        point.X <= toggleRight

    let toggleAt (rows: VisibleNode list) (bounds: Rect) (point: Point) : VisibleNode option =
        match rowAt rows bounds point with
        | Some row when row.HasChildren && isTogglePoint row bounds point -> Some row
        | _ -> None

    let selected (label: string option) : Prop =
        fun element ->
            { element with
                Extra = element.Extra.Add("treeview.selected", box (Option.toObj label)) }

    let onSelect (handler: string -> unit) : Prop =
        fun element ->
            { element with
                Extra = element.Extra.Add("treeview.onSelect", box handler) }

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
          Width = dimensionOr 220f element.Style.Width
          Height = dimensionOr 200f element.Style.Height }

    let create
        (theme: ExtendedTheme)
        (nodes: TreeNode list)
        (expanded: Set<string>)
        (props: Prop list)
        (onToggle: string -> unit)
        : Element =
        let elem =
            { Element.Default with
                Kind = TreeView
                Key = Some "treeview" }

        let elem = List.fold (fun e p -> p e) elem props

        let initialSelected =
            match elem.Extra.TryFind "treeview.selected" with
            | Some value -> Option.ofObj (value :?> string)
            | None -> None

        let selectHandler =
            match elem.Extra.TryFind "treeview.onSelect" with
            | Some value -> Some(value :?> (string -> unit))
            | None -> None

        let extra =
            elem.Extra
            |> fun map -> map.Add(Keys.expandedNodes, box expanded)
            |> fun map -> map.Add("treeview.selected", box (Option.toObj initialSelected))

        let mutable currentExpanded = expanded
        let mutable currentSelected = initialSelected
        let mutable renderedRect: Rect option = None

        let bounds () =
            renderedRect |> Option.defaultValue (defaultRect elem)

        let select (label: string) =
            if currentSelected <> Some label then
                currentSelected <- Some label
                selectHandler |> Option.iter (fun handler -> handler label)

        let toggle (label: string) =
            currentExpanded <-
                if currentExpanded.Contains label then
                    currentExpanded.Remove label
                else
                    currentExpanded.Add label

            onToggle label

        let renderCallback
            (canvas: ICanvas)
            (element: Element)
            (result: LayoutResult)
            (mt: string -> TextStyle -> TextMetrics)
            =
            renderedRect <- Some result.Rect
            let ts = element.TextStyle |> Option.defaultValue (toTextStyle theme.Text.Primary)
            let ts2 = { ts with Size = ts.Size - 2f }

            let background = element.Background |> Option.defaultValue { Color = theme.Surface }

            canvas.DrawRect(result.Rect, Some background, element.Border)
            canvas.PushClip(result.Rect)

            let rows = flattenVisible nodes currentExpanded
            let top = result.Rect.Y + verticalPadding

            rows
            |> List.iteri (fun index row ->
                let rowTop = top + float32 index * rowHeight

                if
                    rowTop + rowHeight > result.Rect.Y
                    && rowTop < result.Rect.Y + result.Rect.Height
                then
                    let rowRect =
                        { X = result.Rect.X
                          Y = rowTop
                          Width = result.Rect.Width
                          Height = rowHeight }

                    if currentSelected = Some row.Label then
                        canvas.DrawRect(rowRect, Some { Color = theme.Accent.Subtle }, None)

                    for level in 0 .. row.Depth - 1 do
                        let guideX =
                            result.Rect.X
                            + horizontalPadding
                            + float32 level * indentWidth
                            + indentWidth / 2f

                        canvas.DrawLine(
                            { X = guideX; Y = rowTop },
                            { X = guideX; Y = rowTop + rowHeight },
                            { Width = 1f
                              Color = theme.Border.Default }
                        )

                    let x = result.Rect.X + horizontalPadding + float32 row.Depth * indentWidth

                    let bullet =
                        if row.HasChildren then
                            if row.IsExpanded then "v " else "> "
                        else
                            "  "

                    let bulletMetrics = mt bullet ts2

                    canvas.DrawText(
                        bullet,
                        { X = x
                          Y = TextLayout.lineBaseline rowTop rowHeight bulletMetrics },
                        ts2
                    )

                    let labelMetrics = mt row.Label ts

                    canvas.DrawText(
                        row.Label,
                        { X = x + bulletMetrics.Width
                          Y = TextLayout.lineBaseline rowTop rowHeight labelMetrics },
                        ts
                    ))

            element.Children
            |> List.iteri (fun index child ->
                if index < result.Children.Length then
                    Paint.paint mt canvas child result.Children.[index])

            canvas.PopClip()

        let handlePointerDown (point: Point) =
            if isEnabled elem then
                let rows = flattenVisible nodes currentExpanded
                let rect = bounds ()

                match toggleAt rows rect point with
                | Some row -> toggle row.Label
                | None ->
                    match rowAt rows rect point with
                    | Some row -> select row.Label
                    | None -> ()

        let handleKey (key: Key) (_modifiers: KeyModifiers) =
            if isEnabled elem then
                let rows = flattenVisible nodes currentExpanded

                let selectedIndex =
                    match currentSelected with
                    | Some label -> rows |> List.tryFindIndex (fun row -> row.Label = label)
                    | None -> None

                let selectAt index =
                    if index >= 0 && index < rows.Length then
                        (List.item index rows) |> fun row -> select row.Label

                match key with
                | ArrowDown -> selectAt (selectedIndex |> Option.map ((+) 1) |> Option.defaultValue 0)
                | ArrowUp ->
                    selectAt (
                        selectedIndex
                        |> Option.map (fun index -> index - 1)
                        |> Option.defaultValue (rows.Length - 1)
                    )
                | ArrowRight ->
                    match selectedIndex with
                    | Some index ->
                        let row = List.item index rows

                        if row.HasChildren && not row.IsExpanded then
                            toggle row.Label
                    | None -> ()
                | ArrowLeft ->
                    match selectedIndex with
                    | Some index ->
                        let row = List.item index rows

                        if row.HasChildren && row.IsExpanded then
                            toggle row.Label
                    | None -> ()
                | Enter
                | Space ->
                    match selectedIndex with
                    | Some index ->
                        let row = List.item index rows

                        if row.HasChildren then
                            toggle row.Label
                        else
                            select row.Label
                    | None -> ()
                | _ -> ()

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
            OnKeyDown = Some handleKey }
        |> Semantics.withDefaults
            { Semantics.Default with
                Role = Some Role.Tree
                Items =
                    flattenVisible nodes expanded
                    |> List.map (fun row ->
                        { Semantics.item row.Label with
                            Selected = (initialSelected = Some row.Label)
                            Expanded = if row.HasChildren then Some row.IsExpanded else None
                            Level = row.Depth }) }
