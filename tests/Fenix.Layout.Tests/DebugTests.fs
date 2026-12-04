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

          test "children of a centered column wrap within the available width" {
              let wrappingText =
                  node
                      LayoutProps.Default
                      [||]
                      (Some(fun constraint' ->
                          let width = min 300f constraint'.MaxWidth
                          let lines = ceil (300f / width)

                          { Width = width; Height = 20f * lines }))

              for alignment in [ Align.Center; Align.Start; Align.End; Align.Stretch ] do
                  let column =
                      node
                          { LayoutProps.Default with
                              Direction = Direction.Column
                              Align = alignment
                              Width = Some(Dim.Px 100f)
                              Height = Some(Dim.Px 400f) }
                          [| wrappingText; makeChild 100f 10f |]
                          None

                  let result = LayoutCompute.compute { Width = 100f; Height = 400f } column
                  let text = result.Children.[0].Rect
                  let next = result.Children.[1].Rect

                  Expect.floatClose
                      Accuracy.medium
                      (float text.Height)
                      60.0
                      (sprintf "%A: three wrapped lines" alignment)

                  Expect.isTrue (next.Y >= text.Y + text.Height) (sprintf "%A: the next child starts below" alignment)
          }

          test "a fixed basis pane measures its content at the basis width" {
              let wrappingText () =
                  node
                      LayoutProps.Default
                      [||]
                      (Some(fun constraint' ->
                          let width = min 600f constraint'.MaxWidth
                          let lines = ceil (600f / width)

                          { Width = width; Height = 20f * lines }))

              let pane basis grow =
                  node
                      { LayoutProps.Default with
                          Direction = Direction.Column
                          Basis = Some(Dim.Px basis)
                          Grow = grow
                          Shrink = 0f }
                      [| wrappingText (); makeChild 10f 10f |]
                      None

              let row =
                  node
                      { LayoutProps.Default with
                          Direction = Direction.Row
                          Width = Some(Dim.Px 1000f)
                          Height = Some(Dim.Px 400f) }
                      [| pane 200f 0f; pane 0f 1f |]
                      None

              let result = LayoutCompute.compute { Width = 1000f; Height = 400f } row
              let docked = result.Children.[0]
              let flexible = result.Children.[1]
              Expect.floatClose Accuracy.medium (float docked.Rect.Width) 200.0 "Docked width"
              Expect.floatClose Accuracy.medium (float docked.Children.[0].Rect.Height) 60.0 "Wraps at 200"
              Expect.isTrue (docked.Children.[1].Rect.Y >= 60f) "Next child below the wrapped text"

              Expect.floatClose
                  Accuracy.medium
                  (float flexible.Children.[0].Rect.Height)
                  20.0
                  "The rest fits 600 on one line"

              Expect.isTrue (flexible.Children.[0].Rect.Width <= 800f) "Measured within the remaining width"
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
