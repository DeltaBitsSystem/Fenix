module Fenix.Dsl.Tests.PropsTests

open Expecto
open Fenix.Core
open Fenix.Render
open Fenix.Layout
open Fenix.Dsl
open Fenix.Dsl.Props

let tests =
    testList
        "Props"
        [ test "gap modifies Gap" {
              let e = (gap 8f) Element.Default
              Expect.equal e.Style.Gap 8f "Gap should be 8"
              Expect.equal e.Style.Padding Edges.Zero "Padding unchanged"
          }
          test "padding modifies Padding" {
              let e = (padding 16f) Element.Default
              Expect.equal e.Style.Padding (Edges.Uniform 16f) "Padding should be 16"
          }
          test "onClick modifies OnClick" {
              let mutable called = false
              let e = (onClick (fun () -> called <- true)) Element.Default
              e.OnClick.Value()
              Expect.isTrue called "OnClick should be called"
          }
          test "shrink modifies Shrink" {
              Expect.equal Element.Default.Style.Shrink 1f "Default Shrink should be 1"
              let e0 = (shrink 0f) Element.Default
              Expect.equal e0.Style.Shrink 0f "Shrink should be 0"
              let e2 = (shrink 2f) Element.Default
              Expect.equal e2.Style.Shrink 2f "Shrink should be 2"
          }
          test "textStyle modifies TextStyle" {
              let ts: TextStyle =
                  { FontFamily = "Arial"
                    Size = 14f
                    Color = Color.rgb 0uy 0uy 0uy
                    Bold = false
                    Italic = false }

              let e = (textStyle ts) Element.Default
              Expect.equal e.TextStyle (Some ts) "TextStyle should be set"
          } ]
