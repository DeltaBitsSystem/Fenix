module Fenix.Dsl.Tests.ToLayoutTests

open Expecto
open Fenix.Core
open Fenix.Render
open Fenix.Layout
open Fenix.Dsl
open Fenix.Dsl.Leaves
open Fenix.Dsl.Props
open Fenix.Dsl.ToLayout

let tests =
    testList
        "ToLayout"
        [ test "a fill sibling in a column takes the leftover space without squeezing content-sized rows" {
              let measureText (txt: string) (ts: TextStyle) =
                  { Width = float32 txt.Length * 7f
                    Height = ts.Size * 1.25f
                    Baseline = ts.Size }

              let style size = { TextStyle.Default with Size = size }

              let header =
                  vstack
                      [ gap 10f ]
                      [ text "TITLE" [ textStyle (style 30f) ]
                        vstack [ width 46f; height 3f ] []
                        text "subtitle" [ textStyle (style 13f) ] ]

              let root =
                  vstack
                      [ widthFill; heightFill; padding 34f; gap 20f ]
                      [ header
                        vstack [ widthFill; heightFill ] []
                        text "footer" [ textStyle (style 11f) ] ]

              let result =
                  toLayoutNode measureText root
                  |> LayoutCompute.compute { Width = 1280f; Height = 720f }

              let headerRect = result.Children.[0].Rect
              let bar = result.Children.[0].Children.[1].Rect
              let spacer = result.Children.[1].Rect
              let footer = result.Children.[2].Rect

              Expect.floatClose
                  Accuracy.medium
                  (float headerRect.Height)
                  (37.5 + 10.0 + 3.0 + 10.0 + 16.25)
                  "the header keeps its content height"

              Expect.equal bar.Height 3f "the explicit bar keeps its height"

              Expect.floatClose
                  Accuracy.medium
                  (float (spacer.Y + spacer.Height + 20f))
                  (float footer.Y)
                  "the spacer ends where the footer starts"

              Expect.floatClose
                  Accuracy.medium
                  (float (footer.Y + footer.Height))
                  (720.0 - 34.0)
                  "the footer sits at the bottom"
          }
          test "wrapped text in a grow child measures at its final width" {
              let measureText (txt: string) (ts: TextStyle) =
                  { Width = float32 txt.Length * 8f
                    Height = ts.Size * 1.2f
                    Baseline = ts.Size }

              let panel () =
                  vstack
                      [ direction Direction.Column; basis (Dim.Px 0f); grow 1f; shrink 0f ]
                      [ text (String.replicate 20 "word ") [ textStyle TextStyle.Default; textWrap true; shrink 0f ] ]

              let root =
                  hstack [ direction Direction.Row; width 400f; height 300f ] [ panel (); panel () ]

              let result =
                  toLayoutNode measureText root
                  |> LayoutCompute.compute { Width = 400f; Height = 300f }

              let label = result.Children.[1].Children.[0]
              Expect.isLessThanOrEqual label.Rect.Width 200f "The grow share constrains the wrap width"
              Expect.isGreaterThan label.Rect.Height 20f "Wrapped lines contribute their full height"
          }
          test "text padding adds to the measured size" {
              let measureText (txt: string) (ts: TextStyle) =
                  { Width = float32 txt.Length * 8f
                    Height = 16f
                    Baseline = 12f }

              let plain =
                  toLayoutNode measureText (text "abcd" [ textStyle TextStyle.Default; padding 4f ])

              Expect.equal plain.Layout.Width (Some(Dim.Px 40f)) "Content 32 plus 4 on each side"
              Expect.equal plain.Layout.Height (Some(Dim.Px 24f)) "Content 16 plus 4 on each side"

              let wrapped =
                  vstack
                      [ width 200f; height 200f; align Align.Start ]
                      [ text "abcd" [ textStyle TextStyle.Default; textWrap true; paddingTop 16f ] ]
                  |> toLayoutNode measureText
                  |> LayoutCompute.compute { Width = 200f; Height = 200f }

              Expect.equal wrapped.Children.[0].Rect.Height 32f "Wrapped text keeps its top padding"
          }
          test "simple box with fixed size" {
              let elem =
                  { Element.Default with
                      Style =
                          { LayoutProps.Default with
                              Width = Some(Dim.Px 100f)
                              Height = Some(Dim.Px 50f) } }

              let noMeasure (_: string) (_: TextStyle) =
                  { Width = 0f
                    Height = 0f
                    Baseline = 0f }

              let result = toLayoutNode noMeasure elem
              Expect.equal result.Layout.Width (Some(Dim.Px 100f)) "Width should be 100px"
              Expect.equal result.Layout.Height (Some(Dim.Px 50f)) "Height should be 50px"
              Expect.equal result.Children.Length 0 "No children"
          }
          test "text element measures" {
              let measureText (txt: string) (ts: TextStyle) =
                  { Width = float32 (txt.Length) * ts.Size * 0.6f
                    Height = ts.Size * 1.2f
                    Baseline = ts.Size * 0.8f }

              let ts: TextStyle =
                  { FontFamily = "Arial"
                    Size = 16f
                    Color = Color.rgb 0uy 0uy 0uy
                    Bold = false
                    Italic = false }

              let elem =
                  { Element.Default with
                      Kind = Text
                      Text = Some "Hi"
                      TextStyle = Some ts }

              let result = toLayoutNode measureText elem
              let expectedW = 2f * 16f * 0.6f
              let expectedH = 16f * 1.2f
              Expect.equal result.Layout.Width (Some(Dim.Px expectedW)) "Width should be measured"
              Expect.equal result.Layout.Height (Some(Dim.Px expectedH)) "Height should be measured"
          }
          test "container has children" {
              let measureText (_: string) (_: TextStyle) =
                  { Width = 10f
                    Height = 10f
                    Baseline = 8f }

              let child =
                  { Element.Default with
                      Kind = Text
                      Text = Some "x" }

              let parent =
                  { Element.Default with
                      Children = [ child ] }

              let result = toLayoutNode measureText parent
              Expect.equal result.Children.Length 1 "Should have 1 child"
          }
          test "text without explicit style measures with the theme style" {
              let measureText (txt: string) (ts: TextStyle) =
                  { Width = float32 (txt.Length) * ts.Size * 0.6f
                    Height = ts.Size * 1.2f
                    Baseline = ts.Size * 0.8f }

              let elem =
                  { Element.Default with
                      Kind = Text
                      Text = Some "Hi"
                      Theme = Some Theme.Default }

              let result = toLayoutNode measureText elem
              Expect.equal result.Layout.Width (Some(Dim.Px(2f * 16f * 0.6f))) "Theme size drives the width"
              Expect.equal result.Layout.Height (Some(Dim.Px(16f * 1.2f))) "Theme size drives the height"
          }
          test "declared width wraps text through measure content" {
              let measureText (txt: string) (ts: TextStyle) =
                  { Width = float32 (txt.Length) * ts.Size * 0.6f
                    Height = ts.Size * 1.2f
                    Baseline = ts.Size * 0.8f }

              let ts: TextStyle =
                  { FontFamily = "Arial"
                    Size = 16f
                    Color = Color.Black
                    Bold = false
                    Italic = false }

              let elem =
                  { Element.Default with
                      Kind = Text
                      Text = Some "hello world"
                      TextStyle = Some ts
                      Extra = Map.ofList [ ElementKeys.TextWrap, box true ]
                      Style =
                          { LayoutProps.Default with
                              Width = Some(Dim.Px 60f) } }

              let node = toLayoutNode measureText elem

              let content =
                  node.MeasureContent
                  |> Option.defaultWith (fun () -> failtest "expected measure content")

              let size =
                  content
                      { MinWidth = 0f
                        MaxWidth = 60f
                        MinHeight = 0f
                        MaxHeight = 100f }

              Expect.equal size.Width (5f * 16f * 0.6f) "Widest wrapped line is hello"
              Expect.equal size.Height (2f * 16f * 1.2f) "Two wrapped lines"
          }
          test "button without explicit textStyle measures intrinsic width and min height from theme" {
              let measureText (txt: string) (ts: TextStyle) =
                  { Width = float32 txt.Length * ts.Size * 0.6f
                    Height = ts.Size * 1.2f
                    Baseline = ts.Size * 0.8f }

              let btn = button "OK" []
              let node = toLayoutNode measureText btn

              match node.Layout.Width, node.Layout.Height with
              | Some(Dim.Px width), Some(Dim.Px height) ->
                  Expect.isGreaterThan width 0f "Button measures intrinsic width from theme text style"

                  Expect.isGreaterThanOrEqual
                      height
                      Theme.Default.Buttons.Secondary.MinHeight
                      "Button honors theme minimum height"
              | other -> failtestf "Expected Px dimensions for button, got %A" other
          } ]
