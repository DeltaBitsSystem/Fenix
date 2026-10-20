module Fenix.Layout.Tests.EdgeCaseTests

open Expecto
open Fenix.Core
open Fenix.Layout
open Fenix.Layout.Combinators

let tests =
    testList
        "EdgeCases"
        [ test "Empty container" {
              let container = row 0f [||] |> width (Px 200f) |> height (Px 100f)

              let result = LayoutCompute.compute { Width = 200f; Height = 100f } container

              Expect.equal result.Children.Length 0 "Should have no children"
          }

          test "Single child" {
              let c1 = elem "c1" [||] |> width (Px 100f) |> height (Px 50f)
              let container = row 0f [| c1 |] |> width (Px 200f) |> height (Px 100f)

              let result = LayoutCompute.compute { Width = 200f; Height = 100f } container

              Expect.equal result.Children.Length 1 "Should have 1 child"
              Expect.floatClose Accuracy.medium (float result.Children.[0].Rect.X) 0.0 "Child X"
          }

          test "Zero size container" {
              let c1 = elem "c1" [||] |> width (Px 100f) |> height (Px 50f)
              let container = row 0f [| c1 |] |> width (Px 0f) |> height (Px 0f)

              let result = LayoutCompute.compute { Width = 0f; Height = 0f } container

              Expect.isTrue (result.Children.Length >= 0) "Should compute without error"
          }

          test "Children larger than container shrink to fit" {
              let c1 = elem "c1" [||] |> width (Px 300f) |> height (Px 200f)
              let container = row 0f [| c1 |] |> width (Px 100f) |> height (Px 50f)

              let result = LayoutCompute.compute { Width = 100f; Height = 50f } container

              Expect.floatClose Accuracy.medium (float result.Children.[0].Rect.Width) 100.0 "Child shrunk to container"
          }

          test "Negative gap treated as zero" {
              let c1 = elem "c1" [||] |> width (Px 80f) |> height (Px 50f)
              let c2 = elem "c2" [||] |> width (Px 80f) |> height (Px 50f)
              let container = row -10f [| c1; c2 |] |> width (Px 200f) |> height (Px 100f)

              let result = LayoutCompute.compute { Width = 200f; Height = 100f } container

              Expect.floatClose Accuracy.medium (float result.Children.[1].Rect.X) 80.0 "Child 2 X (no negative gap)"
          }

          test "Zero grow value" {
              let c1 = elem "c1" [||] |> width (Px 80f) |> height (Px 50f) |> grow 0f
              let container = row 0f [| c1 |] |> width (Px 200f) |> height (Px 100f)

              let result = LayoutCompute.compute { Width = 200f; Height = 100f } container

              Expect.floatClose Accuracy.medium (float result.Children.[0].Rect.Width) 80.0 "Child Width with grow 0"
          }

          test "Shrink with floating-point remainder terminates (regression)" {
              let c1 = elem "c1" [||] |> width (Px 30f) |> height (Px 30f)
              let c2 = elem "c2" [||] |> width (Px 36f) |> height (Px 36f)
              let c3 = elem "c3" [||] |> width (Px 32f) |> height (Px 32f)
              let c4 = elem "c4" [||] |> width Dim.Fill |> height (Px 800f)
              let c5 = elem "c5" [||] |> width (Px 24f) |> height (Px 24f)

              let container =
                  col 0f [| c1; c2; c3; c4; c5 |] |> width (Px 1280f) |> height (Px 800f)

              let sw = System.Diagnostics.Stopwatch.StartNew()
              let result = LayoutCompute.compute { Width = 1280f; Height = 800f } container
              sw.Stop()

              Expect.isLessThan sw.ElapsedMilliseconds 1000L "Should complete in under 1 second"
              Expect.floatClose Accuracy.medium (float result.Rect.Height) 800.0 "Total height"
          } ]
