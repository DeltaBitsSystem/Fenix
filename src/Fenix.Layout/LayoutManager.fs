namespace Fenix.Layout

open Fenix.Core

// Validity flags are the source of truth. InvalidateMeasure/InvalidateArrange
// clear flags up to the root; one ExecutePass re-measures and re-arranges
// exactly the dirty subtrees (Measure.measure skips clean nodes whose cached
// constraint still matches).
type LayoutManager() =
    let mutable passCount = 0

    member this.InvalidateMeasure(node: LayoutNode) =
        let mutable current = Some node

        while current.IsSome do
            let n = current.Value
            n.IsMeasureValid <- false
            n.IsArrangeValid <- false
            current <- n.Parent

    member this.InvalidateArrange(node: LayoutNode) =
        let mutable current = Some node

        while current.IsSome do
            let n = current.Value
            n.IsArrangeValid <- false
            current <- n.Parent

    member this.ChildDesiredSizeChanged(parent: LayoutNode) = this.InvalidateMeasure(parent)

    member this.ExecutePass(root: LayoutNode, ct: LayoutConstraint) : ArrangeResult =
        let measureIsFresh = root.IsMeasureValid && root.CachedConstraint = Some ct

        Measure.measure ct root |> ignore

        if not measureIsFresh then
            root.IsArrangeValid <- false

        let measureResult = root.CachedMeasure.Value

        let arrangeResult =
            match root.CachedArrange with
            | Some cached when root.IsArrangeValid -> cached
            | _ ->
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

                let result = Arrange.arrange arrangeRect root measureResult
                root.CachedArrange <- Some result
                result

        passCount <- passCount + 1
        arrangeResult

    member this.Reset() = passCount <- 0

    member this.PassCount = passCount
