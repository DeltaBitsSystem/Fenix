module Fenix.Controls.Tests.DocumentTabsTests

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
        "DocumentTabs"
        [ test "DocumentTabs.create returns Element with Custom kind" {
              let tabs =
                  [ { Id = "tab1"
                      Title = "File.fs"
                      IsDirty = false
                      IsCloseable = true } ]

              let elem =
                  DocumentTabs.create theme tabs "tab1" [] (fun _ -> ()) (fun _ -> ()) (fun () -> ())

              match elem.Kind with
              | Custom name -> Expect.equal name "DocumentTabs" "Custom name should be DocumentTabs"
              | _ -> failtest "Kind should be Custom DocumentTabs"
          }

          test "DocumentTabs.create stores activeTabId in Extra" {
              let tabs =
                  [ { Id = "a"
                      Title = "A"
                      IsDirty = false
                      IsCloseable = true } ]

              let elem =
                  DocumentTabs.create theme tabs "a" [] (fun _ -> ()) (fun _ -> ()) (fun () -> ())

              let stored =
                  elem.Extra.TryFind("controls.activeTabIndex")
                  |> Option.map (fun v -> v :?> string)

              Expect.equal stored (Some "a") "activeTabId should be 'a'"
          }

          test "DocumentTabs.create sets Key" {
              let elem =
                  DocumentTabs.create theme [] "" [] (fun _ -> ()) (fun _ -> ()) (fun () -> ())

              Expect.equal elem.Key (Some "documentTabs") "Key should be documentTabs"
          }

          test "DocumentTabs.create sets Theme" {
              let elem =
                  DocumentTabs.create theme [] "" [] (fun _ -> ()) (fun _ -> ()) (fun () -> ())

              Expect.isSome elem.Theme "Theme should be set"
          }

          test "DocumentTabs.create applies props" {
              let elem =
                  DocumentTabs.create theme [] "" [ width 600f ] (fun _ -> ()) (fun _ -> ()) (fun () -> ())

              Expect.equal elem.Style.Width (Some(Dim.Px 600f)) "Width prop should be applied"
          }

          test "DocumentTabs.create with multiple tabs" {
              let tabs =
                  [ { Id = "1"
                      Title = "Tab1"
                      IsDirty = false
                      IsCloseable = true }
                    { Id = "2"
                      Title = "Tab2"
                      IsDirty = true
                      IsCloseable = false } ]

              let elem =
                  DocumentTabs.create theme tabs "1" [] (fun _ -> ()) (fun _ -> ()) (fun () -> ())

              Expect.equal elem.Kind (Custom "DocumentTabs") "Kind should be Custom DocumentTabs"
          } ]
