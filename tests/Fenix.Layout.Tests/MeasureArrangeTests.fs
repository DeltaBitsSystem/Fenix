module Fenix.Layout.Tests.MeasureArrangeTests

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
        "MeasureArrange"
        [ test "Measure produces desired sizes respecting constraints" {
              let c1 = leaf 100f 50f
              let c2 = leaf 100f 50f
              let container = row 0f [| c1; c2 |]

              let measureResult =
                  Measure.measure
                      { MinWidth = 0f
                        MaxWidth = 300f
                        MinHeight = 0f
                        MaxHeight = 100f }
                      container

              Expect.floatClose Accuracy.medium (float measureResult.DesiredSize.Width) 200.0 "desired width = 100+100"

              Expect.floatClose
                  Accuracy.medium
                  (float measureResult.DesiredSize.Height)
                  50.0
                  "desired height = max(50,50)"
          }

          test "Measure constraint clamps desired size" {
              let c1 = leaf 300f 50f

              let measureResult =
                  Measure.measure
                      { MinWidth = 0f
                        MaxWidth = 200f
                        MinHeight = 0f
                        MaxHeight = 100f }
                      c1

              Expect.floatClose Accuracy.medium (float measureResult.DesiredSize.Width) 200.0 "clamped to MaxWidth 200"
              Expect.floatClose Accuracy.medium (float measureResult.DesiredSize.Height) 50.0 "height unchanged"
          }

          test "Arrange produces positions respecting alignment" {
              let c1 = leaf 80f 50f
              let c2 = leaf 80f 50f
              let container = row 0f [| c1; c2 |]

              let measureResult =
                  Measure.measure
                      { MinWidth = 0f
                        MaxWidth = 300f
                        MinHeight = 0f
                        MaxHeight = 100f }
                      container

              let arrangeRect =
                  { X = 0f
                    Y = 0f
                    Width = 300f
                    Height = 100f }

              let arrangeResult = Arrange.arrange arrangeRect container measureResult

              Expect.floatClose Accuracy.medium (float arrangeResult.Children.[0].Rect.X) 0.0 "c1 at start"
              Expect.floatClose Accuracy.medium (float arrangeResult.Children.[0].Rect.Width) 80.0 "c1 width"
              Expect.floatClose Accuracy.medium (float arrangeResult.Children.[1].Rect.X) 80.0 "c2 after c1"
              Expect.floatClose Accuracy.medium (float arrangeResult.Children.[1].Rect.Width) 80.0 "c2 width"
          }

          test "Engine.compute matches LayoutCompute.compute" {
              let c1 = leaf 100f 50f
              let container = row 0f [| c1 |]

              let engineResult =
                  Engine.compute
                      { MinWidth = 0f
                        MaxWidth = 200f
                        MinHeight = 0f
                        MaxHeight = 100f }
                      container

              let layoutResult = LayoutCompute.compute { Width = 200f; Height = 100f } container

              Expect.floatClose
                  Accuracy.medium
                  (float engineResult.Rect.Width)
                  (float layoutResult.Rect.Width)
                  "root width"

              Expect.floatClose
                  Accuracy.medium
                  (float engineResult.Rect.Height)
                  (float layoutResult.Rect.Height)
                  "root height"

              Expect.floatClose
                  Accuracy.medium
                  (float engineResult.Children.[0].Rect.Width)
                  (float layoutResult.Children.[0].Rect.Width)
                  "child width"

              Expect.floatClose
                  Accuracy.medium
                  (float engineResult.Children.[0].Rect.Height)
                  (float layoutResult.Children.[0].Rect.Height)
                  "child height"

              Expect.floatClose
                  Accuracy.medium
                  (float engineResult.Children.[0].Rect.X)
                  (float layoutResult.Children.[0].Rect.X)
                  "child X"
          }

          test "Measure and arrange two-pass: desired sizes flow up, positions flow down" {
              let inner = leaf 60f 30f
              let outer = leaf 100f 50f
              let container = col 0f [| outer; inner |]

              let constraint' =
                  { MinWidth = 0f
                    MaxWidth = 100f
                    MinHeight = 0f
                    MaxHeight = 100f }

              let measureResult = Measure.measure constraint' container

              // Measure: desired sizes flow UP
              Expect.floatClose
                  Accuracy.medium
                  (float measureResult.DesiredSize.Height)
                  80.0
                  "container desired height = 50+30"

              // Arrange: positions flow DOWN
              let arrangeResult =
                  Arrange.arrange
                      { X = 0f
                        Y = 0f
                        Width = 100f
                        Height = 100f }
                      container
                      measureResult

              Expect.floatClose Accuracy.medium (float arrangeResult.Children.[0].Rect.Y) 0.0 "outer at top"
              Expect.floatClose Accuracy.medium (float arrangeResult.Children.[1].Rect.Y) 50.0 "inner below outer"
          }

          test "Arrange with justify center positions children correctly" {
              let c1 = leaf 60f 30f
              let container = row 0f [| c1 |] |> justifyCenter

              let measureResult =
                  Measure.measure
                      { MinWidth = 0f
                        MaxWidth = 200f
                        MinHeight = 0f
                        MaxHeight = 100f }
                      container

              let arrangeResult =
                  Arrange.arrange
                      { X = 0f
                        Y = 0f
                        Width = 200f
                        Height = 100f }
                      container
                      measureResult

              // 200 wide, child 60 wide -> centered at (200-60)/2 = 70
              Expect.floatClose Accuracy.medium (float arrangeResult.Children.[0].Rect.X) 70.0 "centered X"
          }

          test "Arrange with justify end positions children at end" {
              let c1 = leaf 60f 30f
              let container = row 0f [| c1 |] |> justifyEnd

              let measureResult =
                  Measure.measure
                      { MinWidth = 0f
                        MaxWidth = 200f
                        MinHeight = 0f
                        MaxHeight = 100f }
                      container

              let arrangeResult =
                  Arrange.arrange
                      { X = 0f
                        Y = 0f
                        Width = 200f
                        Height = 100f }
                      container
                      measureResult

              // 200 wide, child 60 wide -> at end: 200-60 = 140
              Expect.floatClose Accuracy.medium (float arrangeResult.Children.[0].Rect.X) 140.0 "end-aligned X"
          }

          test "Measure constraint min enforces minimum size" {
              let c1 = leaf 30f 20f

              let measureResult =
                  Measure.measure
                      { MinWidth = 100f
                        MaxWidth = 200f
                        MinHeight = 50f
                        MaxHeight = 100f }
                      c1

              Expect.floatClose Accuracy.medium (float measureResult.DesiredSize.Width) 100.0 "clamped to MinWidth 100"
              Expect.floatClose Accuracy.medium (float measureResult.DesiredSize.Height) 50.0 "clamped to MinHeight 50"
          } ]
