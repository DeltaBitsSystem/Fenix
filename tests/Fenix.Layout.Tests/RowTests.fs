module Fenix.Layout.Tests.RowTests

open Expecto
open Fenix.Core
open Fenix.Layout
open Fenix.Layout.Combinators

let tests =
    testList
        "Row"
        [
          // ════════════════════════════════════════════════════
          // Basic row layout
          // ════════════════════════════════════════════════════

          test "Row with 2 fixed children" {
              let c1 = elem "c1" [||] |> width (Px 80f) |> height (Px 50f)
              let c2 = elem "c2" [||] |> width (Px 80f) |> height (Px 50f)
              let container = row 0f [| c1; c2 |] |> width (Px 200f) |> height (Px 100f)

              let result = LayoutCompute.compute { Width = 200f; Height = 100f } container

              Expect.equal result.Children.Length 2 "Should have 2 children"
              Expect.floatClose Accuracy.medium (float result.Children.[0].Rect.X) 0.0 "Child 1 X"
              Expect.floatClose Accuracy.medium (float result.Children.[0].Rect.Width) 80.0 "Child 1 Width"
              Expect.floatClose Accuracy.medium (float result.Children.[1].Rect.X) 80.0 "Child 2 X"
              Expect.floatClose Accuracy.medium (float result.Children.[1].Rect.Width) 80.0 "Child 2 Width"
          }

          test "Row with gap between children" {
              let c1 = elem "c1" [||] |> width (Px 80f) |> height (Px 50f)
              let c2 = elem "c2" [||] |> width (Px 80f) |> height (Px 50f)
              let container = row 10f [| c1; c2 |] |> width (Px 200f) |> height (Px 100f)

              let result = LayoutCompute.compute { Width = 200f; Height = 100f } container

              Expect.floatClose Accuracy.medium (float result.Children.[0].Rect.X) 0.0 "Child 1 X"
              Expect.floatClose Accuracy.medium (float result.Children.[1].Rect.X) 90.0 "Child 2 X (80 + 10 gap)"
          }

          test "Row with grow children fills remaining space" {
              let c1 = elem "c1" [||] |> width (Px 80f) |> height (Px 50f)
              let c2 = elem "c2" [||] |> grow 1f |> height (Px 50f)
              let container = row 0f [| c1; c2 |] |> width (Px 200f) |> height (Px 100f)

              let result = LayoutCompute.compute { Width = 200f; Height = 100f } container

              Expect.floatClose Accuracy.medium (float result.Children.[0].Rect.Width) 80.0 "Child 1 Width"
              Expect.floatClose Accuracy.medium (float result.Children.[1].Rect.Width) 120.0 "Child 2 Width (200 - 80)"
          }

          test "Row preserves explicit cross sizes with Stretch" {
              let c1 = elem "c1" [||] |> width (Px 80f) |> height (Px 30f)
              let c2 = elem "c2" [||] |> width (Px 80f) |> height (Px 60f)
              let container = row 0f [| c1; c2 |] |> width (Px 200f) |> height (Px 100f)

              let result = LayoutCompute.compute { Width = 200f; Height = 100f } container

              Expect.floatClose Accuracy.medium (float result.Children.[0].Rect.Height) 30.0 "Child 1 explicit height"
              Expect.floatClose Accuracy.medium (float result.Children.[1].Rect.Height) 60.0 "Child 2 explicit height"
          }

          test "Row with justify center" {
              let c1 = elem "c1" [||] |> width (Px 80f) |> height (Px 50f)

              let container =
                  row 0f [| c1 |] |> width (Px 200f) |> height (Px 100f) |> justifyCenter

              let result = LayoutCompute.compute { Width = 200f; Height = 100f } container

              Expect.floatClose Accuracy.medium (float result.Children.[0].Rect.X) 60.0 "Child 1 X centered"
          }

          test "Row with justify end" {
              let c1 = elem "c1" [||] |> width (Px 80f) |> height (Px 50f)
              let container = row 0f [| c1 |] |> width (Px 200f) |> height (Px 100f) |> justifyEnd

              let result = LayoutCompute.compute { Width = 200f; Height = 100f } container

              Expect.floatClose Accuracy.medium (float result.Children.[0].Rect.X) 120.0 "Child 1 X at end"
          }

          test "Row with justify space between" {
              let c1 = elem "c1" [||] |> width (Px 80f) |> height (Px 50f)
              let c2 = elem "c2" [||] |> width (Px 80f) |> height (Px 50f)

              let container =
                  row 0f [| c1; c2 |] |> width (Px 200f) |> height (Px 100f) |> justifyBetween

              let result = LayoutCompute.compute { Width = 200f; Height = 100f } container

              Expect.floatClose Accuracy.medium (float result.Children.[0].Rect.X) 0.0 "Child 1 X at start"
              Expect.floatClose Accuracy.medium (float result.Children.[1].Rect.X) 120.0 "Child 2 X at end"
          } ]
