namespace Fenix.Layout

open Fenix.Core

type LayoutQueue<'T when 'T: not struct>() =
    let items = System.Collections.Generic.Queue<'T>()
    let active = System.Collections.Generic.HashSet<'T>(HashIdentity.Reference)

    member this.Enqueue(item: 'T) =
        if active.Add(item) then
            items.Enqueue(item)

    member this.TryDequeue() : 'T option =
        if items.Count > 0 then
            let item = items.Dequeue()
            active.Remove(item) |> ignore
            Some item
        else
            None

    member this.Count = items.Count

    member this.Clear() =
        items.Clear()
        active.Clear()

type LayoutManager() =
    let measureQueue = LayoutQueue<LayoutNode>()
    let arrangeQueue = LayoutQueue<LayoutNode>()
    let mutable passCount = 0
    let maxPasses = 10

    member this.InvalidateMeasure(node: LayoutNode) =
        let mutable current = Some node

        while current.IsSome do
            let n = current.Value

            if n.IsMeasureValid then
                n.IsMeasureValid <- false
                n.IsArrangeValid <- false
                measureQueue.Enqueue(n)

            current <- n.Parent

    member this.InvalidateArrange(node: LayoutNode) =
        let mutable current = Some node

        while current.IsSome do
            let n = current.Value

            if n.IsArrangeValid then
                n.IsArrangeValid <- false
                arrangeQueue.Enqueue(n)

            current <- n.Parent

    member this.ChildDesiredSizeChanged(parent: LayoutNode) = this.InvalidateMeasure(parent)

    member this.ExecutePass(root: LayoutNode, ct: LayoutConstraint) : ArrangeResult =
        let mutable pass = 0

        while pass < maxPasses do
            pass <- pass + 1
            passCount <- pass

            let mutable hadMeasureWork = false

            while measureQueue.Count > 0 do
                match measureQueue.TryDequeue() with
                | Some _ -> hadMeasureWork <- true
                | None -> ()

            if hadMeasureWork then
                Measure.measure ct root |> ignore

            let mutable hadArrangeWork = false

            while arrangeQueue.Count > 0 do
                match arrangeQueue.TryDequeue() with
                | Some _ -> hadArrangeWork <- true
                | None -> ()

            if not hadMeasureWork && not hadArrangeWork then
                pass <- maxPasses

        let arrangeW =
            match root.Layout.Width with
            | Some(Dim.Px w) -> min w ct.MaxWidth
            | Some Dim.Fill -> ct.MaxWidth
            | _ -> ct.MaxWidth

        let arrangeH =
            match root.Layout.Height with
            | Some(Dim.Px h) -> min h ct.MaxHeight
            | Some Dim.Fill -> ct.MaxHeight
            | _ -> ct.MaxHeight

        let arrangeRect =
            { X = 0f
              Y = 0f
              Width = arrangeW
              Height = arrangeH }

        match root.CachedMeasure with
        | Some measureResult -> Arrange.arrange arrangeRect root measureResult
        | None ->
            let measureResult = Measure.measure ct root
            let arrangeResult = Arrange.arrange arrangeRect root measureResult
            root.CachedMeasure <- Some measureResult
            root.CachedArrange <- Some arrangeResult
            arrangeResult

    member this.Reset() =
        measureQueue.Clear()
        arrangeQueue.Clear()
        passCount <- 0

    member this.PassCount = passCount
