module Fenix.Controls.Tests.ComboBoxTests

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
        "ComboBox"
        [ test "ComboBox.create returns Element with Kind = ComboBox" {
              let elem = ComboBox.create theme [ "A"; "B"; "C" ] 0 [] ignore
              Expect.equal elem.Kind ComboBox "Kind should be ComboBox"
          }

          test "ComboBox.create stores selectedIndex in Extra" {
              let elem = ComboBox.create theme [ "X"; "Y" ] 1 [] ignore

              let stored =
                  elem.Extra.TryFind("controls.selectedIndex") |> Option.map (fun v -> v :?> int)

              Expect.equal stored (Some 1) "selectedIndex should be 1"
          }

          test "ComboBox.create stores isOpen in Extra" {
              let elem = ComboBox.create theme [ "A" ] 0 [] ignore

              let stored =
                  elem.Extra.TryFind("controls.isOpen") |> Option.map (fun v -> v :?> bool)

              Expect.equal stored (Some false) "isOpen should be false"
          }

          test "ComboBox.create applies props" {
              let elem = ComboBox.create theme [ "A" ] 0 [ width 150f ] ignore
              Expect.equal elem.Style.Width (Some(Dim.Px 150f)) "Width prop should be applied"
          }

          test "ComboBox.create sets Theme" {
              let elem = ComboBox.create theme [ "A" ] 0 [] ignore
              Expect.isSome elem.Theme "Theme should be set"
          }

          test "ComboBox.create sets Key" {
              let elem = ComboBox.create theme [ "A" ] 2 [] ignore
              Expect.equal elem.Key (Some "combo.2") "Key should contain selected index"
          } ]
