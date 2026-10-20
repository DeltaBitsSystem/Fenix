module Fenix.Controls.Tests.RadioButtonTests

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
        "RadioButton"
        [ test "RadioButton.create returns Element with Kind = RadioButton" {
              let mutable changed = false
              let elem = RadioButton.create theme true "Option1" [] (fun v -> changed <- v)
              Expect.equal elem.Kind RadioButton "Kind should be RadioButton"
              Expect.equal elem.Text (Some "Option1") "Text should be Option1"
          }

          test "RadioButton.create stores isSelected in Extra" {
              let elem = RadioButton.create theme false "Opt" [] ignore

              let stored =
                  elem.Extra.TryFind("controls.isChecked") |> Option.map (fun v -> v :?> bool)

              Expect.equal stored (Some false) "isChecked should be false"
          }

          test "RadioButton.create applies props" {
              let elem = RadioButton.create theme false "R" [ height 40f ] ignore
              Expect.equal elem.Style.Height (Some(Dim.Px 40f)) "Height prop should be applied"
          }

          test "RadioButton.create wires OnClick" {
              let mutable called = false
              let elem = RadioButton.create theme false "Test" [] (fun _ -> called <- true)
              elem.OnClick.Value()
              Expect.isTrue called "OnClick should trigger onChanged"
          }

          test "RadioButton.create sets Theme" {
              let elem = RadioButton.create theme true "Themed" [] ignore
              Expect.isSome elem.Theme "Theme should be set"
          }

          test "RadioButton.create sets Key" {
              let elem = RadioButton.create theme false "MyRb" [] ignore
              Expect.equal elem.Key (Some "rb.MyRb") "Key should be rb.MyRb"
          } ]
