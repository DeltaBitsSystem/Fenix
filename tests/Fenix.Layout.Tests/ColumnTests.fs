module Fenix.Layout.Tests.ColumnTests

open Expecto
open Fenix.Core
open Fenix.Layout
open Fenix.Layout.Combinators

let tests =
    testList
        "Column"
        [
          // ════════════════════════════════════════════════════
          // Basic column layout
          // ════════════════════════════════════════════════════

          test "Col with 2 fixed children" {
              let c1 = elem "c1" [||] |> width (Px 80f) |> height (Px 50f)
              let c2 = elem "c2" [||] |> width (Px 80f) |> height (Px 50f)
              let container = col 0f [| c1; c2 |] |> width (Px 200f) |> height (Px 120f)

              let result = LayoutCompute.compute { Width = 200f; Height = 120f } container

              Expect.equal result.Children.Length 2 "Should have 2 children"
              Expect.floatClose Accuracy.medium (float result.Children.[0].Rect.Y) 0.0 "Child 1 Y"
              Expect.floatClose Accuracy.medium (float result.Children.[0].Rect.Height) 50.0 "Child 1 Height"
              Expect.floatClose Accuracy.medium (float result.Children.[1].Rect.Y) 50.0 "Child 2 Y"
              Expect.floatClose Accuracy.medium (float result.Children.[1].Rect.Height) 50.0 "Child 2 Height"
          }

          test "Col with gap between children" {
              let c1 = elem "c1" [||] |> width (Px 80f) |> height (Px 50f)
              let c2 = elem "c2" [||] |> width (Px 80f) |> height (Px 50f)
              let container = col 10f [| c1; c2 |] |> width (Px 200f) |> height (Px 120f)

              let result = LayoutCompute.compute { Width = 200f; Height = 120f } container

              Expect.floatClose Accuracy.medium (float result.Children.[0].Rect.Y) 0.0 "Child 1 Y"
              Expect.floatClose Accuracy.medium (float result.Children.[1].Rect.Y) 60.0 "Child 2 Y (50 + 10 gap)"
          }

          test "Col with grow children fills remaining space" {
              let c1 = elem "c1" [||] |> width (Px 80f) |> height (Px 50f)
              let c2 = elem "c2" [||] |> width (Px 80f) |> grow 1f
              let container = col 0f [| c1; c2 |] |> width (Px 200f) |> height (Px 120f)

              let result = LayoutCompute.compute { Width = 200f; Height = 120f } container

              Expect.floatClose Accuracy.medium (float result.Children.[0].Rect.Height) 50.0 "Child 1 Height"
              Expect.floatClose Accuracy.medium (float result.Children.[1].Rect.Height) 70.0 "Child 2 Height (120 - 50)"
          }

          test "Col preserves explicit cross sizes with Stretch" {
              let c1 = elem "c1" [||] |> width (Px 80f) |> height (Px 50f)
              let c2 = elem "c2" [||] |> width (Px 120f) |> height (Px 50f)
              let container = col 0f [| c1; c2 |] |> width (Px 200f) |> height (Px 120f)

              let result = LayoutCompute.compute { Width = 200f; Height = 120f } container

              Expect.floatClose Accuracy.medium (float result.Children.[0].Rect.Width) 80.0 "Child 1 explicit width"
              Expect.floatClose Accuracy.medium (float result.Children.[1].Rect.Width) 120.0 "Child 2 explicit width"
          }

          test "Col with justify center" {
              let c1 = elem "c1" [||] |> width (Px 80f) |> height (Px 50f)

              let container =
                  col 0f [| c1 |] |> width (Px 200f) |> height (Px 120f) |> justifyCenter

              let result = LayoutCompute.compute { Width = 200f; Height = 120f } container

              Expect.floatClose Accuracy.medium (float result.Children.[0].Rect.Y) 35.0 "Child 1 Y centered"
          }

          test "Col with justify end" {
              let c1 = elem "c1" [||] |> width (Px 80f) |> height (Px 50f)
              let container = col 0f [| c1 |] |> width (Px 200f) |> height (Px 120f) |> justifyEnd

              let result = LayoutCompute.compute { Width = 200f; Height = 120f } container

              Expect.floatClose Accuracy.medium (float result.Children.[0].Rect.Y) 70.0 "Child 1 Y at end"
          } ]
