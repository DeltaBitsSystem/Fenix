module Fenix.Controls.Tests.TabControlTests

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
        "TabControl"
        [ test "TabControl.create returns Element with Kind = TabControl" {
              let tabs = [ ("Tab1", Element.Default); ("Tab2", Element.Default) ]
              let elem = TabControl.create theme tabs 0 [] ignore
              Expect.equal elem.Kind TabControl "Kind should be TabControl"
          }

          test "TabControl.create stores activeTabIndex in Extra" {
              let tabs = [ ("Tab1", Element.Default) ]
              let elem = TabControl.create theme tabs 0 [] ignore

              let stored =
                  elem.Extra.TryFind("controls.activeTabIndex") |> Option.map (fun v -> v :?> int)

              Expect.equal stored (Some 0) "activeTabIndex should be 0"
          }

          test "TabControl.create has children from tabs" {
              let child1 = Element.Default
              let child2 = Element.Default
              let tabs = [ ("Tab1", child1); ("Tab2", child2) ]
              let elem = TabControl.create theme tabs 0 [] ignore
              Expect.hasLength elem.Children 2 "Should have 2 children"
          }

          test "TabControl.create applies props" {
              let tabs = [ ("Tab1", Element.Default) ]
              let elem = TabControl.create theme tabs 0 [ width 500f ] ignore
              Expect.equal elem.Style.Width (Some(Dim.Px 500f)) "Width prop should be applied"
          }

          test "TabControl.create sets Theme" {
              let elem = TabControl.create theme [ ("Tab", Element.Default) ] 0 [] ignore
              Expect.isSome elem.Theme "Theme should be set"
          }

          test "TabControl.create sets Key" {
              let elem = TabControl.create theme [ ("Tab", Element.Default) ] 2 [] ignore
              Expect.equal elem.Key (Some "tabs.2") "Key should be tabs.2"
          } ]
