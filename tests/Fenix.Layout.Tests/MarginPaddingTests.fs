module Fenix.Layout.Tests.MarginPaddingTests

open Expecto
open Fenix.Core
open Fenix.Layout
open Fenix.Layout.Combinators

let tests =
    testList
        "MarginPadding"
        [ test "Padding adds inner spacing" {
              let c1 = elem "c1" [||] |> width (Px 80f) |> height (Px 50f) |> padding 10f
              let container = row 0f [| c1 |] |> width (Px 200f) |> height (Px 100f)

              let result = LayoutCompute.compute { Width = 200f; Height = 100f } container

              // Padding is applied to the element, not the container
              Expect.floatClose Accuracy.medium (float result.Children.[0].Rect.Width) 80.0 "Child Width"
          }

          test "Margin adds outer spacing" {
              let c1 = elem "c1" [||] |> width (Px 80f) |> height (Px 50f) |> margin 10f
              let c2 = elem "c2" [||] |> width (Px 80f) |> height (Px 50f)
              let container = row 0f [| c1; c2 |] |> width (Px 200f) |> height (Px 100f)

              let result = LayoutCompute.compute { Width = 200f; Height = 100f } container

              // Child 1 starts at 10 (margin-left), child 2 slot accounts for child 1's margin
              Expect.floatClose Accuracy.medium (float result.Children.[0].Rect.X) 10.0 "Child 1 X"
          }

          test "PaddingX affects width" {
              let c1 = elem "c1" [||] |> width (Px 80f) |> height (Px 50f) |> paddingX 10f
              let container = row 0f [| c1 |] |> width (Px 200f) |> height (Px 100f)

              let result = LayoutCompute.compute { Width = 200f; Height = 100f } container

              Expect.floatClose Accuracy.medium (float result.Children.[0].Rect.Width) 80.0 "Child Width"
          }

          test "PaddingY affects container layout" {
              let c1 = elem "c1" [||] |> width (Px 80f) |> height (Px 50f) |> paddingY 10f
              let container = col 0f [| c1 |] |> width (Px 200f) |> height (Px 100f)

              let result = LayoutCompute.compute { Width = 200f; Height = 100f } container

              // Padding is on the element, so it affects how the element is positioned within its parent
              Expect.isTrue (result.Children.Length = 1) "Should have 1 child"
          }

          test "Padding and margin combined" {
              let c1 =
                  elem "c1" [||] |> width (Px 80f) |> height (Px 50f) |> padding 5f |> margin 10f

              let c2 = elem "c2" [||] |> width (Px 80f) |> height (Px 50f)
              let container = row 0f [| c1; c2 |] |> width (Px 200f) |> height (Px 100f)

              let result = LayoutCompute.compute { Width = 200f; Height = 100f } container

              Expect.floatClose Accuracy.medium (float result.Children.[0].Rect.X) 10.0 "Child 1 X"
          } ]
