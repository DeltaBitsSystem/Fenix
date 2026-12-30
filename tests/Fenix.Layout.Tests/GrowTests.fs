module Fenix.Layout.Tests.GrowTests

open Expecto
open Fenix.Core
open Fenix.Layout
open Fenix.Layout.Combinators

let tests =
    testList
        "Grow"
        [
          // ════════════════════════════════════════════════════
          // Grow property
          // ════════════════════════════════════════════════════

          test "Grow 0 does not expand" {
              let c1 = elem "c1" [||] |> width (Px 80f) |> height (Px 50f) |> grow 0f
              let c2 = elem "c2" [||] |> width (Px 80f) |> height (Px 50f) |> grow 0f
              let container = row 0f [| c1; c2 |] |> width (Px 200f) |> height (Px 100f)

              let result = LayoutCompute.compute { Width = 200f; Height = 100f } container

              Expect.floatClose Accuracy.medium (float result.Children.[0].Rect.Width) 80.0 "Child 1 Width"
              Expect.floatClose Accuracy.medium (float result.Children.[1].Rect.Width) 80.0 "Child 2 Width"
          }

          test "Grow 1 expands to fill" {
              let c1 = elem "c1" [||] |> width (Px 80f) |> height (Px 50f)
              let c2 = elem "c2" [||] |> width (Px 80f) |> height (Px 50f) |> grow 1f
              let container = row 0f [| c1; c2 |] |> width (Px 200f) |> height (Px 100f)

              let result = LayoutCompute.compute { Width = 200f; Height = 100f } container

              Expect.floatClose Accuracy.medium (float result.Children.[0].Rect.Width) 80.0 "Child 1 Width"
              Expect.floatClose Accuracy.medium (float result.Children.[1].Rect.Width) 120.0 "Child 2 Width expanded"
          }

          test "Grow distributes proportionally" {
              let c1 = elem "c1" [||] |> width (Px 80f) |> height (Px 50f) |> grow 1f
              let c2 = elem "c2" [||] |> width (Px 80f) |> height (Px 50f) |> grow 2f
              let container = row 0f [| c1; c2 |] |> width (Px 260f) |> height (Px 100f)

              let result = LayoutCompute.compute { Width = 260f; Height = 100f } container

              // 260 - 80 - 80 = 100 remaining, 1:2 ratio
              Expect.floatClose Accuracy.low (float result.Children.[0].Rect.Width) 113.33 "Child 1 Width"
              Expect.floatClose Accuracy.low (float result.Children.[1].Rect.Width) 146.67 "Child 2 Width"
          }

          test "Grow in column direction" {
              let c1 = elem "c1" [||] |> width (Px 80f) |> height (Px 50f)
              let c2 = elem "c2" [||] |> width (Px 80f) |> height (Px 50f) |> grow 1f
              let container = col 0f [| c1; c2 |] |> width (Px 200f) |> height (Px 150f)

              let result = LayoutCompute.compute { Width = 200f; Height = 150f } container

              Expect.floatClose Accuracy.medium (float result.Children.[0].Rect.Height) 50.0 "Child 1 Height"
              Expect.floatClose Accuracy.medium (float result.Children.[1].Rect.Height) 100.0 "Child 2 Height expanded"
          }

          test "Multiple grow children share space equally" {
              let c1 = elem "c1" [||] |> width (Px 50f) |> height (Px 50f) |> grow 1f
              let c2 = elem "c2" [||] |> width (Px 50f) |> height (Px 50f) |> grow 1f
              let c3 = elem "c3" [||] |> width (Px 50f) |> height (Px 50f) |> grow 1f
              let container = row 0f [| c1; c2; c3 |] |> width (Px 200f) |> height (Px 100f)

              let result = LayoutCompute.compute { Width = 200f; Height = 100f } container

              // 200 - 150 = 50 remaining, divided by 3
              Expect.floatClose Accuracy.low (float result.Children.[0].Rect.Width) 66.67 "Child 1 Width"
              Expect.floatClose Accuracy.low (float result.Children.[1].Rect.Width) 66.67 "Child 2 Width"
              Expect.floatClose Accuracy.low (float result.Children.[2].Rect.Width) 66.67 "Child 3 Width"
          }

          test "a growing child leaves room for its siblings inside a node narrower than its parent" {
              let label = elem "label" [||] |> width (Px 40f) |> height (Px 20f) |> grow 1f
              let value = elem "value" [||] |> width (Px 44f) |> height (Px 20f)
              let line = row 12f [| label; value |]

              let panel = col 0f [| line |] |> width (Px 200f)

              let result =
                  LayoutCompute.compute { Width = 400f; Height = 100f } (overlay [| panel |])

              let line = result.Children.[0].Children.[0]
              Expect.floatClose Accuracy.medium (float line.Children.[0].Rect.Width) 144.0 "the label"
              Expect.floatClose Accuracy.medium (float line.Children.[1].Rect.Width) 44.0 "the value keeps its size"
          } ]
