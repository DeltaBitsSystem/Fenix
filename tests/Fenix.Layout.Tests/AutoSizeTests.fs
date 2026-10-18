module Fenix.Layout.Tests.AutoSizeTests

open Expecto
open Fenix.Core
open Fenix.Layout
open Fenix.Layout.Combinators

[<Tests>]
let tests =
    testList
        "AutoSize"
        [ test "MeasureContent reports desired size" {
              let c1 =
                  { elem "auto" [||] with
                      MeasureContent = Some(fun _ -> { Width = 80f; Height = 30f }) }

              let container = row 0f [| c1 |] |> width (Px 200f) |> height (Px 100f)

              let result = LayoutCompute.compute { Width = 200f; Height = 100f } container

              Expect.floatClose Accuracy.medium (float result.Children.[0].Rect.Width) 80.0 "content width"
          }

          test "Auto-sized child does not grow beyond content on main axis" {
              let c1 =
                  { elem "auto" [||] with
                      MeasureContent = Some(fun _ -> { Width = 60f; Height = 20f }) }

              let container = row 0f [| c1 |] |> width (Px 200f) |> height (Px 100f)

              let result = LayoutCompute.compute { Width = 200f; Height = 100f } container

              Expect.floatClose Accuracy.medium (float result.Children.[0].Rect.Width) 60.0 "width stays at content"
          }

          test "Fill constrains content to available space" {
              let c1 =
                  { elem "fill" [||] with
                      MeasureContent = Some(fun _ -> { Width = 500f; Height = 30f }) }
                  |> width Dim.Fill

              let container = row 0f [| c1 |] |> width (Px 200f) |> height (Px 100f)

              let result = LayoutCompute.compute { Width = 200f; Height = 100f } container

              Expect.isTrue (result.Children.[0].Rect.Width <= 200f) "fill caps at container width"
          }

          test "Nested auto-size: parent wraps children" {
              let c1 =
                  { elem "a" [||] with
                      MeasureContent = Some(fun _ -> { Width = 60f; Height = 20f }) }

              let c2 =
                  { elem "b" [||] with
                      MeasureContent = Some(fun _ -> { Width = 40f; Height = 20f }) }

              let parent = row 4f [| c1; c2 |] |> alignStart
              let container = row 0f [| parent |] |> width (Px 300f) |> height (Px 100f)

              let result = LayoutCompute.compute { Width = 300f; Height = 100f } container

              let parentRect = result.Children.[0].Rect
              Expect.floatClose Accuracy.medium (float parentRect.Width) 104.0 "parent wraps children width (60+4+40)"
              Expect.floatClose Accuracy.medium (float parentRect.Height) 20.0 "parent wraps children height"
          }

          test "Auto-sized shrinks to fit constrained container" {
              let c1 =
                  { elem "auto" [||] with
                      MeasureContent = Some(fun _ -> { Width = 300f; Height = 50f }) }

              let container = row 0f [| c1 |] |> width (Px 200f) |> height (Px 100f)

              let result = LayoutCompute.compute { Width = 200f; Height = 100f } container

              Expect.floatClose Accuracy.medium (float result.Children.[0].Rect.Width) 200.0 "shrunk to container width"
          }

          test "Auto-size with zero content has zero width" {
              let c1 =
                  { elem "empty" [||] with
                      MeasureContent = Some(fun _ -> { Width = 0f; Height = 0f }) }

              let container = row 0f [| c1 |] |> width (Px 200f) |> height (Px 100f)

              let result = LayoutCompute.compute { Width = 200f; Height = 100f } container

              Expect.floatClose Accuracy.medium (float result.Children.[0].Rect.Width) 0.0 "zero content width"
          } ]
