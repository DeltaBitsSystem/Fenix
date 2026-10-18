module Fenix.Layout.Tests.PropertyTests

open Expecto
open Fenix.Core
open Fenix.Layout

let private node layout children =
    { Layout = layout
      Children = children
      MeasureContent = None
      TextBlockData = None
      Parent = None
      CachedConstraint = None
      CachedMeasure = None
      CachedArrange = None
      IsMeasureValid = true
      IsArrangeValid = true }

let private leaf w h =
    node
        { LayoutProps.Default with
            Width = Some(Dim.Px w)
            Height = Some(Dim.Px h) }
        [||]

let tests =
    testList
        "PropertyTests"
        [ test "no overlap in Row: 5 children" {
              let children = Array.init 5 (fun _ -> leaf 20f 20f)

              let root =
                  node
                      { LayoutProps.Default with
                          Direction = Direction.Row
                          Width = Some(Dim.Px 200f)
                          Height = Some(Dim.Px 50f) }
                      children

              let result = LayoutCompute.compute { Width = 200f; Height = 50f } root
              let rects = result.Children |> Array.map (fun c -> c.Rect)

              for i in 0 .. rects.Length - 2 do
                  Expect.isTrue (rects.[i].X + rects.[i].Width <= rects.[i + 1].X) "no overlap"
          }

          test "no overlap in Column: 5 children" {
              let children = Array.init 5 (fun _ -> leaf 20f 20f)

              let root =
                  node
                      { LayoutProps.Default with
                          Direction = Direction.Column
                          Width = Some(Dim.Px 50f)
                          Height = Some(Dim.Px 200f) }
                      children

              let result = LayoutCompute.compute { Width = 50f; Height = 200f } root
              let rects = result.Children |> Array.map (fun c -> c.Rect)

              for i in 0 .. rects.Length - 2 do
                  Expect.isTrue (rects.[i].Y + rects.[i].Height <= rects.[i + 1].Y) "no overlap"
          }

          test "all children present: 10 children" {
              let children = Array.init 10 (fun _ -> leaf 10f 10f)

              let root =
                  node
                      { LayoutProps.Default with
                          Direction = Direction.Row
                          Width = Some(Dim.Px 500f)
                          Height = Some(Dim.Px 50f) }
                      children

              let result = LayoutCompute.compute { Width = 500f; Height = 50f } root
              Expect.equal result.Children.Length 10 "all children present"
          }

          test "idempotent: same input same output" {
              let children = Array.init 3 (fun _ -> leaf 30f 30f)

              let root =
                  node
                      { LayoutProps.Default with
                          Direction = Direction.Row
                          Width = Some(Dim.Px 200f)
                          Height = Some(Dim.Px 50f) }
                      children

              let r1 = LayoutCompute.compute { Width = 200f; Height = 50f } root
              let r2 = LayoutCompute.compute { Width = 200f; Height = 50f } root
              Expect.equal r1.Children.Length r2.Children.Length "same number of children"

              for i in 0 .. r1.Children.Length - 1 do
                  Expect.floatClose
                      Accuracy.medium
                      (float r1.Children.[i].Rect.X)
                      (float r2.Children.[i].Rect.X)
                      "same X"

                  Expect.floatClose
                      Accuracy.medium
                      (float r1.Children.[i].Rect.Width)
                      (float r2.Children.[i].Rect.Width)
                      "same Width"
          }

          test "grow sum equals container" {
              let children =
                  [| node { LayoutProps.Default with Grow = 1f } [||]
                     node { LayoutProps.Default with Grow = 1f } [||] |]

              let root =
                  node
                      { LayoutProps.Default with
                          Direction = Direction.Row
                          Width = Some(Dim.Px 200f)
                          Height = Some(Dim.Px 50f) }
                      children

              let result = LayoutCompute.compute { Width = 200f; Height = 50f } root
              let totalW = result.Children |> Array.sumBy (fun c -> float c.Rect.Width)
              Expect.floatClose Accuracy.medium totalW 200.0 "total width equals container"
          }

          test "children in container bounds: Row" {
              let children = Array.init 5 (fun _ -> leaf 20f 20f)

              let root =
                  node
                      { LayoutProps.Default with
                          Direction = Direction.Row
                          Width = Some(Dim.Px 100f)
                          Height = Some(Dim.Px 50f) }
                      children

              let result = LayoutCompute.compute { Width = 100f; Height = 50f } root

              for c in result.Children do
                  Expect.isTrue (c.Rect.X >= 0f) "X >= 0"
                  Expect.isTrue (c.Rect.Y >= 0f) "Y >= 0"
          }

          test "children in container bounds: Column" {
              let children = Array.init 5 (fun _ -> leaf 20f 20f)

              let root =
                  node
                      { LayoutProps.Default with
                          Direction = Direction.Column
                          Width = Some(Dim.Px 50f)
                          Height = Some(Dim.Px 100f) }
                      children

              let result = LayoutCompute.compute { Width = 50f; Height = 100f } root

              for c in result.Children do
                  Expect.isTrue (c.Rect.X >= 0f) "X >= 0"
                  Expect.isTrue (c.Rect.Y >= 0f) "Y >= 0"
          }

          test "shrink sum reduces to container" {
              let children =
                  [| node
                         { LayoutProps.Default with
                             Width = Some(Dim.Px 150f)
                             Shrink = 1f }
                         [||]
                     node
                         { LayoutProps.Default with
                             Width = Some(Dim.Px 150f)
                             Shrink = 1f }
                         [||] |]

              let root =
                  node
                      { LayoutProps.Default with
                          Direction = Direction.Row
                          Width = Some(Dim.Px 200f)
                          Height = Some(Dim.Px 50f) }
                      children

              let result = LayoutCompute.compute { Width = 200f; Height = 50f } root
              let totalW = result.Children |> Array.sumBy (fun c -> float c.Rect.Width)
              Expect.floatClose Accuracy.medium totalW 200.0 "total width equals container after shrink"
          } ]
