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

let private applyDeclaredDimensions (node: LayoutNode) (constraint': LayoutConstraint) (desiredWithMargin: Size) =
    let margin = node.Layout.Margin
    let desired = Size.deflate margin desiredWithMargin

    let resolve dimension maximum current marginSize =
        match dimension with
        | Some(Dim.Px value) -> value
        | Some Dim.Fill -> max 0f (maximum - marginSize)
        | _ -> current

    let sized =
        { Width = resolve node.Layout.Width constraint'.MaxWidth desired.Width (margin.Left + margin.Right)
          Height = resolve node.Layout.Height constraint'.MaxHeight desired.Height (margin.Top + margin.Bottom) }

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
        | Some(Fr _) -> crossAvail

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

let private redistributeSpace (pairs: (LayoutNode * MeasureResult)[]) (space: float32) isRow (mode: SpaceMode) =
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

        let getBound = if isGrow then mainMax isRow else mainMin isRow
        let defaultBound = if isGrow then infinityf else 0f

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
                        let bound = Option.defaultValue defaultBound (getBound c.Layout)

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
                        let bound = Option.defaultValue defaultBound (getBound c.Layout)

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
    redistributeSpace pairs remaining isRow Grow

let private applyShrink (pairs: (LayoutNode * MeasureResult)[]) (overflow: float32) isRow =
    redistributeSpace pairs overflow isRow Shrink

let private applyBasis (pairs: (LayoutNode * MeasureResult)[]) (availableMain: float32) isRow =
    pairs
    |> Array.map (fun (c, r) ->
        let basis =
            match c.Layout.Basis with
            | Some(Dim.Px value) -> Some value
            | Some Dim.Fill -> Some availableMain
            | _ -> None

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
            match crossDim with
            | Some(Dim.Px _) -> true
            | _ -> false

        if align = Stretch && not explicitCross then
            let targetCross = max (crossSize isRow r.DesiredSize) lineCross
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

let private wrapLayout
    (pairs: (LayoutNode * MeasureResult)[])
    (availableMain: float32)
    (availableCross: float32)
    (layout: LayoutProps)
    isRow
    =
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
        let contentConstraint = nodeConstraint.Deflate node.Layout.Padding
        let isRow = node.Layout.Direction = Direction.Row

        if node.Children.Length = 0 then
            let desired =
                match node.MeasureContent with
                | Some cb -> Size.inflate node.Layout.Padding (cb contentConstraint)
                | None ->
                    { Width =
                        match node.Layout.Width with
                        | Some(Dim.Px w) -> w
                        | Some Dim.Fill -> contentConstraint.MaxWidth
                        | _ -> 0f
                      Height =
                        match node.Layout.Height with
                        | Some(Dim.Px h) -> h
                        | Some Dim.Fill -> contentConstraint.MaxHeight
                        | _ -> 0f }

            let withMargin = Size.inflate node.Layout.Margin desired

            let result =
                { DesiredSize = applyDeclaredDimensions node nodeConstraint withMargin
                  Children = [||] }

            node.CachedConstraint <- Some constraint'
            node.CachedMeasure <- Some result
            node.IsMeasureValid <- true
            measureDepth <- measureDepth - 1
            result
        elif node.Layout.Direction = Direction.Overlay then
            let childResults =
                node.Children |> Array.map (fun child -> child, measure contentConstraint child)

            let maxWidth =
                childResults
                |> Array.map (fun (_, result) -> result.DesiredSize.Width)
                |> fun values -> if values.Length = 0 then 0f else Array.max values

            let maxHeight =
                childResults
                |> Array.map (fun (_, result) -> result.DesiredSize.Height)
                |> fun values -> if values.Length = 0 then 0f else Array.max values

            let desired =
                { Width = maxWidth + node.Layout.Padding.Left + node.Layout.Padding.Right
                  Height = maxHeight + node.Layout.Padding.Top + node.Layout.Padding.Bottom }

            let withMargin = Size.inflate node.Layout.Margin desired

            let result =
                { DesiredSize = applyDeclaredDimensions node nodeConstraint withMargin
                  Children = childResults |> Array.map snd }

            node.CachedConstraint <- Some constraint'
            node.CachedMeasure <- Some result
            node.IsMeasureValid <- true
            measureDepth <- measureDepth - 1
            result
        else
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
                        node.Children.Length
                        availableMain
                        availableCross)

            let gap = max 0f node.Layout.Gap

            let childrenWithFr =
                if System.Single.IsFinite availableMain then
                    resolveFr node.Children availableMain isRow
                else
                    node.Children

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

                    let result = measure cc c
                    (c, result))

            let result =
                if node.Layout.Wrap = Wrap.Wrap then
                    let adjustedPairs, totalCross =
                        wrapLayout childResults availableMain availableCross node.Layout isRow

                    let adjustedResults = adjustedPairs |> Array.map snd

                    let totalMain =
                        adjustedResults |> Array.sumBy (fun r -> mainSize isRow r.DesiredSize)

                    let totalMainGap = gap * max 0f (float32 (adjustedResults.Length - 1))
                    let desiredMain = totalMain + totalMainGap + padMain isRow node.Layout

                    let desired =
                        if isRow then
                            { Width = desiredMain
                              Height = totalCross + padCross isRow node.Layout }
                        else
                            { Width = totalCross + padCross isRow node.Layout
                              Height = desiredMain }

                    let withMargin = Size.inflate node.Layout.Margin desired

                    { DesiredSize = nodeConstraint.Clamp withMargin
                      Children = adjustedResults }
                else
                    let adjustedPairs =
                        noWrapLayout childResults availableMain availableCross node.Layout isRow

                    let adjustedResults = adjustedPairs |> Array.map snd

                    let totalMain =
                        adjustedResults |> Array.sumBy (fun r -> mainSize isRow r.DesiredSize)

                    let totalMainGap = gap * max 0f (float32 (adjustedResults.Length - 1))

                    let maxCross =
                        adjustedResults
                        |> Array.map (fun r -> crossSize isRow r.DesiredSize)
                        |> fun arr -> if arr.Length = 0 then 0f else Array.max arr

                    let desiredMain = totalMain + totalMainGap + padMain isRow node.Layout
                    let desiredCross = maxCross + padCross isRow node.Layout

                    let desired =
                        if isRow then
                            { Width = desiredMain
                              Height = desiredCross }
                        else
                            { Width = desiredCross
                              Height = desiredMain }

                    let withMargin = Size.inflate node.Layout.Margin desired

                    { DesiredSize = nodeConstraint.Clamp withMargin
                      Children = adjustedResults }

            let result =
                { result with
                    DesiredSize = applyDeclaredDimensions node nodeConstraint result.DesiredSize }

            node.CachedConstraint <- Some constraint'
            node.CachedMeasure <- Some result
            node.IsMeasureValid <- true
            measureDepth <- measureDepth - 1
            result
