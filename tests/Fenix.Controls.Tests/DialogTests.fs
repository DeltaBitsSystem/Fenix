module Fenix.Controls.Tests.DialogTests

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
        "Dialog"
        [ test "Dialog.create returns Element with Kind = Dialog" {
              let content = Element.Default
              let elem = Dialog.create theme "MyDialog" true [] ignore content
              Expect.equal elem.Kind Dialog "Kind should be Dialog"
          }

          test "Dialog.create stores dialogOpen in Extra" {
              let content = Element.Default
              let elem = Dialog.create theme "Title" true [] ignore content

              let stored =
                  elem.Extra.TryFind("controls.dialogOpen") |> Option.map (fun v -> v :?> bool)

              Expect.equal stored (Some true) "dialogOpen should be true"
          }

          test "Dialog.create closed" {
              let content = Element.Default
              let elem = Dialog.create theme "Title" false [] ignore content

              let stored =
                  elem.Extra.TryFind("controls.dialogOpen") |> Option.map (fun v -> v :?> bool)

              Expect.equal stored (Some false) "dialogOpen should be false"
          }

          test "Dialog.create has content as child" {
              let content = { Element.Default with Kind = Text }
              let elem = Dialog.create theme "Title" true [] ignore content
              Expect.hasLength elem.Children 1 "Should have 1 child"
              Expect.equal elem.Children.Head.Kind Text "Child should be the content element"
          }

          test "Dialog.create applies props" {
              let elem = Dialog.create theme "T" true [ width 600f ] ignore Element.Default
              Expect.equal elem.Style.Width (Some(Dim.Px 600f)) "Width prop should be applied"
          }

          test "Dialog.create sets Theme" {
              let elem = Dialog.create theme "T" true [] ignore Element.Default
              Expect.isSome elem.Theme "Theme should be set"
          }

          test "Dialog.create sets Key" {
              let elem = Dialog.create theme "T" true [] ignore Element.Default
              Expect.equal elem.Key (Some "dialog") "Key should be dialog"
          }

          test "Dialog.create wires OnClick for close" {
              let mutable closed = false

              let elem =
                  Dialog.create theme "T" true [] (fun () -> closed <- true) Element.Default

              elem.OnClick.Value()
              Expect.isTrue closed "OnClick should trigger onClose when open"
          } ]
