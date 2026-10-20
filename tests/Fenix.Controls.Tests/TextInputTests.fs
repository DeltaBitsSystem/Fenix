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

          test "TextInput.create sets a placeholder-derived Key" {
              let elem = TextInput.create theme "abc" "Search" [] ignore
              Expect.equal elem.Key (Some "textInput.Search") "Key should derive from the placeholder"
          }

          test "Key is stable when the text changes" {
              let first = TextInput.create theme "a" "Email" [] ignore
              let second = TextInput.create theme "ab" "Email" [] ignore
              let third = TextInput.create theme "" "Email" [] ignore

              Expect.equal first.Key (Some "textInput.Email") "First key should derive from the placeholder"

              Expect.equal second.Key first.Key "Typing must not change the focus key"

              Expect.equal third.Key first.Key "Clearing the text must not change the focus key"
          }

          test "Key prop overrides the derived default" {
              let elem = TextInput.create theme "a" "Email" [ key "composer" ] ignore
              Expect.equal elem.Key (Some "composer") "User keys always win"
          }

          test "Different placeholders produce different keys" {
              let first = TextInput.create theme "" "Email" [] ignore
              let second = TextInput.create theme "" "Password" [] ignore
              Expect.notEqual first.Key second.Key "Placeholders should disambiguate controls"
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
