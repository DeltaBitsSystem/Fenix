module Fenix.Controls.Tests.ListViewTests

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
        "ListView"
        [ test "ListView.create returns Element with Kind = ListView" {
              let elem = ListView.create theme [ "A"; "B"; "C" ] 0 [] ignore
              Expect.equal elem.Kind ListView "Kind should be ListView"
          }

          test "ListView.create stores selectedIndex in Extra" {
              let elem = ListView.create theme [ "X"; "Y" ] 1 [] ignore

              let stored =
                  elem.Extra.TryFind("controls.selectedIndex") |> Option.map (fun v -> v :?> int)

              Expect.equal stored (Some 1) "selectedIndex should be 1"
          }

          test "ListView.create with empty items" {
              let elem = ListView.create theme [] 0 [] ignore
              Expect.equal elem.Kind ListView "Kind should be ListView"
          }

          test "ListView.create applies props" {
              let elem = ListView.create theme [ "A" ] 0 [ width 200f ] ignore
              Expect.equal elem.Style.Width (Some(Dim.Px 200f)) "Width prop should be applied"
          }

          test "ListView.create sets Theme" {
              let elem = ListView.create theme [ "A" ] 0 [] ignore
              Expect.isSome elem.Theme "Theme should be set"
          }

          test "ListView.create sets Key" {
              let elem = ListView.create theme [] 0 [] ignore
              Expect.equal elem.Key (Some "listview") "Key should be listview"
          } ]
