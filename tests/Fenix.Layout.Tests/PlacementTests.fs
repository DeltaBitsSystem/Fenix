module Fenix.Layout.Tests.PlacementTests

open Expecto
open Fenix.Core
open Fenix.Layout
open Fenix.Layout.Combinators

let private leaf w h = elem "" [||] |> width w |> height h

let private compute w h node =
    LayoutCompute.compute { Width = w; Height = h } node

let private close (actual: float32) (expected: float32) (message: string) =
    Expect.floatClose Accuracy.medium (float actual) (float expected) message

let private expectRect (rect: Rect) x y w h (name: string) =
    close rect.X x $"{name} x"
    close rect.Y y $"{name} y"
    close rect.Width w $"{name} width"
    close rect.Height h $"{name} height"

let private at left top anchor =
    { Placement.Default with
        Left = Some left
        Top = Some top
        Anchor = anchor }

/// Wraps text of `characters` glyphs, each 10 px wide, in lines 20 px tall.
let private wrappingText (characters: int) =
    elem "" [||]
    |> measured (fun c ->
        let perLine =
            if System.Single.IsFinite c.MaxWidth then
                max 1 (int (c.MaxWidth / 10f))
            else
                characters

        let lines = (characters + perLine - 1) / perLine

        { Width = float32 (min characters perLine) * 10f
          Height = float32 lines * 20f })

let absoluteTests =
    testList
        "Absolute"
        [ test "A percentage offset with a top-centre anchor places a node by its own size" {
              // The team sheet case: a 96x100 node at 50% across and 90% down a 400x500 pitch.
              let root =
                  overlay
                      [| leaf (Px 96f) (Px 100f)
                         |> absolute (at (Percent 50f) (Percent 90f) (Some { X = 0.5f; Y = 0f })) |]
                  |> width (Px 400f)
                  |> height (Px 500f)

              let result = compute 400f 500f root
              expectRect result.Children[0].Rect 152f 450f 96f 100f "node"
          }

          test "Clamping keeps a node that would pass the bottom inside the box" {
              let placement =
                  { at (Percent 50f) (Percent 90f) (Some { X = 0.5f; Y = 0f }) with
                      ClampInside = true }

              let root =
                  overlay [| leaf (Px 96f) (Px 100f) |> absolute placement |]
                  |> width (Px 400f)
                  |> height (Px 500f)

              let result = compute 400f 500f root
              expectRect result.Children[0].Rect 152f 400f 96f 100f "node"
          }

          test "Right and bottom pin the far edges, measured inside the padding" {
              let placement =
                  { Placement.Default with
                      Right = Some(Px 10f)
                      Bottom = Some(Px 20f) }

              let root =
                  overlay [| leaf (Px 50f) (Px 30f) |> absolute placement |]
                  |> width (Px 300f)
                  |> height (Px 200f)
                  |> padding 5f

              let result = compute 300f 200f root
              expectRect result.Children[0].Rect 235f 145f 50f 30f "badge"
          }

          test "Left and right together stretch the child between them" {
              let placement =
                  { Placement.Default with
                      Left = Some(Px 20f)
                      Right = Some(Percent 10f)
                      Top = Some(Px 0f) }

              let root =
                  overlay [| leaf Auto (Px 30f) |> absolute placement |]
                  |> width (Px 300f)
                  |> height (Px 100f)

              let result = compute 300f 100f root
              expectRect result.Children[0].Rect 20f 0f 250f 30f "bar"
          }

          test "An absolute child takes no space from its flow siblings" {
              let root =
                  col
                      10f
                      [| leaf Fill (Px 40f)
                         leaf (Px 20f) (Px 20f) |> absolute (at (Px 0f) (Px 0f) None)
                         leaf Fill (Px 40f) |]
                  |> width (Px 200f)
                  |> height (Px 200f)

              let result = compute 200f 200f root
              close result.Children[2].Rect.Y 50f "second flow child follows the first"
              expectRect result.Children[1].Rect 0f 0f 20f 20f "absolute child"
          }

          test "Grow spacers around a fixed node in an overlay end at the overlay's bottom" {
              // Regression for the field note: the node at y = 1 must sit flush with the bottom.
              let column y =
                  col
                      0f
                      [| leaf Auto Auto |> grow y
                         leaf (Px 96f) (Px 100f)
                         leaf Auto Auto |> grow (1f - y) |]
                  |> fill

              let root =
                  overlay [| column 1f; column 0f |]
                  |> width (Px 400f)
                  |> height (Px 500f)
                  |> padding 14f

              let result = compute 400f 500f root
              close result.Children[0].Children[1].Rect.Bottom 486f "bottom node"
              close result.Children[1].Children[1].Rect.Y 14f "top node"
          } ]

let relativeTests =
    testList
        "Relative sizes"
        [ test "Percent widths are shares of the parent's content box" {
              let root =
                  row 0f [| leaf (Percent 25f) (Px 10f); leaf (Percent 50f) (Percent 50f) |]
                  |> width (Px 400f)
                  |> height (Px 100f)
                  |> padding 0f

              let result = compute 400f 100f root
              close result.Children[0].Rect.Width 100f "quarter"
              close result.Children[1].Rect.Width 200f "half"
              close result.Children[1].Rect.Height 50f "half height"
          }

          test "A percentage of an unbounded axis falls back to the content size" {
              let root =
                  col 0f [| leaf Fill (Percent 50f) |]
                  |> width (Px 100f)
                  |> height (Px 300f)
                  |> scrollable

              let result = compute 100f 300f root
              close result.Children[0].Rect.Height 150f "share of the viewport, not of infinity"
          }

          test "Aspect ratio derives the open axis from the declared one" {
              let root =
                  col 0f [| leaf (Px 200f) Auto |> aspectRatio 2f |> alignStart |]
                  |> width (Px 400f)
                  |> height (Px 400f)

              let result = compute 400f 400f root
              expectRect result.Children[0].Rect 0f 0f 200f 100f "card"
          }

          test "Aspect ratio with no size fits the largest box of that shape" {
              // A pitch of 400:500 in a 600x400 area is limited by the height.
              let root =
                  overlay [| elem "" [||] |> aspectRatio 0.8f |]
                  |> width (Px 600f)
                  |> height (Px 400f)

              let result = compute 600f 400f root
              close result.Children[0].Rect.Width 320f "width"
              close result.Children[0].Rect.Height 400f "height"
          } ]

let gridTests =
    // Cells report a content size but declare none, so they stretch to their track.
    let content w h =
        elem "" [||] |> measured (fun _ -> { Width = w; Height = h })

    let cell w = content w 20f

    testList
        "Grid"
        [ test "Fixed, flexible and auto tracks share the width" {
              let root =
                  grid
                      [ Px 40f; Fr 1f; Auto; Px 80f ]
                      10f
                      [| cell 10f
                         cell 10f
                         cell 55f
                         cell 10f
                         cell 10f
                         cell 10f
                         cell 70f
                         cell 10f |]
                  |> width (Px 400f)

              let result = compute 400f 300f root
              let widths = result.Children[0..3] |> Array.map _.Rect.Width
              // 400 - 40 - 70 (widest auto cell) - 80 - 3 gaps of 10 = 180 for the Fr track.
              Expect.sequenceEqual widths [| 40f; 180f; 70f; 80f |] "track widths"
              close result.Children[2].Rect.X 240f "auto column start"
              close result.Children[4].Rect.Y 30f "second row starts after row gap"
          }

          test "A wider grid gives the extra width to the flexible tracks only" {
              let make () =
                  grid [ Px 40f; Fr 1f; Fr 3f ] 0f [| cell 10f; cell 10f; cell 10f |]

              let narrow = compute 240f 100f (make () |> width (Px 240f))
              let wide = compute 440f 100f (make () |> width (Px 440f))
              close narrow.Children[1].Rect.Width 50f "narrow Fr 1"
              close wide.Children[1].Rect.Width 100f "wide Fr 1"
              close wide.Children[2].Rect.Width 300f "wide Fr 3"
          }

          test "A span covers its columns and the gap between them, and the next child wraps" {
              let root =
                  grid [ Fr 1f; Fr 1f; Fr 1f ] 10f [| cell 10f |> gridSpan 2; cell 10f; cell 10f |> gridSpan 3 |]
                  |> width (Px 320f)

              let result = compute 320f 100f root
              close result.Children[0].Rect.Width 210f "two columns and one gap"
              close result.Children[1].Rect.X 220f "third column"
              close result.Children[2].Rect.Y 30f "full-width row below"
              close result.Children[2].Rect.Width 320f "full width"
          }

          test "Each row is as tall as its tallest cell" {
              let root =
                  grid [ Fr 1f; Fr 1f ] 0f [| content 10f 20f; content 10f 45f; content 10f 10f |]
                  |> width (Px 200f)

              let result = compute 200f 300f root
              close result.Children[0].Rect.Height 45f "stretched to the row"
              close result.Children[2].Rect.Y 45f "second row"
              close result.Children[2].Rect.Bottom 55f "grid content ends after both rows"
          }

          test "An auto grid fits as many equal columns as the width allows" {
              let at width' =
                  let root = autoGrid 100f 10f (Array.init 5 (fun _ -> cell 10f)) |> width (Px width')

                  (compute width' 300f root).Children |> Array.map _.Rect

              let wide = at 340f
              close wide[0].Width (320f / 3f) "three columns share the width"
              close wide[2].Right 340f "the last column reaches the edge"
              close wide[3].X 0f "the fourth child starts the second row"
              close wide[3].Y 30f "below the first row"

              let narrow = at 90f
              close narrow[0].Width 90f "one column when not even one fits"
              close narrow[4].Y 120f "every child on its own row"
          }

          test "An auto grid with few children stretches them instead of leaving empty columns" {
              let root = autoGrid 100f 10f [| cell 10f; cell 10f |] |> width (Px 810f)
              let result = compute 810f 300f root
              close result.Children[0].Rect.Width 400f "half each"
              close result.Children[1].Rect.Right 810f "no empty track"
          } ]

let flexTests =
    testList
        "Flex bounds"
        [ test "A growing scroll list takes only the space the fixed chrome leaves" {
              let list = col 0f [| leaf Fill (Px 1000f) |] |> grow 1f |> scrollable

              let root =
                  col 0f [| leaf Fill (Px 50f); leaf Fill (Px 40f); list |]
                  |> width (Px 200f)
                  |> height (Px 300f)

              let result = compute 200f 300f root
              close result.Children[0].Rect.Height 50f "strip keeps its height"
              close result.Children[1].Rect.Height 40f "actions keep their height"
              close result.Children[2].Rect.Height 210f "list takes the rest"
          }

          test "Fill inside a scroll column means the viewport, not infinity" {
              let root =
                  col 0f [| leaf Fill Fill; leaf Fill (Px 30f) |]
                  |> width (Px 100f)
                  |> height (Px 250f)
                  |> scrollable

              let result = compute 100f 250f root
              close result.Children[0].Rect.Height 250f "viewport height"
              close result.Children[1].Rect.Y 250f "next child after it"
          }

          test "A fill bar in a row inside a scroll column takes the row's height" {
              let card = row 0f [| leaf (Px 3f) Fill; leaf Fill (Px 80f) |]

              let root = col 0f [| card |] |> width (Px 200f) |> height (Px 300f) |> scrollable

              let result = compute 200f 300f root
              close result.Children[0].Rect.Height 80f "row stays its content height"
              close result.Children[0].Children[0].Rect.Height 80f "bar fills the row"
          }

          test "Fill across honours a maximum and centres the capped child" {
              let root =
                  col 0f [| leaf Fill (Px 20f) |> maxWidth 600f |> alignCenter |]
                  |> width (Px 1000f)
                  |> height (Px 100f)

              let result = compute 1000f 100f root
              expectRect result.Children[0].Rect 200f 0f 600f 20f "capped column"
          }

          test "Wrapped text beside a fixed icon wraps at the width the row leaves it" {
              let root =
                  row 0f [| leaf (Px 40f) (Px 20f) |> shrink 0f; wrappingText 55 |> alignStart |]
                  |> width (Px 300f)

              let result = compute 300f 400f root
              // 260 px fit 26 glyphs a line, so 55 glyphs take three lines; measured at the
              // row's full 300 px they would take two and the third line would be cut off.
              close result.Children[1].Rect.Width 260f "text width"
              close result.Children[1].Rect.Height 60f "three lines"
          } ]

let tests =
    testList "Placement" [ absoluteTests; relativeTests; gridTests; flexTests ]
