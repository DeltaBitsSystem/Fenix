module Fenix.Layout.Tests.MarginLayoutTests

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
        "MarginLayout"
        [ test "Margin offsets child position" {
              let c1 = leaf 80f 50f |> margin 10f
              let container = row 0f [| c1 |] |> width (Px 200f) |> height (Px 100f)

              let result = LayoutCompute.compute { Width = 200f; Height = 100f } container

              Expect.floatClose Accuracy.medium (float result.Children.[0].Rect.X) 10.0 "margin-left shifts X"
              Expect.floatClose Accuracy.medium (float result.Children.[0].Rect.Y) 10.0 "margin-top shifts Y"
          }

          test "Margin reduces child content area" {
              let c1 = leaf 80f 50f |> margin 10f |> alignStart
              let container = row 0f [| c1 |] |> width (Px 200f) |> height (Px 100f)

              let result = LayoutCompute.compute { Width = 200f; Height = 100f } container

              // DesiredSize includes margin (100x70 slot); content keeps its size minus margins
              Expect.floatClose
                  Accuracy.medium
                  (float result.Children.[0].Rect.Width)
                  80.0
                  "margin-left+right subtracted"

              Expect.floatClose
                  Accuracy.medium
                  (float result.Children.[0].Rect.Height)
                  50.0
                  "margin-top+bottom subtracted"
          }

          test "Two children with margin both offset" {
              let c1 = leaf 80f 50f |> margin 10f
              let c2 = leaf 80f 50f |> margin 10f
              let container = row 0f [| c1; c2 |] |> width (Px 200f) |> height (Px 100f)

              let result = LayoutCompute.compute { Width = 200f; Height = 100f } container

              Expect.floatClose Accuracy.medium (float result.Children.[0].Rect.X) 10.0 "c1 margin-left"

              Expect.floatClose
                  Accuracy.medium
                  (float result.Children.[1].Rect.X)
                  110.0
                  "c2 X (100 slot + 10 margin-left)"
          }

          test "Container padding plus child margin stack" {
              let c1 = leaf 60f 30f |> margin 5f
              let container = row 0f [| c1 |] |> width (Px 100f) |> height (Px 60f) |> padding 10f

              let result = LayoutCompute.compute { Width = 100f; Height = 60f } container

              Expect.floatClose Accuracy.medium (float result.Children.[0].Rect.X) 15.0 "padding 10 + margin 5"
              Expect.floatClose Accuracy.medium (float result.Children.[0].Rect.Y) 15.0 "padding 10 + margin 5"
          }

          test "Negative margins do not cause errors" {
              let c1 = leaf 80f 50f |> margin -5f
              let container = row 0f [| c1 |] |> width (Px 200f) |> height (Px 100f)

              let result = LayoutCompute.compute { Width = 200f; Height = 100f } container

              Expect.isTrue (result.Children.[0].Rect.Width >= 0f) "width non-negative"
              Expect.isTrue (result.Children.[0].Rect.Height >= 0f) "height non-negative"
          }

          test "MarginX affects only horizontal position" {
              let c1 = leaf 80f 50f |> marginX 15f
              let container = row 0f [| c1 |] |> width (Px 200f) |> height (Px 100f)

              let result = LayoutCompute.compute { Width = 200f; Height = 100f } container

              Expect.floatClose Accuracy.medium (float result.Children.[0].Rect.X) 15.0 "marginX shifts X"
              Expect.floatClose Accuracy.medium (float result.Children.[0].Rect.Y) 0.0 "Y unchanged"
          }

          test "MarginY affects only vertical position" {
              let c1 = leaf 80f 50f |> marginY 15f
              let container = row 0f [| c1 |] |> width (Px 200f) |> height (Px 100f)

              let result = LayoutCompute.compute { Width = 200f; Height = 100f } container

              Expect.floatClose Accuracy.medium (float result.Children.[0].Rect.X) 0.0 "X unchanged"
              Expect.floatClose Accuracy.medium (float result.Children.[0].Rect.Y) 15.0 "marginY shifts Y"
          }

          test "Margin applied after grow distribution" {
              let c1 = leaf 50f 50f |> grow 1f |> margin 10f
              let container = row 0f [| c1 |] |> width (Px 200f) |> height (Px 100f)

              let result = LayoutCompute.compute { Width = 200f; Height = 100f } container

              Expect.floatClose
                  Accuracy.medium
                  (float result.Children.[0].Rect.Width)
                  180.0
                  "width = 200 (slot) - 20 (margin)"

              Expect.floatClose Accuracy.medium (float result.Children.[0].Rect.X) 10.0 "margin-left offset"
          } ]
