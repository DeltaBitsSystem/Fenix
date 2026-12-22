/// Rules shared by measure and arrange for sizes that depend on the parent: percentages,
/// fill inside a scroll axis, absolute placement and grid tracks. Both passes call the same
/// functions, so a child measured at one size is arranged at the same size.
module Fenix.Layout.Resolve

open Fenix.Core

let isFinite (value: float32) = System.Single.IsFinite value

let isAbsolute (node: LayoutNode) =
    match node.Layout.Position with
    | Absolute _ -> true
    | Flow -> false

/// A percentage of a known extent becomes pixels. Against an unbounded extent there is nothing
/// to take a share of, so it falls back to the content size.
let dim (extent: float32) (value: Dim option) =
    match value with
    | Some(Percent percent) when isFinite extent -> Some(Px(max 0f (extent * percent / 100f)))
    | Some(Percent _) -> None
    | other -> other

/// The smallest main size a shrinking line may give a child: its `MinWidth`/`MinHeight`. A pixel
/// width is a flex basis and shrinks like any other, as in CSS; content with fixed geometry
/// (drawings, images, icons) opts out with `Shrink = 0`.
let shrinkFloor isRow (layout: LayoutProps) =
    if isRow then layout.MinWidth else layout.MinHeight

/// An offset in pixels, or None when the offset is unset or cannot be resolved.
let offset (extent: float32) (value: Dim option) =
    match dim extent value with
    | Some(Px pixels) -> Some pixels
    | _ -> None

/// Rewrites a child's sizes against its parent's content box, so the rest of layout only sees
/// pixels, flex weights, fill and auto.
/// `viewportWidth`/`viewportHeight` are set on the axis the parent scrolls: content there is
/// measured unbounded, and `Fill` or a percentage means a share of the visible viewport instead.
let child
    (contentWidth: float32)
    (contentHeight: float32)
    (viewportWidth: float32 option)
    (viewportHeight: float32 option)
    (node: LayoutNode)
    =
    let layout = node.Layout

    let axis extent viewport value =
        match viewport, value with
        | Some visible, Some Dim.Fill when isFinite visible -> Some(Px visible)
        | Some visible, Some(Percent _) when isFinite visible -> dim visible value
        | _ -> dim extent value

    let width, height =
        match layout.Position with
        | Absolute placement ->
            // Offsets on both sides stretch the child between them, the way a pinned panel is drawn.
            let between extent near far declared =
                match offset extent near, offset extent far with
                | Some a, Some b when isFinite extent -> Some(Px(max 0f (extent - a - b)))
                | _ -> dim extent declared

            between contentWidth placement.Left placement.Right layout.Width,
            between contentHeight placement.Top placement.Bottom layout.Height
        | Flow -> axis contentWidth viewportWidth layout.Width, axis contentHeight viewportHeight layout.Height

    let basis =
        match layout.Basis with
        | Some(Percent _) -> None
        | other -> other

    if width = layout.Width && height = layout.Height && basis = layout.Basis then
        node
    else
        { node with
            Layout =
                { layout with
                    Width = width
                    Height = height
                    Basis = basis } }

/// Places an absolutely positioned child of `size` (margins excluded) inside `content`.
let place (content: Rect) (placement: Placement) (margin: Edges) (size: Size) : Rect =
    let axis start extent near far anchor size marginNear marginFar =
        let point, defaultAnchor =
            match offset extent near, offset extent far with
            | Some a, Some _ -> start + a, 0f
            | Some a, None -> start + a, 0f
            | None, Some b -> start + extent - b, 1f
            | None, None -> start, 0f

        let anchor = defaultArg anchor defaultAnchor
        let position = point - anchor * (size + marginNear + marginFar) + marginNear

        if placement.ClampInside then
            let lowest = start + marginNear
            let highest = start + extent - size - marginFar

            if highest < lowest then
                lowest
            else
                min highest (max lowest position)
        else
            position

    let anchorX = placement.Anchor |> Option.map _.X
    let anchorY = placement.Anchor |> Option.map _.Y

    { X = axis content.X content.Width placement.Left placement.Right anchorX size.Width margin.Left margin.Right
      Y = axis content.Y content.Height placement.Top placement.Bottom anchorY size.Height margin.Top margin.Bottom
      Width = size.Width
      Height = size.Height }

/// Cell of one grid child: its row, first column and the number of columns it covers.
type GridCell = { Row: int; Column: int; Span: int }

/// Assigns flow children to cells left to right; a child that does not fit in what is left of
/// a row starts the next one.
let gridCells (columnCount: int) (children: LayoutNode[]) =
    let columnCount = max 1 columnCount
    let mutable row = 0
    let mutable column = 0

    children
    |> Array.map (fun child ->
        let span = min columnCount (max 1 child.Layout.GridSpan)

        if column + span > columnCount then
            row <- row + 1
            column <- 0

        let cell =
            { Row = row
              Column = column
              Span = span }

        column <- column + span

        if column >= columnCount then
            row <- row + 1
            column <- 0

        cell)

/// The template with its columns settled for `contentWidth`: an auto-fitting grid becomes equal tracks.
let fitColumns (template: GridTemplate) (gap: float32) (contentWidth: float32) (childCount: int) =
    match template.MinColumn with
    | None -> template
    | Some minimum ->
        let most = max 1 childCount

        let count =
            if isFinite contentWidth then
                int ((contentWidth + gap) / (max 1f minimum + gap)) |> max 1 |> min most
            else
                most

        { template with
            Columns = List.replicate count (Dim.Fr 1f) }

/// Track widths for a grid `contentWidth` wide. `autoWidth column` gives the widest single-span
/// cell in a column; it is used for `Auto` tracks, and for `Fr` and `Percent` tracks when the
/// width is unbounded, since a share of infinity has no meaning.
let gridColumns (template: GridTemplate) (gap: float32) (contentWidth: float32) (autoWidth: int -> float32) =
    let tracks =
        if template.Columns.IsEmpty then
            [ Dim.Fr 1f ]
        else
            template.Columns

    let tracks = List.toArray tracks
    let bounded = isFinite contentWidth

    let weight track =
        match track with
        | Dim.Fr value when bounded -> max 0f value
        | Dim.Fill when bounded -> 1f
        | _ -> 0f

    let fixedWidth index track =
        match track with
        | Dim.Px value -> max 0f value
        | Dim.Percent percent when bounded -> max 0f (contentWidth * percent / 100f)
        | Dim.Fr _
        | Dim.Fill when bounded -> 0f
        | _ -> autoWidth index

    let widths = tracks |> Array.mapi fixedWidth
    let totalWeight = tracks |> Array.sumBy weight

    if totalWeight > 0f then
        let gaps = gap * float32 (tracks.Length - 1)
        let free = max 0f (contentWidth - Array.sum widths - gaps)

        tracks
        |> Array.iteri (fun index track ->
            let share = weight track

            if share > 0f then
                widths[index] <- free * share / totalWeight)

    widths

/// Left edge of every track relative to the grid's content box.
let trackStarts (widths: float32[]) (gap: float32) =
    let starts = Array.zeroCreate widths.Length
    let mutable position = 0f

    for index in 0 .. widths.Length - 1 do
        starts[index] <- position
        position <- position + widths[index] + gap

    starts

let spanWidth (widths: float32[]) (gap: float32) (cell: GridCell) =
    let last = min (widths.Length - 1) (cell.Column + cell.Span - 1)
    let mutable total = 0f

    for index in cell.Column .. last do
        total <- total + widths[index]

    total + gap * float32 (last - cell.Column)
