module Fenix.Layout.Tests.OverflowTests

open Expecto
open Fenix.Core
open Fenix.Layout
open Fenix.Layout.Combinators

let tests =
    testList
        "Overflow"
        [ test "Overflow.Visible child shrinks to fit" {
              let c1 = elem "c1" [||] |> width (Px 300f) |> height (Px 50f)
              let container = row 0f [| c1 |] |> width (Px 200f) |> height (Px 100f)

              let result = LayoutCompute.compute { Width = 200f; Height = 100f } container

              // Child is wider than container but overflow is visible by default;
              // shrink still applies, overflow only affects clipping at render time
              Expect.floatClose Accuracy.medium (float result.Children.[0].Rect.Width) 200.0 "Child shrunk to container"
          }

          test "Overflow.Hidden clips children" {
              let c1 = elem "c1" [||] |> width (Px 300f) |> height (Px 50f)

              let container =
                  row 0f [| c1 |]
                  |> width (Px 200f)
                  |> height (Px 100f)
                  |> overflow Overflow.Hidden

              let result = LayoutCompute.compute { Width = 200f; Height = 100f } container

              // Layout computes the shrunk size; rendering clips to the container
              Expect.floatClose Accuracy.medium (float result.Children.[0].Rect.Width) 200.0 "Child Width computed"
              Expect.equal container.Layout.Overflow Overflow.Hidden "Container overflow is Hidden"
          }

          test "Overflow.Scroll indicates scrollable" {
              let c1 = elem "c1" [||] |> width (Px 300f) |> height (Px 200f)

              let container =
                  row 0f [| c1 |]
                  |> width (Px 200f)
                  |> height (Px 100f)
                  |> overflow Overflow.Scroll

              let result = LayoutCompute.compute { Width = 200f; Height = 100f } container

              Expect.floatClose Accuracy.medium (float result.Children.[0].Rect.Width) 200.0 "Child Width computed"
              Expect.equal container.Layout.Overflow Overflow.Scroll "Container overflow is Scroll"
          } ]
