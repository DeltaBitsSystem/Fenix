module Fenix.Layout.Tests.AlignItemsTests

open Expecto
open Fenix.Core
open Fenix.Layout
open Fenix.Layout.Combinators

let tests =
    testList
        "AlignItems"
        [ test "Align.Stretch preserves explicit cross sizes" {
              let c1 = elem "c1" [||] |> width (Px 80f) |> height (Px 30f)
              let c2 = elem "c2" [||] |> width (Px 80f) |> height (Px 60f)
              let container = row 0f [| c1; c2 |] |> width (Px 200f) |> height (Px 100f)

              let result = LayoutCompute.compute { Width = 200f; Height = 100f } container

              Expect.floatClose Accuracy.medium (float result.Children.[0].Rect.Height) 30.0 "Child 1 explicit height"
              Expect.floatClose Accuracy.medium (float result.Children.[1].Rect.Height) 60.0 "Child 2 explicit height"
          }

          test "Align.Start aligns to top" {
              let c1 = elem "c1" [||] |> width (Px 80f) |> height (Px 30f)
              let c2 = elem "c2" [||] |> width (Px 80f) |> height (Px 60f)

              let container =
                  row 0f [| c1; c2 |] |> width (Px 200f) |> height (Px 100f) |> alignStretch // Set parent to stretch first

              // Override children to not stretch
              let c1' = c1 |> alignStart
              let c2' = c2 |> alignStart

              let container' =
                  { container with
                      Children = [| c1'; c2' |] }

              let result = LayoutCompute.compute { Width = 200f; Height = 100f } container'

              Expect.floatClose Accuracy.medium (float result.Children.[0].Rect.Y) 0.0 "Child 1 Y"
              Expect.floatClose Accuracy.medium (float result.Children.[1].Rect.Y) 0.0 "Child 2 Y"
          }

          test "Align.Center centers vertically" {
              let c1 = elem "c1" [||] |> width (Px 80f) |> height (Px 30f) |> alignCenter
              let c2 = elem "c2" [||] |> width (Px 80f) |> height (Px 60f) |> alignCenter
              let container = row 0f [| c1; c2 |] |> width (Px 200f) |> height (Px 100f)

              let result = LayoutCompute.compute { Width = 200f; Height = 100f } container

              Expect.floatClose Accuracy.medium (float result.Children.[0].Rect.Y) 35.0 "Child 1 Y centered"
              Expect.floatClose Accuracy.medium (float result.Children.[1].Rect.Y) 20.0 "Child 2 Y centered"
          }

          test "Align.End aligns to bottom" {
              let c1 = elem "c1" [||] |> width (Px 80f) |> height (Px 30f) |> alignEnd
              let c2 = elem "c2" [||] |> width (Px 80f) |> height (Px 60f) |> alignEnd
              let container = row 0f [| c1; c2 |] |> width (Px 200f) |> height (Px 100f)

              let result = LayoutCompute.compute { Width = 200f; Height = 100f } container

              Expect.floatClose Accuracy.medium (float result.Children.[0].Rect.Y) 70.0 "Child 1 Y at bottom"
              Expect.floatClose Accuracy.medium (float result.Children.[1].Rect.Y) 40.0 "Child 2 Y at bottom"
          }

          test "AlignSelf overrides parent alignment" {
              // Parent has default Stretch, child 1 overrides to End
              let c1 = elem "c1" [||] |> width (Px 80f) |> height (Px 30f) |> alignEnd
              let c2 = elem "c2" [||] |> width (Px 80f)
              let container = row 0f [| c1; c2 |] |> width (Px 200f) |> height (Px 100f)

              let result = LayoutCompute.compute { Width = 200f; Height = 100f } container

              // c1 should be at bottom (End), c2 should stretch (parent default)
              Expect.floatClose Accuracy.medium (float result.Children.[0].Rect.Y) 70.0 "Child 1 Y aligned end"
              Expect.floatClose Accuracy.medium (float result.Children.[1].Rect.Height) 100.0 "Child 2 stretched"
          }
          test "Stretch should NOT override explicit cross size (height)" {
              let c1 = elem "c1" [||] |> width (Px 80f) |> height (Px 30f)
              let container = row 0f [| c1 |] |> width (Px 200f) |> height (Px 100f)

              let result = LayoutCompute.compute { Width = 200f; Height = 100f } container

              Expect.floatClose
                  Accuracy.medium
                  (float result.Children.[0].Rect.Height)
                  30.0
                  "Child Height kept at explicit 30px"

              Expect.floatClose Accuracy.medium (float result.Children.[0].Rect.Y) 0.0 "Child Y at top"
          }

          test "Stretch should fill cross axis when cross size is auto" {
              let c1 = elem "c1" [||] |> width (Px 80f)
              let container = row 0f [| c1 |] |> width (Px 200f) |> height (Px 100f)

              let result = LayoutCompute.compute { Width = 200f; Height = 100f } container

              Expect.floatClose
                  Accuracy.medium
                  (float result.Children.[0].Rect.Height)
                  100.0
                  "Child height stretched to fill cross axis"
          }

          test "Stretch in column should NOT override explicit width" {
              let c1 = elem "c1" [||] |> width (Px 30f) |> height (Px 80f)
              let container = col 0f [| c1 |] |> width (Px 200f) |> height (Px 100f)

              let result = LayoutCompute.compute { Width = 200f; Height = 100f } container

              Expect.floatClose
                  Accuracy.medium
                  (float result.Children.[0].Rect.Width)
                  30.0
                  "Child width kept at explicit 30px"
          }

          test "Stretch in column should fill cross axis when width is auto" {
              let c1 = elem "c1" [||] |> height (Px 80f)
              let container = col 0f [| c1 |] |> width (Px 200f) |> height (Px 100f)

              let result = LayoutCompute.compute { Width = 200f; Height = 100f } container

              Expect.floatClose
                  Accuracy.medium
                  (float result.Children.[0].Rect.Width)
                  200.0
                  "Child width stretched to fill cross axis"
          } ]
