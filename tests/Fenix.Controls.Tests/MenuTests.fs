module Fenix.Controls.Tests.MenuTests

open Expecto
open Fenix.Core
open Fenix.Render
open Fenix.Layout
open Fenix.Dsl
open Fenix.Dsl.Props
open Fenix.Controls

let theme = Theme.Default

let tests =
    testList
        "Menu"
        [ test "Menu.menuItem returns Element with Kind = MenuItem" {
              let elem = Menu.menuItem "File" [] ignore
              Expect.equal elem.Kind MenuItem "Kind should be MenuItem"
              Expect.equal elem.Text (Some "File") "Text should be File"
          }

          test "Menu.menuItem leaves the theme to the runtime" {
              let elem = Menu.menuItem "Edit" [] ignore
              Expect.isNone elem.Theme "Theme comes from the runtime, not pinned"
          }

          test "Menu.menuItem sets OnClick" {
              let mutable called = false
              let elem = Menu.menuItem "Action" [] (fun () -> called <- true)
              elem.OnClick.Value()
              Expect.isTrue called "OnClick should be wired"
          }

          test "Menu.menuBar returns Element with Kind = MenuBar" {
              let items = [ Menu.menuItem "A" [] ignore ]
              let elem = Menu.menuBar items []
              Expect.equal elem.Kind MenuBar "Kind should be MenuBar"
              Expect.hasLength elem.Children 1 "Should have 1 child"
          }

          test "Menu.menuBar applies props" {
              let items = [ Menu.menuItem "A" [] ignore ]
              let elem = Menu.menuBar items [ width 800f ]
              Expect.equal elem.Style.Width (Some(Dim.Px 800f)) "Width prop should be applied"
          }

          test "Menu.menuBar leaves the theme to the runtime" {
              let items = [ Menu.menuItem "A" [] ignore ]
              let elem = Menu.menuBar items []
              Expect.isNone elem.Theme "Theme comes from the runtime, not pinned"
          }

          test "Menu.menuDropdown returns Element with Kind = MenuBar" {
              let items = [ Menu.menuItem "Item1" [] ignore ]
              let elem = Menu.menuDropdown items []
              Expect.equal elem.Kind MenuBar "Kind should be MenuBar"
          }

          test "Menu.menuDropdown applies props" {
              let items = [ Menu.menuItem "A" [] ignore ]
              let elem = Menu.menuDropdown items [ gap 4f ]
              Expect.equal elem.Style.Gap 4f "Gap prop should be applied"
          } ]
