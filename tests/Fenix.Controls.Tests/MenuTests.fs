module Fenix.Controls.Tests.MenuTests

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
        "Menu"
        [ test "Menu.menuItem returns Element with Kind = MenuItem" {
              let elem = Menu.menuItem theme "File" [] ignore
              Expect.equal elem.Kind MenuItem "Kind should be MenuItem"
              Expect.equal elem.Text (Some "File") "Text should be File"
          }

          test "Menu.menuItem sets Theme" {
              let elem = Menu.menuItem theme "Edit" [] ignore
              Expect.isSome elem.Theme "Theme should be set"
          }

          test "Menu.menuItem sets OnClick" {
              let mutable called = false
              let elem = Menu.menuItem theme "Action" [] (fun () -> called <- true)
              elem.OnClick.Value()
              Expect.isTrue called "OnClick should be wired"
          }

          test "Menu.menuBar returns Element with Kind = MenuBar" {
              let items = [ Menu.menuItem theme "A" [] ignore ]
              let elem = Menu.menuBar theme items []
              Expect.equal elem.Kind MenuBar "Kind should be MenuBar"
              Expect.hasLength elem.Children 1 "Should have 1 child"
          }

          test "Menu.menuBar applies props" {
              let items = [ Menu.menuItem theme "A" [] ignore ]
              let elem = Menu.menuBar theme items [ width 800f ]
              Expect.equal elem.Style.Width (Some(Dim.Px 800f)) "Width prop should be applied"
          }

          test "Menu.menuBar sets Theme" {
              let items = [ Menu.menuItem theme "A" [] ignore ]
              let elem = Menu.menuBar theme items []
              Expect.isSome elem.Theme "Theme should be set"
          }

          test "Menu.menuDropdown returns Element with Kind = MenuBar" {
              let items = [ Menu.menuItem theme "Item1" [] ignore ]
              let elem = Menu.menuDropdown theme items []
              Expect.equal elem.Kind MenuBar "Kind should be MenuBar"
          }

          test "Menu.menuDropdown applies props" {
              let items = [ Menu.menuItem theme "A" [] ignore ]
              let elem = Menu.menuDropdown theme items [ gap 4f ]
              Expect.equal elem.Style.Gap 4f "Gap prop should be applied"
          } ]
