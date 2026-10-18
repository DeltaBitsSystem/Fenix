module Fenix.Layout.Tests.DebugTests

open Expecto
open Fenix.Core
open Fenix.Layout

let private node layout children measureContent =
    { Layout = layout
      Children = children
      MeasureContent = measureContent
      TextBlockData = None
      Parent = None
      CachedConstraint = None
      CachedMeasure = None
      CachedArrange = None
      IsMeasureValid = true
      IsArrangeValid = true }

let private makeChild w h =
    node
        { LayoutProps.Default with
            Width = Some(Dim.Px w)
            Height = Some(Dim.Px h) }
        [||]
        None

let private makeMeasuredChild w h margin =
    node
        { LayoutProps.Default with
            Margin = margin }
        [||]
        (Some(fun _ -> { Width = w; Height = h }))

let tests =
    testList
        "LayoutDiagnostics"
        [ test "Padding offsets child within content area" {
              let containerLayout =
                  { LayoutProps.Default with
                      Direction = Direction.Row
                      Width = Some(Dim.Px 200f)
                      Height = Some(Dim.Px 100f)
                      Padding = Edges.Uniform 20f }

              let container = node containerLayout [| makeChild 50f 50f |] None
              let result = LayoutCompute.compute { Width = 200f; Height = 100f } container
              let c = result.Children.[0]
              Expect.floatClose Accuracy.medium (float c.Rect.X) 20.0 "padding-left offsets X"
              Expect.floatClose Accuracy.medium (float c.Rect.Y) 20.0 "padding-top offsets Y"
              Expect.floatClose Accuracy.medium (float c.Rect.Width) 50.0 "child width"
              Expect.floatClose Accuracy.medium (float c.Rect.Height) 50.0 "child height"
          }

          test "Margins offset measured children" {
              let containerLayout =
                  { LayoutProps.Default with
                      Direction = Direction.Row
                      Width = Some(Dim.Px 300f)
                      Height = Some(Dim.Px 100f) }

              let container =
                  node
                      containerLayout
                      [| makeMeasuredChild 50f 50f (Edges.Uniform 10f)
                         makeMeasuredChild 50f 50f (Edges.Uniform 10f) |]
                      None

              let result = LayoutCompute.compute { Width = 300f; Height = 100f } container
              let c0 = result.Children.[0]
              let c1 = result.Children.[1]
              Expect.floatClose Accuracy.medium (float c0.Rect.X) 10.0 "first margin-left"
              Expect.floatClose Accuracy.medium (float c0.Rect.Width) 50.0 "first content width"
              Expect.floatClose Accuracy.medium (float c1.Rect.X) 80.0 "second margin-left"
              Expect.floatClose Accuracy.medium (float c1.Rect.Width) 50.0 "second content width"
          }

          test "Visible overflow children shrink to available row space" {
              let containerLayout =
                  { LayoutProps.Default with
                      Direction = Direction.Row
                      Overflow = Overflow.Visible
                      Width = Some(Dim.Px 100f)
                      Height = Some(Dim.Px 50f) }

              let container = node containerLayout [| makeChild 80f 40f; makeChild 80f 40f |] None
              let result = LayoutCompute.compute { Width = 100f; Height = 100f } container
              Expect.equal result.Children.Length 2 "both children remain present"
              Expect.floatClose Accuracy.medium (float result.Children.[0].Rect.Width) 50.0 "first child shrinks"
              Expect.floatClose Accuracy.medium (float result.Children.[1].Rect.Width) 50.0 "second child shrinks"
          }

          test "Intrinsic measurement fills an auto cross axis" {
              let containerLayout =
                  { LayoutProps.Default with
                      Direction = Direction.Row
                      Width = Some(Dim.Px 200f)
                      Height = Some(Dim.Px 100f) }

              let child =
                  node LayoutProps.Default [||] (Some(fun _ -> { Width = 50f; Height = 25f }))

              let container = node containerLayout [| child |] None
              let result = LayoutCompute.compute { Width = 200f; Height = 100f } container
              let c = result.Children.[0]
              Expect.floatClose Accuracy.medium (float c.Rect.Width) 50.0 "intrinsic width"
              Expect.floatClose Accuracy.medium (float c.Rect.Height) 100.0 "stretch fills cross axis"
          }

          test "MinHeight enforces a measured minimum in a row" {
              let childLayout =
                  { LayoutProps.Default with
                      MinHeight = Some 80f }

              let containerLayout =
                  { LayoutProps.Default with
                      Direction = Direction.Row
                      Width = Some(Dim.Px 300f)
                      Height = Some(Dim.Px 200f) }

              let child = node childLayout [||] (Some(fun _ -> { Width = 50f; Height = 50f }))
              let container = node containerLayout [| child |] None
              let result = LayoutCompute.compute { Width = 300f; Height = 200f } container
              let c = result.Children.[0]
              Expect.isTrue (c.Rect.Height >= 80f) "minimum height is respected"
          }

          test "Wrap places overflowing children on the next line" {
              let containerLayout =
                  { LayoutProps.Default with
                      Direction = Direction.Row
                      Wrap = Wrap.Wrap
                      Width = Some(Dim.Px 200f)
                      Height = Some(Dim.Px 200f) }

              let container =
                  node containerLayout [| makeChild 80f 40f; makeChild 80f 40f; makeChild 80f 40f |] None

              let result = LayoutCompute.compute { Width = 200f; Height = 200f } container
              Expect.floatClose Accuracy.medium (float result.Children.[0].Rect.Y) 0.0 "first child line"
              Expect.floatClose Accuracy.medium (float result.Children.[1].Rect.Y) 0.0 "second child first line"
              Expect.floatClose Accuracy.medium (float result.Children.[2].Rect.Y) 40.0 "third child wraps"
          } ]
