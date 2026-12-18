module Fenix.Layout.Tests.JustifyContentTests

open Expecto
open Fenix.Core
open Fenix.Layout
open Fenix.Layout.Combinators

let tests =
    testList
        "JustifyContent"
        [ test "Justify.Start aligns to left" {
              let c1 = elem "c1" [||] |> width (Px 50f) |> height (Px 50f)
              let c2 = elem "c2" [||] |> width (Px 50f) |> height (Px 50f)

              let container =
                  row 0f [| c1; c2 |] |> width (Px 200f) |> height (Px 100f) |> justifyStart

              let result = LayoutCompute.compute { Width = 200f; Height = 100f } container

              Expect.floatClose Accuracy.medium (float result.Children.[0].Rect.X) 0.0 "Child 1 X"
              Expect.floatClose Accuracy.medium (float result.Children.[1].Rect.X) 50.0 "Child 2 X"
          }

          test "Justify.Center centers children" {
              let c1 = elem "c1" [||] |> width (Px 50f) |> height (Px 50f)
              let c2 = elem "c2" [||] |> width (Px 50f) |> height (Px 50f)

              let container =
                  row 0f [| c1; c2 |] |> width (Px 200f) |> height (Px 100f) |> justifyCenter

              let result = LayoutCompute.compute { Width = 200f; Height = 100f } container

              Expect.floatClose Accuracy.medium (float result.Children.[0].Rect.X) 50.0 "Child 1 X"
              Expect.floatClose Accuracy.medium (float result.Children.[1].Rect.X) 100.0 "Child 2 X"
          }

          test "Justify.Center and Align.Center center a child larger than the box on both sides" {
              let child =
                  elem "c" [||] |> width (Px 15f) |> height (Px 15f) |> shrink 0f |> alignCenter

              let container =
                  row 0f [| child |]
                  |> width (Px 16f)
                  |> height (Px 16f)
                  |> padding 8f
                  |> justifyCenter

              let result = LayoutCompute.compute { Width = 100f; Height = 100f } container
              let rect = result.Children.[0].Rect

              Expect.floatClose Accuracy.medium (float (rect.X + rect.Width / 2f)) 8.0 "centered across"
              Expect.floatClose Accuracy.medium (float (rect.Y + rect.Height / 2f)) 8.0 "centered down"
          }

          test "Justify.End aligns to right" {
              let c1 = elem "c1" [||] |> width (Px 50f) |> height (Px 50f)
              let c2 = elem "c2" [||] |> width (Px 50f) |> height (Px 50f)

              let container =
                  row 0f [| c1; c2 |] |> width (Px 200f) |> height (Px 100f) |> justifyEnd

              let result = LayoutCompute.compute { Width = 200f; Height = 100f } container

              Expect.floatClose Accuracy.medium (float result.Children.[0].Rect.X) 100.0 "Child 1 X"
              Expect.floatClose Accuracy.medium (float result.Children.[1].Rect.X) 150.0 "Child 2 X"
          }

          test "Justify.Between spaces evenly" {
              let c1 = elem "c1" [||] |> width (Px 50f) |> height (Px 50f)
              let c2 = elem "c2" [||] |> width (Px 50f) |> height (Px 50f)
              let c3 = elem "c3" [||] |> width (Px 50f) |> height (Px 50f)

              let container =
                  row 0f [| c1; c2; c3 |] |> width (Px 200f) |> height (Px 100f) |> justifyBetween

              let result = LayoutCompute.compute { Width = 200f; Height = 100f } container

              Expect.floatClose Accuracy.medium (float result.Children.[0].Rect.X) 0.0 "Child 1 X"
              Expect.floatClose Accuracy.medium (float result.Children.[1].Rect.X) 75.0 "Child 2 X"
              Expect.floatClose Accuracy.medium (float result.Children.[2].Rect.X) 150.0 "Child 3 X"
          } ]
