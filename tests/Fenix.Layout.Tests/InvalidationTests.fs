module Fenix.Layout.Tests.InvalidationTests

open Expecto
open Fenix.Core
open Fenix.Layout
open Fenix.Layout.Combinators

let private leaf w h =
    { elem "leaf" [||] with
        MeasureContent = Some(fun _ -> { Width = w; Height = h }) }

let private constraint' maxWidth maxHeight =
    { MinWidth = 0f
      MaxWidth = maxWidth
      MinHeight = 0f
      MaxHeight = maxHeight }

let rec private linkParents (parent: LayoutNode) =
    parent.Children
    |> Array.iter (fun child ->
        child.Parent <- Some parent
        linkParents child)

let private tree (root: LayoutNode) =
    linkParents root
    root

let private run (manager: LayoutManager) (root: LayoutNode) (ct: LayoutConstraint) =
    manager.InvalidateMeasure(root)
    manager.ExecutePass(root, ct)

[<Tests>]
let tests =
    testList
        "Invalidation"
        [ test "fresh tree executes one pass and marks every node valid" {
              let a = leaf 50f 20f
              let b = leaf 50f 20f
              let root = tree (row 0f [| a; b |])
              let manager = LayoutManager()

              run manager root (constraint' 200f 100f) |> ignore

              Expect.isTrue root.IsMeasureValid "root measure valid"
              Expect.isTrue root.IsArrangeValid "root arrange valid"
              Expect.isTrue a.IsMeasureValid "a measure valid"
              Expect.isTrue a.IsArrangeValid "a arrange valid"
              Expect.isTrue b.IsMeasureValid "b measure valid"
              Expect.isTrue b.IsArrangeValid "b arrange valid"
              Expect.isTrue root.CachedArrange.IsSome "arrange cached"
              Expect.equal manager.PassCount 1 "one pass"
          }

          test "invalidating a leaf re-measures only the dirty chain" {
              let a = leaf 50f 20f
              let b = leaf 50f 20f
              let root = tree (row 0f [| a; b |])
              let manager = LayoutManager()

              run manager root (constraint' 200f 100f) |> ignore

              let cachedA = a.CachedMeasure.Value
              let cachedB = b.CachedMeasure.Value

              manager.InvalidateMeasure(b)

              Expect.isFalse b.IsMeasureValid "b dirty"
              Expect.isFalse root.IsMeasureValid "root dirty"
              Expect.isTrue a.IsMeasureValid "a stays clean"

              manager.ExecutePass(root, constraint' 200f 100f) |> ignore

              Expect.isTrue (obj.ReferenceEquals(a.CachedMeasure.Value, cachedA)) "a cache reused"
              Expect.isFalse (obj.ReferenceEquals(b.CachedMeasure.Value, cachedB)) "b re-measured"
              Expect.isTrue b.IsMeasureValid "b valid again"
          }

          test "clean tree repeats without measure or arrange work" {
              let root = tree (row 0f [| leaf 50f 20f; leaf 30f 10f |])
              let manager = LayoutManager()

              run manager root (constraint' 200f 100f) |> ignore

              let cachedMeasure = root.CachedMeasure.Value
              let cachedArrange = root.CachedArrange.Value

              let second = manager.ExecutePass(root, constraint' 200f 100f)

              Expect.isTrue (obj.ReferenceEquals(root.CachedMeasure.Value, cachedMeasure)) "measure cache reused"
              Expect.isTrue (obj.ReferenceEquals(second, cachedArrange)) "arrange cache reused"
          }

          test "constraint change re-measures and re-arranges" {
              let root = tree (row 0f [| leaf 50f 20f |])
              let manager = LayoutManager()

              run manager root (constraint' 200f 100f) |> ignore

              let cachedMeasure = root.CachedMeasure.Value
              let cachedArrange = root.CachedArrange.Value

              let second = manager.ExecutePass(root, constraint' 300f 100f)

              Expect.isFalse (obj.ReferenceEquals(root.CachedMeasure.Value, cachedMeasure)) "re-measured"
              Expect.isFalse (obj.ReferenceEquals(second, cachedArrange)) "re-arranged"
              Expect.floatClose Accuracy.medium (float second.Rect.Width) 300.0 "arranged at new width"
          }

          test "arrange invalidation re-arranges without re-measuring" {
              let root = tree (row 0f [| leaf 50f 20f |])
              let manager = LayoutManager()

              run manager root (constraint' 200f 100f) |> ignore

              let cachedMeasure = root.CachedMeasure.Value
              let cachedArrange = root.CachedArrange.Value

              manager.InvalidateArrange(root)
              Expect.isFalse root.IsArrangeValid "arrange dirty"

              let second = manager.ExecutePass(root, constraint' 200f 100f)

              Expect.isTrue (obj.ReferenceEquals(root.CachedMeasure.Value, cachedMeasure)) "measure cache reused"
              Expect.isFalse (obj.ReferenceEquals(second, cachedArrange)) "arrange re-executed"
              Expect.isTrue root.IsArrangeValid "arrange valid again"
          }

          test "ChildDesiredSizeChanged invalidates the parent chain" {
              let a = leaf 50f 20f
              let b = leaf 50f 20f
              let root = tree (row 0f [| a; b |])
              let manager = LayoutManager()

              run manager root (constraint' 200f 100f) |> ignore

              let cachedA = a.CachedMeasure.Value
              let cachedB = b.CachedMeasure.Value

              manager.ChildDesiredSizeChanged(a)

              Expect.isFalse a.IsMeasureValid "a dirty"
              Expect.isFalse root.IsMeasureValid "root dirty"
              Expect.isTrue b.IsMeasureValid "b stays clean"

              manager.ExecutePass(root, constraint' 200f 100f) |> ignore

              Expect.isFalse (obj.ReferenceEquals(a.CachedMeasure.Value, cachedA)) "a re-measured"
              Expect.isTrue (obj.ReferenceEquals(b.CachedMeasure.Value, cachedB)) "b cache reused"
          } ]
