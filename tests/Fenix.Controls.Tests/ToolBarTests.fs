module Fenix.Controls.Tests.ToolBarTests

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
        "ToolBar"
        [ test "ToolBar.create returns Element with Kind = MenuBar" {
              let items =
                  [ { Id = "btn1"
                      Label = Some "Save"
                      Tooltip = "Save"
                      IsEnabled = true
                      IsChecked = None
                      GroupId = None } ]

              let elem = ToolBar.create theme items [] (fun _ -> ())
              Expect.equal elem.Kind MenuBar "Kind should be MenuBar"
          }

          test "ToolBar.create has children for each item" {
              let items =
                  [ { Id = "a"
                      Label = Some "A"
                      Tooltip = ""
                      IsEnabled = true
                      IsChecked = None
                      GroupId = None }
                    { Id = "b"
                      Label = Some "B"
                      Tooltip = ""
                      IsEnabled = true
                      IsChecked = None
                      GroupId = None } ]

              let elem = ToolBar.create theme items [] (fun _ -> ())
              Expect.hasLength elem.Children 2 "Should have 2 children"
          }

          test "ToolBar.create sets Theme" {
              let elem = ToolBar.create theme [] [] (fun _ -> ())
              Expect.isSome elem.Theme "Theme should be set"
          }

          test "ToolBar.create applies props" {
              let elem = ToolBar.create theme [] [ width 600f ] (fun _ -> ())
              Expect.equal elem.Style.Width (Some(Dim.Px 600f)) "Width prop should be applied"
          }

          test "ToolBar.create with separator item" {
              let items =
                  [ { Id = "sep"
                      Label = None
                      Tooltip = ""
                      IsEnabled = true
                      IsChecked = None
                      GroupId = None } ]

              let elem = ToolBar.create theme items [] (fun _ -> ())
              Expect.hasLength elem.Children 1 "Should have 1 child (separator)"
          }

          test "ToolBar.create with checked item" {
              let items =
                  [ { Id = "toggle"
                      Label = Some "Bold"
                      Tooltip = "Bold"
                      IsEnabled = true
                      IsChecked = Some true
                      GroupId = None } ]

              let elem = ToolBar.create theme items [] (fun _ -> ())
              Expect.equal elem.Kind MenuBar "Kind should be MenuBar"
          } ]
