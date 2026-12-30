module Fenix.Layout.Arrange

open Fenix.Core

[<AutoOpen>]
module private AxisHelpers =
    let mainSize isRow (s: Size) = if isRow then s.Width else s.Height
    let crossSize isRow (s: Size) = if isRow then s.Height else s.Width

    let mainRect isRow (r: Rect) = if isRow then r.Width else r.Height
    let crossRect isRow (r: Rect) = if isRow then r.Height else r.Width

    let setMain isRow v (s: Size) =
        if isRow then
            { s with Width = v }
        else
            { s with Height = v }

    let mainDim isRow (p: LayoutProps) = if isRow then p.Width else p.Height

    let mainMin isRow (p: LayoutProps) =
        if isRow then p.MinWidth else p.MinHeight

    let mainMax isRow (p: LayoutProps) =
        if isRow then p.MaxWidth else p.MaxHeight

let private flexBaseSize availableMain isRow (child: LayoutNode, result: MeasureResult) =
    match child.Layout.Basis with
    | Some(Dim.Px value) -> max 0f value
    | Some Dim.Fill -> max 0f availableMain
    | Some(Fr _) -> 0f
    | Some Auto
    | Some(Percent _) -> mainSize isRow result.DesiredSize
    | None when Measure.scrollTakesLeftover isRow child -> 0f
    | None ->
        match mainDim isRow child.Layout with
        | Some(Fr _) -> 0f
        | _ -> mainSize isRow result.DesiredSize

let private flexGrowWeight isRow (child: LayoutNode) =
    if child.Layout.Grow > 0f then
        child.Layout.Grow
    else
        match child.Layout.Basis, mainDim isRow child.Layout with
        | Some(Fr value), _
        | _, Some(Fr value) -> max 0f value
        | _ -> 0f

let private arrangeMainSizes
    (contentMain: float32)
    (layout: LayoutProps)
    isRow
    (children: (LayoutNode * MeasureResult)[])
    =
    let gap = max 0f layout.Gap
    let totalGap = gap * max 0f (float32 (children.Length - 1))
    let sizes = children |> Array.map (flexBaseSize contentMain isRow)

    for i = 0 to children.Length - 1 do
        let child = fst children.[i]
        let minimum = Option.defaultValue 0f (mainMin isRow child.Layout)
        let maximum = Option.defaultValue infinityf (mainMax isRow child.Layout)
        sizes.[i] <- min maximum (max minimum sizes.[i])

    let floors =
        children
        |> Array.map (fun (child, _) -> Option.defaultValue 0f (Resolve.shrinkFloor isRow child.Layout))

    let redistribute isGrow space =
        let mutable remaining = space

        let mutable active =
            [| 0 .. children.Length - 1 |]
            |> Array.filter (fun i ->
                let child = fst children.[i]

                if isGrow then
                    flexGrowWeight isRow child > 0f
                else
                    child.Layout.Shrink > 0f)

        while remaining > 0.01f && active.Length > 0 do
            let weightTotal =
                active
                |> Array.sumBy (fun i ->
                    let child = fst children.[i]

                    if isGrow then
                        flexGrowWeight isRow child
                    else
                        child.Layout.Shrink)

            if weightTotal <= 0f then
                remaining <- 0f
            else
                let mutable consumed = 0f
                let stillActive = ResizeArray<int>()

                for i in active do
                    let child = fst children.[i]

                    let weight =
                        if isGrow then
                            flexGrowWeight isRow child
                        else
                            child.Layout.Shrink

                    let share = remaining * weight / weightTotal
                    let minimum = floors.[i]
                    let maximum = Option.defaultValue infinityf (mainMax isRow child.Layout)
                    let oldSize = sizes.[i]

                    let newSize =
                        if isGrow then
                            min maximum (oldSize + share)
                        else
                            max minimum (oldSize - share)

                    sizes.[i] <- newSize
                    consumed <- consumed + (if isGrow then newSize - oldSize else oldSize - newSize)

                    let atLimit = if isGrow then newSize >= maximum else newSize <= minimum

                    if not atLimit then
                        stillActive.Add i

                if consumed <= 0.01f then
                    remaining <- 0f
                else
                    remaining <- max 0f (remaining - consumed)
                    active <- stillActive.ToArray()

    // Scroll content overflows instead of shrinking; the scroll viewport
    // clips and offsets it at paint time.
    let remaining =
        if layout.Overflow = Overflow.Scroll then
            0f
        else
            contentMain - (Array.sum sizes) - totalGap

    if remaining > 0f then
        redistribute true remaining
    elif remaining < 0f then
        redistribute false (-remaining)

    children
    |> Array.mapi (fun i (child, result) ->
        child,
        { result with
            DesiredSize = setMain isRow sizes.[i] result.DesiredSize })

let rec private positionLine
    (contentRect: Rect)
    (children: (LayoutNode * MeasureResult)[])
    (crossStart: float32)
    (crossSpace: float32)
    (parentLayout: LayoutProps)
    isRow
    : ArrangeResult[] =
    if children.Length = 0 then
        [||]
    else
        let mainOrigin = if isRow then contentRect.X else contentRect.Y
        let crossOrigin = if isRow then contentRect.Y else contentRect.X
        let gap = max 0f parentLayout.Gap
        let count = children.Length

        let sizedChildren =
            arrangeMainSizes (mainRect isRow contentRect) parentLayout isRow children

        let slotMainSizes =
            sizedChildren |> Array.map (fun (_, r) -> mainSize isRow r.DesiredSize)

        let totalMain = slotMainSizes |> Array.sum
        let totalGap = gap * max 0f (float32 (count - 1))

        let mainPositions =
            match parentLayout.Justify with
            | Justify.Start ->
                let mutable pos = 0f

                slotMainSizes
                |> Array.map (fun slotMain ->
                    let p = pos
                    pos <- pos + slotMain + gap
                    p)

            | Justify.End ->
                let offset = max 0f (mainRect isRow contentRect - totalMain - totalGap)
                let mutable pos = offset

                slotMainSizes
                |> Array.map (fun slotMain ->
                    let p = pos
                    pos <- pos + slotMain + gap
                    p)

            | Justify.Center ->
                let offset = (mainRect isRow contentRect - totalMain - totalGap) / 2f
                let mutable pos = offset

                slotMainSizes
                |> Array.map (fun slotMain ->
                    let p = pos
                    pos <- pos + slotMain + gap
                    p)

            | Justify.SpaceBetween ->
                let spacing =
                    if count > 1 then
                        max 0f ((mainRect isRow contentRect - totalMain) / (float32 (count - 1)))
                    else
                        0f

                let mutable pos = 0f

                slotMainSizes
                |> Array.map (fun slotMain ->
                    let p = pos
                    pos <- pos + slotMain + spacing
                    p)

        sizedChildren
        |> Array.mapi (fun i (c, r) ->
            let desired = r.DesiredSize
            let m = c.Layout.Margin
            let marginMain = if isRow then m.Left + m.Right else m.Top + m.Bottom
            let marginCross = if isRow then m.Top + m.Bottom else m.Left + m.Right
            let childMain = mainSize isRow desired
            let align = Option.defaultValue parentLayout.Align c.Layout.AlignSelf

            let fillCross =
                match (if isRow then c.Layout.Height else c.Layout.Width) with
                | Some Dim.Fill -> true
                | _ -> false

            let explicitCross =
                c.Layout.AspectRatio.IsSome
                || match (if isRow then c.Layout.Height else c.Layout.Width) with
                   | Some(Dim.Px _) -> true
                   | _ -> false

            // Fill and stretch still honour the child's own bounds, so a capped column centres.
            let crossMinimum =
                Option.defaultValue 0f (if isRow then c.Layout.MinHeight else c.Layout.MinWidth)

            let crossMaximum =
                Option.defaultValue infinityf (if isRow then c.Layout.MaxHeight else c.Layout.MaxWidth)

            let bounded value =
                min crossMaximum (max crossMinimum value)

            let childCross =
                if fillCross then
                    bounded (crossSpace - marginCross) + marginCross
                else
                    match align with
                    | Align.Stretch when not explicitCross -> bounded (crossSpace - marginCross) + marginCross
                    | _ -> crossSize isRow desired

            let crossPos =
                match align with
                | Align.Start -> 0f
                | Align.Center -> (crossSpace - childCross - marginCross) / 2f
                | Align.End -> max 0f (crossSpace - childCross - marginCross)
                | Align.Stretch -> 0f

            let mainOriginPos = mainOrigin + mainPositions.[i]
            let crossOriginPos = crossOrigin + crossStart + crossPos

            let slotRect =
                if isRow then
                    { X = mainOriginPos
                      Y = crossOriginPos
                      Width = childMain
                      Height = childCross }
                else
                    { X = crossOriginPos
                      Y = mainOriginPos
                      Width = childCross
                      Height = childMain }

            let childRect =
                { X = slotRect.X + (if isRow then m.Left else m.Top)
                  Y = slotRect.Y + (if isRow then m.Top else m.Left)
                  Width = max 0f (slotRect.Width - marginMain)
                  Height = max 0f (slotRect.Height - marginCross) }

            arrange childRect c r)

and private arrangeAbsolute (contentRect: Rect) (child: LayoutNode) (result: MeasureResult) =
    match child.Layout.Position with
    | Absolute placement ->
        let margin = child.Layout.Margin

        let size =
            { Width = max 0f (result.DesiredSize.Width - margin.Left - margin.Right)
              Height = max 0f (result.DesiredSize.Height - margin.Top - margin.Bottom) }

        arrange (Resolve.place contentRect placement margin size) child result
    | Flow -> arrange contentRect child result

and private arrangeGrid (contentRect: Rect) (layout: LayoutProps) (template: GridTemplate) (children: LayoutNode[]) =
    let columnGap = max 0f layout.Gap
    let rowGap = max 0f (defaultArg template.RowGap layout.Gap)

    let widths, cells, rowHeights, results =
        Measure.gridSolve Measure.measure template columnGap contentRect.Width children

    let columnStarts = Resolve.trackStarts widths columnGap
    let rowStarts = Resolve.trackStarts rowHeights rowGap

    Array.mapi
        (fun index (child: LayoutNode) ->
            let cell: Resolve.GridCell = cells[index]
            let result: MeasureResult = results[index]
            let margin = child.Layout.Margin
            let cellWidth = Resolve.spanWidth widths columnGap cell
            let rowHeight = rowHeights[cell.Row]
            let align = Option.defaultValue layout.Align child.Layout.AlignSelf

            let width =
                match child.Layout.Width with
                | Some(Dim.Px value) -> min value cellWidth
                | _ -> cellWidth

            let height =
                match align, child.Layout.Height with
                | _, Some(Dim.Px value) -> min value rowHeight
                | Align.Stretch, _ -> rowHeight
                | _ -> min rowHeight result.DesiredSize.Height

            let y =
                match align with
                | Align.Center -> (rowHeight - height) / 2f
                | Align.End -> rowHeight - height
                | Align.Start
                | Align.Stretch -> 0f

            let rect =
                { X = contentRect.X + columnStarts[cell.Column] + margin.Left
                  Y = contentRect.Y + rowStarts[cell.Row] + y + margin.Top
                  Width = max 0f (width - margin.Left - margin.Right)
                  Height = max 0f (height - margin.Top - margin.Bottom) }

            arrange rect child result)
        children

/// A node arranged before in the same rectangle from the same measured children keeps its result;
/// measuring it again drops it.
and arrange (rect: Rect) (node: LayoutNode) (measureResult: MeasureResult) : ArrangeResult =
    match node.CachedArrange, node.CachedMeasure with
    | Some arranged, Some measured when
        node.IsArrangeValid
        && arranged.Rect = rect
        && obj.ReferenceEquals(measured.Children, measureResult.Children)
        ->
        arranged
    | _ ->
        let result = arrangeContent rect node measureResult

        node.CachedArrange <-
            match node.CachedMeasure with
            | Some measured when obj.ReferenceEquals(measured.Children, measureResult.Children) -> Some result
            | _ -> None

        result

and private arrangeContent (rect: Rect) (node: LayoutNode) (measureResult: MeasureResult) : ArrangeResult =
    node.IsArrangeValid <- true
    let p = node.Layout
    let isRow = p.Direction = Direction.Row

    let contentRect =
        { X = rect.X + p.Padding.Left
          Y = rect.Y + p.Padding.Top
          Width = max 0f (rect.Width - p.Padding.Left - p.Padding.Right)
          Height = max 0f (rect.Height - p.Padding.Top - p.Padding.Bottom) }

    if node.Children.Length = 0 then
        { Rect = rect; Children = [||] }
    else
        let contentConstraint =
            { MinWidth = 0f
              MaxWidth = contentRect.Width
              MinHeight = 0f
              MaxHeight = contentRect.Height }

        let children = Measure.resolveChildren node contentConstraint
        let results: ArrangeResult[] = Array.zeroCreate children.Length

        let flowIndexes =
            [| 0 .. children.Length - 1 |]
            |> Array.filter (fun index -> not (Resolve.isAbsolute children[index]))

        for index in 0 .. children.Length - 1 do
            if Resolve.isAbsolute children[index] then
                results[index] <- arrangeAbsolute contentRect children[index] measureResult.Children[index]

        let flowChildren = flowIndexes |> Array.map (fun index -> children[index])

        let flowMeasures =
            flowIndexes |> Array.map (fun index -> measureResult.Children[index])

        let flowResults =
            match p.Direction with
            | Direction.Overlay ->
                Array.map2
                    (fun (child: LayoutNode) (result: MeasureResult) ->
                        let margin = child.Layout.Margin
                        let availableWidth = max 0f (contentRect.Width - margin.Left - margin.Right)
                        let availableHeight = max 0f (contentRect.Height - margin.Top - margin.Bottom)

                        let width =
                            match child.Layout.Width with
                            | Some Dim.Fill -> availableWidth
                            | Some(Dim.Px value) -> max 0f value
                            | _ -> max 0f (min (result.DesiredSize.Width - margin.Left - margin.Right) availableWidth)

                        let height =
                            match child.Layout.Height with
                            | Some Dim.Fill -> availableHeight
                            | Some(Dim.Px value) -> max 0f value
                            | _ ->
                                max 0f (min (result.DesiredSize.Height - margin.Top - margin.Bottom) availableHeight)

                        let childRect =
                            { X = contentRect.X + margin.Left
                              Y = contentRect.Y + margin.Top
                              Width = width
                              Height = height }

                        arrange childRect child result)
                    flowChildren
                    flowMeasures
            | Direction.Grid template -> arrangeGrid contentRect p template flowChildren
            | Direction.Row
            | Direction.Column ->
                let pairs = Array.zip flowChildren flowMeasures

                if p.Wrap = Wrap.Wrap then
                    let gap = max 0f p.Gap
                    let contentMain = mainRect isRow contentRect
                    let lines = ResizeArray<ResizeArray<LayoutNode * MeasureResult>>()
                    let mutable currentLine = ResizeArray<LayoutNode * MeasureResult>()
                    let mutable lineMainUsed = 0f

                    for (c, r) in pairs do
                        let childMain = mainSize isRow r.DesiredSize

                        let willFit =
                            lineMainUsed = 0f
                            || (lineMainUsed + childMain + (if currentLine.Count > 0 then gap else 0f))
                               <= contentMain

                        if willFit then
                            if currentLine.Count > 0 then
                                lineMainUsed <- lineMainUsed + gap

                            lineMainUsed <- lineMainUsed + childMain
                            currentLine.Add(c, r)
                        else
                            if currentLine.Count > 0 then
                                lines.Add(currentLine)

                            currentLine <- ResizeArray<LayoutNode * MeasureResult>()
                            currentLine.Add(c, r)
                            lineMainUsed <- childMain

                    if currentLine.Count > 0 then
                        lines.Add(currentLine)

                    let allResults = ResizeArray<ArrangeResult>()
                    let mutable crossAccum = 0f

                    for line in lines do
                        let lineArr = line.ToArray()

                        let lineCross =
                            lineArr |> Array.map (fun (_, r) -> crossSize isRow r.DesiredSize) |> Array.max

                        let arranged = positionLine contentRect lineArr crossAccum lineCross p isRow
                        allResults.AddRange(arranged)
                        crossAccum <- crossAccum + lineCross + gap

                    allResults.ToArray()
                else
                    positionLine contentRect pairs 0f (crossRect isRow contentRect) p isRow

        Array.iteri (fun position index -> results[index] <- flowResults[position]) flowIndexes
        { Rect = rect; Children = results }
