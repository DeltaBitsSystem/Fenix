module Fenix.Layout.Measure

open System
open Fenix.Core

[<AutoOpen>]
module private AxisHelpers =
    let mainSize isRow (s: Size) = if isRow then s.Width else s.Height
    let crossSize isRow (s: Size) = if isRow then s.Height else s.Width

    let setMain isRow v (s: Size) =
        if isRow then
            { s with Width = v }
        else
            { s with Height = v }

    let setCross isRow v (s: Size) =
        if isRow then
            { s with Height = v }
        else
            { s with Width = v }

    let mainDim isRow (p: LayoutProps) = if isRow then p.Width else p.Height
    let crossDim isRow (p: LayoutProps) = if isRow then p.Height else p.Width

    let mainMin isRow (p: LayoutProps) =
        if isRow then p.MinWidth else p.MinHeight

    let mainMax isRow (p: LayoutProps) =
        if isRow then p.MaxWidth else p.MaxHeight

    let padMain isRow (p: LayoutProps) =
        if isRow then
            p.Padding.Left + p.Padding.Right
        else
            p.Padding.Top + p.Padding.Bottom

    let padCross isRow (p: LayoutProps) =
        if isRow then
            p.Padding.Top + p.Padding.Bottom
        else
            p.Padding.Left + p.Padding.Right

    let marginMain isRow (p: LayoutProps) =
        if isRow then
            p.Margin.Left + p.Margin.Right
        else
            p.Margin.Top + p.Margin.Bottom

    let shrinkFloor isRow (p: LayoutProps) = Resolve.shrinkFloor isRow p

    let crossMin isRow (p: LayoutProps) =
        if isRow then p.MinHeight else p.MinWidth

    let crossMax isRow (p: LayoutProps) =
        if isRow then p.MaxHeight else p.MaxWidth

    let marginCross isRow (p: LayoutProps) =
        if isRow then
            p.Margin.Top + p.Margin.Bottom
        else
            p.Margin.Left + p.Margin.Right

let private intersectConstraint (node: LayoutNode) (c: LayoutConstraint) =
    { MinWidth = max c.MinWidth (Option.defaultValue 0f node.Layout.MinWidth)
      MaxWidth = min c.MaxWidth (Option.defaultValue infinityf node.Layout.MaxWidth)
      MinHeight = max c.MinHeight (Option.defaultValue 0f node.Layout.MinHeight)
      MaxHeight = min c.MaxHeight (Option.defaultValue infinityf node.Layout.MaxHeight) }

/// What the content may take. A node of a declared size measures its children in that size, not in
/// all that its parent offers, or the space that they share out would not be the one they get.
let private contentConstraintOf (node: LayoutNode) (nodeConstraint: LayoutConstraint) =
    let within dimension maximum =
        match dimension with
        | Some(Dim.Px value) -> min maximum value
        | _ -> maximum

    let own =
        { nodeConstraint with
            MaxWidth = within node.Layout.Width nodeConstraint.MaxWidth
            MaxHeight = within node.Layout.Height nodeConstraint.MaxHeight }

    own.Deflate node.Layout.Padding

let private applyDeclaredDimensions (node: LayoutNode) (constraint': LayoutConstraint) (desiredWithMargin: Size) =
    let margin = node.Layout.Margin
    let desired = Size.deflate margin desiredWithMargin

    // Fill against an unbounded constraint has nothing to fill and keeps the content size; the
    // parent's arrange pass still stretches it to the slot it gives.
    let resolve dimension maximum current marginSize =
        match dimension with
        | Some(Dim.Px value) -> value
        | Some Dim.Fill when Resolve.isFinite maximum -> max 0f (maximum - marginSize)
        | Some(Dim.Percent percent) when Resolve.isFinite maximum -> max 0f ((maximum - marginSize) * percent / 100f)
        | _ -> current

    let marginWidth = margin.Left + margin.Right
    let marginHeight = margin.Top + margin.Bottom

    let sized =
        { Width = resolve node.Layout.Width constraint'.MaxWidth desired.Width marginWidth
          Height = resolve node.Layout.Height constraint'.MaxHeight desired.Height marginHeight }

    let declared dimension maximum =
        match dimension with
        | Some(Dim.Px _)
        | Some(Dim.Percent _) -> true
        | Some Dim.Fill -> Resolve.isFinite maximum
        | _ -> false

    let sized =
        match node.Layout.AspectRatio with
        | Some ratio when ratio > 0f ->
            let maxWidth = constraint'.MaxWidth - marginWidth
            let maxHeight = constraint'.MaxHeight - marginHeight

            match
                declared node.Layout.Width constraint'.MaxWidth, declared node.Layout.Height constraint'.MaxHeight
            with
            | true, true -> sized
            | true, false ->
                { sized with
                    Height = sized.Width / ratio }
            | false, true ->
                { sized with
                    Width = sized.Height * ratio }
            | false, false ->
                let width =
                    match Resolve.isFinite maxWidth, Resolve.isFinite maxHeight with
                    | true, true -> min maxWidth (maxHeight * ratio)
                    | true, false -> maxWidth
                    | false, true -> maxHeight * ratio
                    | false, false -> sized.Width

                { Width = max 0f width
                  Height = max 0f width / ratio }
        | _ -> sized

    constraint'.Clamp(Size.inflate margin sized)

let private resolveFr (children: LayoutNode[]) (availableMain: float32) isRow =
    let totalFr =
        children
        |> Array.sumBy (fun c ->
            match mainDim isRow c.Layout with
            | Some(Fr v) -> v
            | _ -> 0f)

    if totalFr = 0f then
        children
    else
        let frUnit = availableMain / totalFr

        children
        |> Array.map (fun c ->
            match mainDim isRow c.Layout with
            | Some(Fr v) ->
                let raw = frUnit * v
                let cap = Option.defaultValue infinityf (mainMax isRow c.Layout)
                let px = min raw cap

                if isRow then
                    { c with
                        Layout = { c.Layout with Width = Some(Px px) } }
                else
                    { c with
                        Layout = { c.Layout with Height = Some(Px px) } }
            | _ -> c)

let private childConstraint (child: LayoutNode) (contentConstraint: LayoutConstraint) isRow (mainCap: float32 option) =
    let mainAvail =
        if isRow then
            contentConstraint.MaxWidth
        else
            contentConstraint.MaxHeight

    let crossAvail =
        if isRow then
            contentConstraint.MaxHeight
        else
            contentConstraint.MaxWidth

    let mainMaxVal =
        let declared =
            match mainDim isRow child.Layout with
            | Some(Px v) -> v
            | Some Dim.Fill -> mainAvail
            | _ -> mainAvail

        let declared =
            match child.Layout.Basis with
            | Some(Px basis) when child.Layout.Grow <= 0f -> min declared basis
            | _ -> declared

        match mainCap with
        | Some cap -> min declared cap
        | None -> declared

    let crossMaxVal =
        match crossDim isRow child.Layout with
        | Some(Px v) -> v
        | Some Dim.Fill -> crossAvail
        | None
        | Some Auto
        | Some(Fr _)
        | Some(Percent _) -> crossAvail

    if isRow then
        { MinWidth = 0f
          MaxWidth = mainMaxVal
          MinHeight = 0f
          MaxHeight = crossMaxVal }
    else
        { MinWidth = 0f
          MaxWidth = crossMaxVal
          MinHeight = 0f
          MaxHeight = mainMaxVal }

type private SpaceMode =
    | Grow
    | Shrink

let private redistributeSpace
    (pairs: (LayoutNode * MeasureResult)[])
    (space: float32)
    isRow
    (mode: SpaceMode)
    (contentFloor: LayoutNode -> float32)
    =
    let isGrow = mode = Grow

    if
        (isGrow && (space <= 0f || not (System.Single.IsFinite space)))
        || (not isGrow && space <= 0f)
    then
        pairs
    else
        let epsilon = 0.01f

        let getWeight =
            if isGrow then
                (fun c -> c.Layout.Grow)
            else
                (fun c -> c.Layout.Shrink)

        let getBound = if isGrow then mainMax isRow else shrinkFloor isRow
        let defaultBound = if isGrow then infinityf else 0f

        let boundOf (c: LayoutNode) =
            let declared = Option.defaultValue defaultBound (getBound c.Layout)
            if isGrow then declared else max declared (contentFloor c)

        let rec loop
            (todo: (LayoutNode * MeasureResult)[])
            (spaceLeft: float32)
            (done': (LayoutNode * MeasureResult)[])
            =
            let weightTotal = todo |> Array.sumBy (fun (c, _) -> getWeight c)

            if weightTotal = 0f || spaceLeft <= epsilon then
                done' |> Array.append todo
            else
                let mutable remAfter = spaceLeft

                let results =
                    todo
                    |> Array.map (fun (c, r) ->
                        let share = spaceLeft * (getWeight c / weightTotal)
                        let currentMain = mainSize isRow r.DesiredSize
                        let bound = boundOf c

                        let newMain, consumed =
                            if isGrow then
                                let nm = min (currentMain + share) bound
                                nm, nm - currentMain
                            else
                                let nm = max bound (currentMain - share)
                                nm, currentMain - nm

                        remAfter <- remAfter - consumed

                        (c,
                         { r with
                             DesiredSize = setMain isRow newMain r.DesiredSize }))

                let atLimit, notAtLimit =
                    results
                    |> Array.partition (fun (c, r) ->
                        let currentMain = mainSize isRow r.DesiredSize
                        let bound = boundOf c

                        if isGrow then
                            currentMain >= bound
                        else
                            currentMain <= bound)

                if remAfter > epsilon && notAtLimit.Length > 0 then
                    loop notAtLimit remAfter (done' |> Array.append atLimit)
                else
                    done' |> Array.append results

        let weighted = pairs |> Array.filter (fun (c, _) -> getWeight c > 0f)
        let unweighted = pairs |> Array.filter (fun (c, _) -> getWeight c = 0f)

        let originalOrder =
            System.Collections.Generic.Dictionary<LayoutNode, int>(HashIdentity.Reference)

        pairs |> Array.iteri (fun index (child, _) -> originalOrder.[child] <- index)

        loop weighted space unweighted |> Array.sortBy (fun (c, _) -> originalOrder.[c])

let private applyGrow (pairs: (LayoutNode * MeasureResult)[]) (remaining: float32) isRow =
    redistributeSpace pairs remaining isRow Grow (fun _ -> 0f)

/// In a column, a child whose height comes from its content keeps that height when siblings overflow, as CSS's
/// `min-height: auto` does: otherwise a `Fill` sibling squeezes fixed chrome until its text overlaps. Rows keep
/// shrinking below content so wrapping text can reflow narrower; scroll containers exist to be smaller than their
/// content.
let private applyShrink (pairs: (LayoutNode * MeasureResult)[]) (overflow: float32) isRow =
    let contentFloors =
        System.Collections.Generic.Dictionary<LayoutNode, float32>(HashIdentity.Reference)

    if not isRow then
        for c, r in pairs do
            let automatic =
                match mainDim isRow c.Layout, c.Layout.Basis with
                | (None | Some Auto), None -> true
                | _ -> false

            if automatic && c.Layout.Overflow <> Overflow.Scroll then
                contentFloors[c] <- mainSize isRow r.DesiredSize

    let floor (c: LayoutNode) =
        match contentFloors.TryGetValue c with
        | true, value -> value
        | _ -> 0f

    redistributeSpace pairs overflow isRow Shrink floor

/// A growing scroll container is there to take the space its siblings leave. Starting it from
/// zero instead of its content keeps a long list from squeezing the fixed chrome around it.
let scrollTakesLeftover isRow (child: LayoutNode) =
    child.Layout.Grow > 0f
    && child.Layout.Overflow = Overflow.Scroll
    && (match mainDim isRow child.Layout with
        | Some(Dim.Px _) -> false
        | _ -> true)

let private applyBasis (pairs: (LayoutNode * MeasureResult)[]) (availableMain: float32) isRow =
    pairs
    |> Array.map (fun (c, r) ->
        let basis =
            match c.Layout.Basis with
            | Some(Dim.Px value) -> Some value
            | Some Dim.Fill -> Some availableMain
            | Some _ -> None
            | None when scrollTakesLeftover isRow c -> Some 0f
            | None -> None

        match basis with
        | Some value ->
            let minimum = Option.defaultValue 0f (mainMin isRow c.Layout)

            c,
            { r with
                DesiredSize = setMain isRow (max minimum value) r.DesiredSize }
        | None -> c, r)

let private applyCrossStretch (pairs: (LayoutNode * MeasureResult)[]) isRow (parentAlign: Align) (lineCross: float32) =
    pairs
    |> Array.map (fun (c, r) ->
        let align = Option.defaultValue parentAlign c.Layout.AlignSelf
        let crossDim = crossDim isRow c.Layout

        let explicitCross =
            c.Layout.AspectRatio.IsSome
            || match crossDim with
               | Some(Dim.Px _) -> true
               | _ -> false

        if align = Stretch && not explicitCross then
            let targetCross =
                max (crossSize isRow r.DesiredSize) lineCross
                |> max (Option.defaultValue 0f (crossMin isRow c.Layout))
                |> min (Option.defaultValue infinityf (crossMax isRow c.Layout))

            let adjusted = setCross isRow targetCross r.DesiredSize
            (c, { r with DesiredSize = adjusted })
        else
            (c, r))

let private noWrapLayout
    (pairs: (LayoutNode * MeasureResult)[])
    (availableMain: float32)
    (availableCross: float32)
    (layout: LayoutProps)
    isRow
    =
    let pairs = applyBasis pairs availableMain isRow
    let gap = max 0f layout.Gap
    let totalGap = gap * max 0f (float32 (pairs.Length - 1))
    let totalDesired = pairs |> Array.sumBy (fun (_, r) -> mainSize isRow r.DesiredSize)
    let remaining = availableMain - totalDesired - totalGap

    let sizedPairs =
        if remaining > 0f then
            applyGrow pairs remaining isRow
        elif remaining < 0f then
            applyShrink pairs (-remaining) isRow
        else
            pairs

    let lineCross =
        sizedPairs
        |> Array.map (fun (_, r) -> crossSize isRow r.DesiredSize)
        |> fun arr -> if arr.Length = 0 then 0f else Array.max arr

    let actualCross = min lineCross availableCross
    applyCrossStretch sizedPairs isRow layout.Align actualCross

let private wrapLayout (pairs: (LayoutNode * MeasureResult)[]) (availableMain: float32) (layout: LayoutProps) isRow =
    let pairs = applyBasis pairs availableMain isRow
    let gap = max 0f layout.Gap

    let lines =
        System.Collections.Generic.List<System.Collections.Generic.List<LayoutNode * MeasureResult>>()

    let mutable currentLine =
        System.Collections.Generic.List<LayoutNode * MeasureResult>()

    let mutable lineMainUsed = 0f

    for (c, r) in pairs do
        let childMain = mainSize isRow r.DesiredSize

        let willFit =
            lineMainUsed = 0f
            || (lineMainUsed + childMain + (if currentLine.Count > 0 then gap else 0f))
               <= availableMain

        if willFit then
            if currentLine.Count > 0 then
                lineMainUsed <- lineMainUsed + gap

            lineMainUsed <- lineMainUsed + childMain
            currentLine.Add(c, r)
        else
            if currentLine.Count > 0 then
                lines.Add(currentLine)

            currentLine <- System.Collections.Generic.List<LayoutNode * MeasureResult>()
            currentLine.Add(c, r)
            lineMainUsed <- childMain

    if currentLine.Count > 0 then
        lines.Add(currentLine)

    let lineResults =
        lines
        |> Seq.map (fun line ->
            let lineArr = line.ToArray()

            let lineSized =
                let totalGap = gap * max 0f (float32 (lineArr.Length - 1))

                let totalDesired =
                    lineArr |> Array.sumBy (fun (_, r) -> mainSize isRow r.DesiredSize)

                let remaining = availableMain - totalDesired - totalGap

                if remaining > 0f then
                    applyGrow lineArr remaining isRow
                elif remaining < 0f then
                    applyShrink lineArr (-remaining) isRow
                else
                    lineArr

            let maxCross =
                lineSized
                |> Array.map (fun (_, r) -> crossSize isRow r.DesiredSize)
                |> fun arr -> if arr.Length = 0 then 0f else Array.max arr

            let stretched = applyCrossStretch lineSized isRow layout.Align maxCross

            stretched, maxCross)
        |> Seq.toArray

    let flatResults = lineResults |> Array.collect (fun (lineArr, _) -> lineArr)

    let totalCross =
        lineResults
        |> Array.map (fun (_, maxC) -> maxC)
        |> fun arr ->
            if arr.Length = 0 then
                0f
            else
                (arr |> Array.sum) + gap * max 0f (float32 (arr.Length - 1))

    flatResults, totalCross

let mutable private measureDepth = 0
let mutable private totalMeasureCalls = 0

let resetStats () = totalMeasureCalls <- 0
let getMeasureCount () = totalMeasureCalls

/// The constraint an absolutely placed child is measured under: the parent's content box, less
/// its margins. Offsets on both sides were already turned into a pixel size by `Resolve.child`.
let private absoluteConstraint (contentConstraint: LayoutConstraint) =
    { MinWidth = 0f
      MaxWidth = contentConstraint.MaxWidth
      MinHeight = 0f
      MaxHeight = contentConstraint.MaxHeight }

/// Rewrites relative sizes of every child against this node's content box. On a scroll axis the
/// content box is unbounded and the finite viewport is passed instead.
let resolveChildren (node: LayoutNode) (contentConstraint: LayoutConstraint) =
    let isRow = node.Layout.Direction = Direction.Row
    let scrolls = node.Layout.Overflow = Overflow.Scroll

    let viewportWidth =
        if scrolls && isRow then
            Some contentConstraint.MaxWidth
        else
            None

    let viewportHeight =
        if scrolls && not isRow then
            Some contentConstraint.MaxHeight
        else
            None

    let width =
        if viewportWidth.IsSome then
            infinityf
        else
            contentConstraint.MaxWidth

    let height =
        if viewportHeight.IsSome then
            infinityf
        else
            contentConstraint.MaxHeight

    node.Children
    |> Array.map (Resolve.child width height viewportWidth viewportHeight)

/// Measures grid cells: track widths from the template, each cell at its span's width, each row
/// as tall as its tallest cell. Shared with arrange through `Resolve`, so both passes agree.
let gridSolve
    (measure: LayoutConstraint -> LayoutNode -> MeasureResult)
    (template: GridTemplate)
    (columnGap: float32)
    (contentWidth: float32)
    (children: LayoutNode[])
    =
    let template = Resolve.fitColumns template columnGap contentWidth children.Length

    let columnCount = max 1 template.Columns.Length
    let cells = Resolve.gridCells columnCount children

    let unbounded =
        { MinWidth = 0f
          MaxWidth = infinityf
          MinHeight = 0f
          MaxHeight = infinityf }

    let autoWidth column =
        Array.zip children cells
        |> Array.filter (fun (_, cell) -> cell.Column = column && cell.Span = 1)
        |> Array.fold (fun widest (child, _) -> max widest (measure unbounded child).DesiredSize.Width) 0f

    let widths = Resolve.gridColumns template columnGap contentWidth autoWidth

    let results =
        Array.map2
            (fun (child: LayoutNode) cell ->
                let width = Resolve.spanWidth widths columnGap cell

                measure
                    { MinWidth = 0f
                      MaxWidth = width
                      MinHeight = 0f
                      MaxHeight = infinityf }
                    child)
            children
            cells

    let rowCount =
        if cells.Length = 0 then
            0
        else
            (cells |> Array.map _.Row |> Array.max) + 1

    let rowHeights = Array.zeroCreate<float32> rowCount

    Array.iter2
        (fun (cell: Resolve.GridCell) (result: MeasureResult) ->
            rowHeights[cell.Row] <- max rowHeights[cell.Row] result.DesiredSize.Height)
        cells
        results

    widths, cells, rowHeights, results

let private finishMeasure (node: LayoutNode) (constraint': LayoutConstraint) (result: MeasureResult) =
    node.CachedConstraint <- Some constraint'
    node.CachedMeasure <- Some result
    node.CachedArrange <- None
    node.IsMeasureValid <- true
    measureDepth <- measureDepth - 1
    result

let rec measure (constraint': LayoutConstraint) (node: LayoutNode) : MeasureResult =
    if
        node.IsMeasureValid
        && node.CachedConstraint.IsSome
        && node.CachedConstraint.Value = constraint'
    then
        node.CachedMeasure.Value
    else
        measureDepth <- measureDepth + 1
        totalMeasureCalls <- totalMeasureCalls + 1
        let depth = measureDepth
        let nodeConstraint = intersectConstraint node constraint'
        let contentConstraint = contentConstraintOf node nodeConstraint
        let isRow = node.Layout.Direction = Direction.Row

        if node.Children.Length = 0 then
            let bounded value =
                if Resolve.isFinite value then value else 0f

            let desired =
                match node.MeasureContent with
                | Some cb -> Size.inflate node.Layout.Padding (cb contentConstraint)
                | None ->
                    { Width =
                        match node.Layout.Width with
                        | Some(Dim.Px w) -> w
                        | Some Dim.Fill -> bounded contentConstraint.MaxWidth
                        | _ -> 0f
                      Height =
                        match node.Layout.Height with
                        | Some(Dim.Px h) -> h
                        | Some Dim.Fill -> bounded contentConstraint.MaxHeight
                        | _ -> 0f }

            let withMargin = Size.inflate node.Layout.Margin desired

            finishMeasure
                node
                constraint'
                { DesiredSize = applyDeclaredDimensions node nodeConstraint withMargin
                  Children = [||] }
        else
            let children = resolveChildren node contentConstraint
            let results: MeasureResult[] = Array.zeroCreate children.Length

            for index in 0 .. children.Length - 1 do
                if Resolve.isAbsolute children[index] then
                    results[index] <- measure (absoluteConstraint contentConstraint) children[index]

            let flowIndexes =
                [| 0 .. children.Length - 1 |]
                |> Array.filter (fun index -> not (Resolve.isAbsolute children[index]))

            let flowChildren = flowIndexes |> Array.map (fun index -> children[index])

            let store (flowResults: MeasureResult[]) =
                Array.iteri (fun position index -> results[index] <- flowResults[position]) flowIndexes

            let finish (desired: Size) =
                let withMargin = Size.inflate node.Layout.Margin desired

                finishMeasure
                    node
                    constraint'
                    { DesiredSize = applyDeclaredDimensions node nodeConstraint (nodeConstraint.Clamp withMargin)
                      Children = results }

            match node.Layout.Direction with
            | Direction.Overlay ->
                let flowResults = flowChildren |> Array.map (measure contentConstraint)
                store flowResults

                let widest selector =
                    if flowResults.Length = 0 then
                        0f
                    else
                        flowResults
                        |> Array.map (fun result -> selector result.DesiredSize)
                        |> Array.max

                finish
                    { Width = widest _.Width + node.Layout.Padding.Left + node.Layout.Padding.Right
                      Height = widest _.Height + node.Layout.Padding.Top + node.Layout.Padding.Bottom }
            | Direction.Grid template ->
                let columnGap = max 0f node.Layout.Gap
                let rowGap = max 0f (defaultArg template.RowGap node.Layout.Gap)

                let widths, _, rowHeights, flowResults =
                    gridSolve measure template columnGap contentConstraint.MaxWidth flowChildren

                store flowResults

                let fills =
                    Resolve.isFinite contentConstraint.MaxWidth
                    && template.Columns
                       |> List.exists (function
                           | Dim.Fr _
                           | Dim.Fill -> true
                           | _ -> false)

                let width =
                    if fills then
                        contentConstraint.MaxWidth
                    else
                        Array.sum widths + columnGap * float32 (max 0 (widths.Length - 1))

                let height = Array.sum rowHeights + rowGap * float32 (max 0 (rowHeights.Length - 1))

                finish
                    { Width = width + node.Layout.Padding.Left + node.Layout.Padding.Right
                      Height = height + node.Layout.Padding.Top + node.Layout.Padding.Bottom }
            | Direction.Row
            | Direction.Column ->
                // A scroll container measures its content unbounded along the
                // scrolling axis, so content keeps its natural size and the
                // viewport scrolls over it instead of shrinking it to fit.
                let childContent =
                    match node.Layout.Overflow with
                    | Overflow.Scroll when isRow ->
                        { contentConstraint with
                            MaxWidth = infinityf }
                    | Overflow.Scroll ->
                        { contentConstraint with
                            MaxHeight = infinityf }
                    | _ -> contentConstraint

                let availableMain =
                    if isRow then
                        childContent.MaxWidth
                    else
                        childContent.MaxHeight

                let availableCross =
                    if isRow then
                        childContent.MaxHeight
                    else
                        childContent.MaxWidth

                if depth = 1 then
                    Logger.debugLazy LogArea.Layout (obj ()) (fun () ->
                        sprintf
                            "measure[%d] dir=%A children=%d availMain=%.0f availCross=%.0f"
                            depth
                            node.Layout.Direction
                            flowChildren.Length
                            availableMain
                            availableCross)

                let gap = max 0f node.Layout.Gap

                let childrenWithFr =
                    if System.Single.IsFinite availableMain then
                        resolveFr flowChildren availableMain isRow
                    else
                        flowChildren

                let totalGrow =
                    childrenWithFr |> Array.sumBy (fun child -> max 0f child.Layout.Grow)

                let growMainCaps =
                    if totalGrow <= 0f || not (System.Single.IsFinite availableMain) then
                        Array.create childrenWithFr.Length None
                    else
                        let totalGap = gap * max 0f (float32 (childrenWithFr.Length - 1))

                        let fixedMain =
                            childrenWithFr
                            |> Array.sumBy (fun child ->
                                if child.Layout.Grow > 0f then
                                    0f
                                else
                                    match child.Layout.Basis, mainDim isRow child.Layout with
                                    | Some(Dim.Px basis), _ -> basis
                                    | _, Some(Dim.Px size) -> size
                                    | _ -> 0f)

                        let free = max 0f (availableMain - totalGap - fixedMain)

                        childrenWithFr
                        |> Array.map (fun child ->
                            match child.Layout.Basis with
                            | Some(Dim.Px basis) when child.Layout.Grow > 0f ->
                                Some(basis + free * (child.Layout.Grow / totalGrow))
                            | _ -> None)

                let childResults =
                    childrenWithFr
                    |> Array.mapi (fun i c ->
                        let cc = childConstraint c childContent isRow growMainCaps[i]
                        (c, measure cc c))

                // A child the line shrank is measured again at its final main size, so text that
                // wraps or a column of labels reports the cross size it really needs there.
                let remeasureShrunk (pairs: (LayoutNode * MeasureResult)[]) =
                    Array.map2
                        (fun (child: LayoutNode, original: MeasureResult) (_, sized: MeasureResult) ->
                            let finalMain = mainSize isRow sized.DesiredSize

                            if finalMain < mainSize isRow original.DesiredSize - 0.5f then
                                let cc = childConstraint child childContent isRow (Some finalMain)

                                let again = measure cc child

                                child,
                                { again with
                                    DesiredSize =
                                        again.DesiredSize
                                        |> setMain isRow finalMain
                                        |> setCross
                                            isRow
                                            (max
                                                (crossSize isRow again.DesiredSize)
                                                (crossSize isRow sized.DesiredSize)) }
                            else
                                child, sized)
                        childResults
                        pairs

                if node.Layout.Wrap = Wrap.Wrap then
                    let adjustedPairs, totalCross =
                        wrapLayout childResults availableMain node.Layout isRow

                    let adjustedResults = adjustedPairs |> Array.map snd
                    store adjustedResults

                    let totalMain =
                        adjustedResults |> Array.sumBy (fun r -> mainSize isRow r.DesiredSize)

                    let totalMainGap = gap * max 0f (float32 (adjustedResults.Length - 1))
                    let desiredMain = totalMain + totalMainGap + padMain isRow node.Layout

                    finish (
                        if isRow then
                            { Width = desiredMain
                              Height = totalCross + padCross isRow node.Layout }
                        else
                            { Width = totalCross + padCross isRow node.Layout
                              Height = desiredMain }
                    )
                else
                    let adjustedPairs =
                        noWrapLayout childResults availableMain availableCross node.Layout isRow
                        |> remeasureShrunk

                    let adjustedResults = adjustedPairs |> Array.map snd
                    store adjustedResults

                    let totalMain =
                        adjustedResults |> Array.sumBy (fun r -> mainSize isRow r.DesiredSize)

                    let totalMainGap = gap * max 0f (float32 (adjustedResults.Length - 1))

                    let maxCross =
                        adjustedResults
                        |> Array.map (fun r -> crossSize isRow r.DesiredSize)
                        |> fun arr -> if arr.Length = 0 then 0f else Array.max arr

                    let desiredMain = totalMain + totalMainGap + padMain isRow node.Layout
                    let desiredCross = maxCross + padCross isRow node.Layout

                    finish (
                        if isRow then
                            { Width = desiredMain
                              Height = desiredCross }
                        else
                            { Width = desiredCross
                              Height = desiredMain }
                    )
