module Fenix.Controls.Tests.TreeViewTests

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
        "TreeView"
        [ test "TreeView.create returns Element with Kind = TreeView" {
              let nodes = [ { Label = "Root"; Children = [] } ]
              let elem = TreeView.create theme nodes Set.empty [] ignore
              Expect.equal elem.Kind TreeView "Kind should be TreeView"
          }

          test "TreeView.create stores expandedNodes in Extra" {
              let expanded = set [ "Root" ]

              let elem =
                  TreeView.create theme [ { Label = "Root"; Children = [] } ] expanded [] ignore

              let stored =
                  elem.Extra.TryFind("controls.expandedNodes")
                  |> Option.map (fun v -> v :?> Set<string>)

              Expect.equal stored (Some expanded) "expandedNodes should match"
          }

          test "TreeView.create with empty nodes" {
              let elem = TreeView.create theme [] Set.empty [] ignore
              Expect.equal elem.Kind TreeView "Kind should be TreeView with empty nodes"
          }

          test "TreeView.create applies props" {
              let elem = TreeView.create theme [] Set.empty [ width 250f ] ignore
              Expect.equal elem.Style.Width (Some(Dim.Px 250f)) "Width prop should be applied"
          }

          test "TreeView.create sets Theme" {
              let elem = TreeView.create theme [] Set.empty [] ignore
              Expect.isSome elem.Theme "Theme should be set"
          }

          test "TreeView.create sets Key" {
              let elem = TreeView.create theme [] Set.empty [] ignore
              Expect.equal elem.Key (Some "treeview") "Key should be treeview"
          }

          test "TreeView.create with nested nodes" {
              let nodes =
                  [ { Label = "Parent"
                      Children = [ { Label = "Child1"; Children = [] }; { Label = "Child2"; Children = [] } ] } ]

              let elem = TreeView.create theme nodes (set [ "Parent" ]) [] ignore
              Expect.equal elem.Kind TreeView "Kind should be TreeView"
          } ]
