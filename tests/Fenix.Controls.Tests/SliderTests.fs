module Fenix.Controls.Tests.SliderTests

open Expecto
open Fenix.Core
open Fenix.Render
open Fenix.Layout
open Fenix.Dsl
open Fenix.Dsl.Props
open Fenix.Controls

let theme = ExtendedTheme.Default

let tests =
    testList
        "Slider"
        [ test "Slider.create returns Element with Kind = Slider" {
              let elem = Slider.create theme 0.5f 0f 1f [] ignore
              Expect.equal elem.Kind Slider "Kind should be Slider"
          }

          test "Slider.create stores sliderValue in Extra" {
              let elem = Slider.create theme 0.75f 0f 1f [] ignore

              let stored =
                  elem.Extra.TryFind("controls.sliderValue")
                  |> Option.map (fun v -> v :?> float32)

              Expect.equal stored (Some 0.75f) "sliderValue should be 0.75"
          }

          test "Slider.create applies props" {
              let elem = Slider.create theme 0.5f 0f 1f [ width 300f ] ignore
              Expect.equal elem.Style.Width (Some(Dim.Px 300f)) "Width prop should be applied"
          }

          test "Slider.create sets Theme" {
              let elem = Slider.create theme 0.5f 0f 1f [] ignore
              Expect.isSome elem.Theme "Theme should be set"
          }

          test "Slider.create sets Key" {
              let elem = Slider.create theme 0.3f 0f 1f [] ignore
              Expect.equal elem.Key (Some "slider.0.3") "Key should contain value"
          } ]
