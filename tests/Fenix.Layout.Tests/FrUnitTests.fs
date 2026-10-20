module Fenix.Layout.Tests.FrUnitTests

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
        "FrUnit"
        [ test "Single child with Fr 1 fills available space" {
              let c1 = leaf 50f 50f |> width (Fr 1f) |> grow 1f
              let container = row 0f [| c1 |] |> width (Px 300f) |> height (Px 100f)

              let result = LayoutCompute.compute { Width = 300f; Height = 100f } container

              Expect.floatClose Accuracy.medium (float result.Children.[0].Rect.Width) 300.0 "Fr child fills width"
          }

          test "Two children with Fr 1 each split space equally" {
              let c1 = leaf 50f 50f |> width (Fr 1f) |> grow 1f
              let c2 = leaf 50f 50f |> width (Fr 1f) |> grow 1f
              let container = row 0f [| c1; c2 |] |> width (Px 300f) |> height (Px 100f)

              let result = LayoutCompute.compute { Width = 300f; Height = 100f } container

              Expect.floatClose Accuracy.medium (float result.Children.[0].Rect.Width) 150.0 "c1 gets half"
              Expect.floatClose Accuracy.medium (float result.Children.[1].Rect.Width) 150.0 "c2 gets half"
          }

          test "Children with Fr 1 and Fr 2 get 1/3 and 2/3" {
              let mk sz =
                  { elem "c" [||] with
                      MeasureContent = Some(fun _ -> { Width = sz; Height = 50f }) }

              let c1 = mk 0f |> width (Fr 1f) |> grow 1f
              let c2 = mk 0f |> width (Fr 2f) |> grow 2f
              let container = row 0f [| c1; c2 |] |> width (Px 300f) |> height (Px 100f)

              let result = LayoutCompute.compute { Width = 300f; Height = 100f } container

              Expect.floatClose Accuracy.medium (float result.Children.[0].Rect.Width) 100.0 "c1 gets 1/3"
              Expect.floatClose Accuracy.medium (float result.Children.[1].Rect.Width) 200.0 "c2 gets 2/3"
          }

          test "Fr child alongside fixed-size child" {
              let c1 = leaf 100f 50f |> shrink 0f
              let c2 = leaf 50f 50f |> width (Fr 1f) |> grow 1f
              let container = row 0f [| c1; c2 |] |> width (Px 300f) |> height (Px 100f)

              let result = LayoutCompute.compute { Width = 300f; Height = 100f } container

              Expect.floatClose Accuracy.medium (float result.Children.[0].Rect.Width) 100.0 "fixed child keeps width"
              Expect.floatClose Accuracy.medium (float result.Children.[1].Rect.Width) 200.0 "Fr child gets remainder"
          }

          test "Fr with MaxWidth cap: capped child stops, remaining redistributed" {
              let c1 = leaf 50f 50f |> width (Fr 1f) |> grow 1f |> maxWidth 50f
              let c2 = leaf 50f 50f |> width (Fr 1f) |> grow 1f
              let container = row 0f [| c1; c2 |] |> width (Px 200f) |> height (Px 100f)

              let result = LayoutCompute.compute { Width = 200f; Height = 100f } container

              Expect.floatClose Accuracy.medium (float result.Children.[0].Rect.Width) 50.0 "c1 capped at MaxWidth"

              Expect.floatClose
                  Accuracy.medium
                  (float result.Children.[1].Rect.Width)
                  150.0
                  "c2 gets redistributed space"
          }

          test "Fr in column direction" {
              let mk sz =
                  { elem "c" [||] with
                      MeasureContent = Some(fun _ -> { Width = 100f; Height = sz }) }

              let c1 = mk 0f |> width (Px 100f) |> height (Fr 1f) |> grow 1f
              let c2 = mk 0f |> width (Px 100f) |> height (Fr 2f) |> grow 2f
              let container = col 0f [| c1; c2 |] |> width (Px 100f) |> height (Px 300f)

              let result = LayoutCompute.compute { Width = 100f; Height = 300f } container

              Expect.floatClose Accuracy.medium (float result.Children.[0].Rect.Height) 100.0 "c1 gets 1/3"
              Expect.floatClose Accuracy.medium (float result.Children.[1].Rect.Height) 200.0 "c2 gets 2/3"
          }

          test "Multiple Fr children with gap distribute proportionally" {
              let c1 = leaf 50f 50f |> width (Fr 1f) |> grow 1f
              let c2 = leaf 50f 50f |> width (Fr 1f) |> grow 1f
              let c3 = leaf 50f 50f |> width (Fr 1f) |> grow 1f
              let container = row 10f [| c1; c2; c3 |] |> width (Px 320f) |> height (Px 100f)

              let result = LayoutCompute.compute { Width = 320f; Height = 100f } container

              // 320 total, 20 gap (10+10), 300 for children, 100 each
              Expect.floatClose Accuracy.medium (float result.Children.[0].Rect.Width) 100.0 "c1"
              Expect.floatClose Accuracy.medium (float result.Children.[1].Rect.Width) 100.0 "c2"
              Expect.floatClose Accuracy.medium (float result.Children.[2].Rect.Width) 100.0 "c3"
          } ]
