module Fenix.Layout.Tests.MinMaxConstraintTests

open Expecto
open Fenix.Core
open Fenix.Layout
open Fenix.Layout.Combinators

let private leaf w h =
    { elem "leaf" [||] with
        MeasureContent = Some(fun _ -> { Width = w; Height = h }) }

[<Tests>]
let tests =
    testList
        "MinMaxConstraint"
        [ test "MinWidth prevents shrinking below minimum" {
              let c1 = leaf 150f 50f |> shrink 1f |> minWidth 100f
              let c2 = leaf 150f 50f |> shrink 1f
              let container = row 0f [| c1; c2 |] |> width (Px 200f) |> height (Px 100f)

              let result = LayoutCompute.compute { Width = 200f; Height = 100f } container

              Expect.floatClose Accuracy.medium (float result.Children.[0].Rect.Width) 100.0 "c1 stops at MinWidth"
              Expect.floatClose Accuracy.medium (float result.Children.[1].Rect.Width) 100.0 "c2 takes remainder"
          }

          test "MaxWidth prevents growing beyond maximum" {
              let c1 = leaf 50f 50f |> grow 1f |> maxWidth 80f
              let c2 = leaf 50f 50f |> grow 1f
              let container = row 0f [| c1; c2 |] |> width (Px 200f) |> height (Px 100f)

              let result = LayoutCompute.compute { Width = 200f; Height = 100f } container

              Expect.floatClose Accuracy.medium (float result.Children.[0].Rect.Width) 80.0 "c1 capped at MaxWidth"
              Expect.floatClose Accuracy.medium (float result.Children.[1].Rect.Width) 120.0 "c2 gets remaining"
          }

          test "Min and Max together keep child within range" {
              let c1 = leaf 50f 50f |> grow 1f |> minWidth 80f |> maxWidth 120f
              let c2 = leaf 50f 50f |> grow 1f
              let container = row 0f [| c1; c2 |] |> width (Px 200f) |> height (Px 100f)

              let result = LayoutCompute.compute { Width = 200f; Height = 100f } container

              Expect.isTrue (result.Children.[0].Rect.Width >= 80f) "c1 >= MinWidth"
              Expect.isTrue (result.Children.[0].Rect.Width <= 120f) "c1 <= MaxWidth"
          }

          test "MinHeight on child is respected in column" {
              let c1 = leaf 100f 120f |> shrink 1f |> minHeight 80f
              let c2 = leaf 100f 120f |> shrink 1f
              let container = col 0f [| c1; c2 |] |> width (Px 100f) |> height (Px 150f)

              let result = LayoutCompute.compute { Width = 100f; Height = 150f } container

              Expect.isTrue (result.Children.[0].Rect.Height >= 80f) "c1 >= MinHeight"
          }

          test "MaxWidth on one child gives more space to sibling" {
              let c1 = leaf 100f 50f |> grow 1f |> maxWidth 120f
              let c2 = leaf 100f 50f |> grow 1f
              let container = row 0f [| c1; c2 |] |> width (Px 300f) |> height (Px 100f)

              let result = LayoutCompute.compute { Width = 300f; Height = 100f } container

              Expect.isTrue (result.Children.[0].Rect.Width <= 120f) "c1 capped at MaxWidth"
              Expect.isTrue (result.Children.[1].Rect.Width >= 180f) "c2 gets extra space"
          } ]
