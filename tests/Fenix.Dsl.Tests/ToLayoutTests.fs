module Fenix.Dsl.Tests.ToLayoutTests

open Expecto
open Fenix.Core
open Fenix.Render
open Fenix.Layout
open Fenix.Dsl
open Fenix.Dsl.ToLayout

let tests =
    testList
        "ToLayout"
        [ test "simple box with fixed size" {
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
          } ]
