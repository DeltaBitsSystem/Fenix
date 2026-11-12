module Fenix.Layout.Tests.OverlayTests

open Expecto
open Fenix.Core
open Fenix.Layout
open Fenix.Layout.Combinators

let private leaf id widthValue heightValue =
    elem id [||] |> width widthValue |> height heightValue

let tests =
    testList
        "Overlay"
        [ test "Overlay layers share the same origin" {
              let root =
                  overlay
                      [| leaf "background" Dim.Fill Dim.Fill
                         leaf "popup" (Dim.Px 220f) (Dim.Px 160f) |]
                  |> width (Px 800f)
                  |> height (Px 600f)

              let result = LayoutCompute.compute { Width = 800f; Height = 600f } root

              Expect.floatClose Accuracy.medium (float result.Children.[0].Rect.X) 0.0 "background x"
              Expect.floatClose Accuracy.medium (float result.Children.[0].Rect.Y) 0.0 "background y"
              Expect.floatClose Accuracy.medium (float result.Children.[1].Rect.X) 0.0 "popup x"
              Expect.floatClose Accuracy.medium (float result.Children.[1].Rect.Y) 0.0 "popup y"
              Expect.floatClose Accuracy.medium (float result.Children.[1].Rect.Width) 220.0 "popup width"
              Expect.floatClose Accuracy.medium (float result.Children.[1].Rect.Height) 160.0 "popup height"
          }

          test "Overlay fill layer covers the overlay bounds" {
              let root =
                  overlay [| leaf "layer" Dim.Fill Dim.Fill |]
                  |> width (Px 400f)
                  |> height (Px 300f)

              let result = LayoutCompute.compute { Width = 400f; Height = 300f } root

              Expect.floatClose Accuracy.medium (float result.Children.[0].Rect.Width) 400.0 "fill width"
              Expect.floatClose Accuracy.medium (float result.Children.[0].Rect.Height) 300.0 "fill height"
          }

          test "Overlay desired size is the largest layer" {
              let root =
                  overlay
                      [| leaf "small" (Dim.Px 120f) (Dim.Px 40f)
                         leaf "large" (Dim.Px 240f) (Dim.Px 90f) |]
                  |> padding 10f

              let measured =
                  Measure.measure
                      { MinWidth = 0f
                        MaxWidth = 800f
                        MinHeight = 0f
                        MaxHeight = 600f }
                      root

              Expect.floatClose Accuracy.medium (float measured.DesiredSize.Width) 260.0 "width includes padding"
              Expect.floatClose Accuracy.medium (float measured.DesiredSize.Height) 110.0 "height includes padding"
          }

          test "Overlay children keep the overlay padding offset" {
              let root =
                  overlay [| leaf "layer" (Dim.Px 100f) (Dim.Px 50f) |]
                  |> padding 8f
                  |> width (Px 300f)
                  |> height (Px 200f)

              let result = LayoutCompute.compute { Width = 300f; Height = 200f } root

              Expect.floatClose Accuracy.medium (float result.Children.[0].Rect.X) 8.0 "padding left"
              Expect.floatClose Accuracy.medium (float result.Children.[0].Rect.Y) 8.0 "padding top"
          }

          test "Overlay does not disturb a surrounding column" {
              let header = leaf "header" Dim.Fill (Dim.Px 40f) |> shrink 0f

              let body = overlay [| leaf "body" Dim.Fill Dim.Fill |] |> grow 1f

              let root = col 0f [| header; body |] |> width (Px 500f) |> height (Px 300f)

              let result = LayoutCompute.compute { Width = 500f; Height = 300f } root

              Expect.floatClose Accuracy.medium (float result.Children.[0].Rect.Height) 40.0 "header height"
              Expect.floatClose Accuracy.medium (float result.Children.[1].Rect.Y) 40.0 "body starts after header"
              Expect.floatClose Accuracy.medium (float result.Children.[1].Rect.Height) 260.0 "body fills the rest"
          } ]
