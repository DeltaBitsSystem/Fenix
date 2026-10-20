module Fenix.Layout.Tests.TypesTests

open Expecto
open Fenix.Core

let tests =
    testList
        "Types"
        [ test "Dim.Px stores pixel value" {
              let d = Dim.Px 100f

              match d with
              | Dim.Px v -> Expect.floatClose Accuracy.medium (float v) 100.0 "Px value"
              | _ -> failwith "Should be Px"
          }

          test "Dim.Fr stores fraction value" {
              let d = Dim.Fr 1f

              match d with
              | Dim.Fr v -> Expect.floatClose Accuracy.medium (float v) 1.0 "Fr value"
              | _ -> failwith "Should be Fr"
          }

          test "Dim.Auto represents auto sizing" {
              let d = Dim.Auto

              match d with
              | Dim.Auto -> ()
              | _ -> failwith "Should be Auto"
          }

          test "Dim.Fill represents fill parent" {
              let d = Dim.Fill

              match d with
              | Dim.Fill -> ()
              | _ -> failwith "Should be Fill"
          }

          test "LayoutProps.Default has correct values" {
              let d = LayoutProps.Default
              Expect.isNone d.Width "Width should be None"
              Expect.isNone d.Height "Height should be None"
              Expect.floatClose Accuracy.medium (float d.Grow) 0.0 "Grow should be 0"
              Expect.floatClose Accuracy.medium (float d.Shrink) 1.0 "Shrink should be 1"
              Expect.equal d.Justify Justify.Start "Justify should be Start"
              Expect.equal d.Align Align.Stretch "Align should be Stretch"
              Expect.equal d.Wrap Wrap.NoWrap "Wrap should be NoWrap"
              Expect.floatClose Accuracy.medium (float d.Gap) 0.0 "Gap should be 0"
              Expect.equal d.Overflow Overflow.Visible "Overflow should be Visible"
          }

          test "Edges.Uniform creates equal values" {
              let e = Edges.Uniform 10f
              Expect.floatClose Accuracy.medium (float e.Left) 10.0 "Left"
              Expect.floatClose Accuracy.medium (float e.Top) 10.0 "Top"
              Expect.floatClose Accuracy.medium (float e.Right) 10.0 "Right"
              Expect.floatClose Accuracy.medium (float e.Bottom) 10.0 "Bottom"
          }

          test "Edges.Zero has all zeros" {
              let e = Edges.Zero
              Expect.floatClose Accuracy.medium (float e.Left) 0.0 "Left"
              Expect.floatClose Accuracy.medium (float e.Top) 0.0 "Top"
              Expect.floatClose Accuracy.medium (float e.Right) 0.0 "Right"
              Expect.floatClose Accuracy.medium (float e.Bottom) 0.0 "Bottom"
          }

          test "Color.rgb creates correct color" {
              let c = Color.rgb 255uy 128uy 0uy
              Expect.equal c.R 255uy "R"
              Expect.equal c.G 128uy "G"
              Expect.equal c.B 0uy "B"
              Expect.equal c.A 255uy "A"
          }

          test "Color White and Black" {
              Expect.equal Color.White.R 255uy "White R"
              Expect.equal Color.Black.R 0uy "Black R"
          }

          test "LayoutNode can be created with defaults" {
              let node =
                  { Layout = LayoutProps.Default
                    Children = [||]
                    MeasureContent = None
                    TextBlockData = None
                    Parent = None
                    CachedConstraint = None
                    CachedMeasure = None
                    CachedArrange = None
                    IsMeasureValid = true
                    IsArrangeValid = true }

              Expect.equal node.Layout.Direction Direction.Row "Default direction"
              Expect.equal node.Children.Length 0 "No children"
          }

          test "TextStyle.Default has correct values" {
              let ts = TextStyle.Default
              Expect.equal ts.FontFamily "Arial" "FontFamily"
              Expect.floatClose Accuracy.medium (float ts.Size) 16.0 "Size"
              Expect.equal ts.Bold false "Bold"
          }

          test "StrokeStyle has width and color" {
              let ss = { Width = 2f; Color = Color.Black }
              Expect.floatClose Accuracy.medium (float ss.Width) 2.0 "Width"
              Expect.equal ss.Color Color.Black "Color"
          }

          test "FillStyle has color" {
              let fs = { Color = Color.White }
              Expect.equal fs.Color Color.White "Color"
          }

          test "Shadow.Drop creates drop shadow" {
              let s = Shadow.Drop(1f, 2f, 3f, Color.Black)
              Expect.floatClose Accuracy.medium (float s.OffsetX) 1.0 "OffsetX"
              Expect.floatClose Accuracy.medium (float s.OffsetY) 2.0 "OffsetY"
              Expect.floatClose Accuracy.medium (float s.Blur) 3.0 "Blur"
              Expect.floatClose Accuracy.medium (float s.Spread) 0.0 "Spread"
          }

          test "LinearGradient.Vertical creates gradient" {
              let g = LinearGradient.Vertical(Color.Black, Color.White)
              Expect.equal g.Stops.Length 2 "Two stops"
              Expect.floatClose Accuracy.medium (float g.Stops.[0].Offset) 0.0 "First offset"
              Expect.floatClose Accuracy.medium (float g.Stops.[1].Offset) 1.0 "Second offset"
          } ]
