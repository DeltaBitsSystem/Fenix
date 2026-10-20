module Fenix.Controls.Tests.TextInputTests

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
        "TextInput"
        [ test "TextInput.create returns Element with Kind = TextInput" {
              let elem = TextInput.create theme "hello" "placeholder" [] ignore
              Expect.equal elem.Kind TextInput "Kind should be TextInput"
              Expect.equal elem.Text (Some "hello") "Text should be hello"
          }

          test "TextInput.create stores caretPos in Extra" {
              let elem = TextInput.create theme "" "" [] ignore

              let caret =
                  elem.Extra.TryFind("controls.caretPos") |> Option.map (fun v -> v :?> int)

              Expect.equal caret (Some 0) "caretPos should be 0"
          }

          test "TextInput.create stores selectionStart in Extra" {
              let elem = TextInput.create theme "" "" [] ignore

              let sel =
                  elem.Extra.TryFind("controls.selectionStart") |> Option.map (fun v -> v :?> int)

              Expect.equal sel (Some 0) "selectionStart should be 0"
          }

          test "TextInput.create stores selectionEnd in Extra" {
              let elem = TextInput.create theme "" "" [] ignore

              let sel =
                  elem.Extra.TryFind("controls.selectionEnd") |> Option.map (fun v -> v :?> int)

              Expect.equal sel (Some 0) "selectionEnd should be 0"
          }

          test "TextInput.create applies props" {
              let elem = TextInput.create theme "x" "" [ width 200f ] ignore
              Expect.equal elem.Style.Width (Some(Dim.Px 200f)) "Width prop should be applied"
          }

          test "TextInput.create sets Theme" {
              let elem = TextInput.create theme "" "" [] ignore
              Expect.isSome elem.Theme "Theme should be set"
          }

          test "TextInput.create sets Key" {
              let elem = TextInput.create theme "abc" "" [] ignore
              Expect.equal elem.Key (Some "textInput.abc") "Key should be textInput.abc"
          }

          test "TextInput.create has OnTextChanged handler" {
              let elem = TextInput.create theme "" "" [] ignore
              Expect.isSome elem.OnTextChanged "OnTextChanged should be set"
          }

          test "TextInput.create has OnFocus handler" {
              let elem = TextInput.create theme "" "" [] ignore
              Expect.isSome elem.OnFocus "OnFocus should be set"
          }

          test "TextInput.create has OnBlur handler" {
              let elem = TextInput.create theme "" "" [] ignore
              Expect.isSome elem.OnBlur "OnBlur should be set"
          } ]
