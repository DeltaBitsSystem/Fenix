module Fenix.Controls.Tests.CheckboxTests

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
        "Checkbox"
        [ test "Checkbox.create returns Element with Kind = Checkbox" {
              let mutable changed = false
              let elem = Checkbox.create theme false "Accept" [] (fun v -> changed <- v)
              Expect.equal elem.Kind Checkbox "Kind should be Checkbox"
              Expect.equal elem.Text (Some "Accept") "Text should be Accept"
          }

          test "Checkbox.create stores isChecked in Extra" {
              let elem = Checkbox.create theme true "Checked" [] ignore

              let stored =
                  elem.Extra.TryFind("controls.isChecked") |> Option.map (fun v -> v :?> bool)

              Expect.equal stored (Some true) "isChecked should be true"
          }

          test "Checkbox.create applies props" {
              let elem = Checkbox.create theme false "Label" [ width 200f ] ignore
              Expect.equal elem.Style.Width (Some(Dim.Px 200f)) "Width prop should be applied"
          }

          test "Checkbox.create wires OnClick" {
              let mutable called = false
              let elem = Checkbox.create theme false "Test" [] (fun _ -> called <- true)
              elem.OnClick.Value()
              Expect.isTrue called "OnClick should trigger onChanged"
          }

          test "Checkbox.create default unchecked" {
              let elem = Checkbox.create theme false "Default" [] ignore

              let stored =
                  elem.Extra.TryFind("controls.isChecked") |> Option.map (fun v -> v :?> bool)

              Expect.equal stored (Some false) "isChecked should be false"
          }

          test "Checkbox.create sets Theme" {
              let elem = Checkbox.create theme false "Themed" [] ignore
              Expect.isSome elem.Theme "Theme should be set"
          }

          test "Checkbox.create sets Key" {
              let elem = Checkbox.create theme false "MyCb" [] ignore
              Expect.equal elem.Key (Some "cb.MyCb") "Key should be cb.MyCb"
          } ]
