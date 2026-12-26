module Fenix.Platform.Web.Tests.InputTests

open Expecto
open Fenix.Platform
open Fenix.Platform.Web

let tests =
    testList
        "input"
        [ test "keys follow the layout, and digits their place" {
              let expected =
                  [ "a", "KeyA", KeyA
                    "Z", "KeyW", KeyZ
                    "ñ", "Semicolon", Unknown 0
                    "ф", "KeyA", KeyA
                    "!", "Digit1", Digit1
                    "7", "Numpad7", Digit7
                    "Home", "Numpad7", Home
                    "+", "NumpadAdd", Equals
                    "=", "Digit0", Digit0
                    "=", "Equal", Equals
                    "Enter", "NumpadEnter", Enter
                    "F11", "F11", F11
                    "F13", "F13", Unknown 0
                    "Dead", "Backquote", Backquote
                    "ArrowLeft", "ArrowLeft", ArrowLeft ]

              for key, code, wanted in expected do
                  Expect.equal (WebInput.key key code) wanted $"{key} at {code}"
          }

          test "a pointer event says what changed and what is held" {
              match
                  WebInput.read
                      [| "pointer"
                         "7"
                         "touch"
                         "10.5"
                         "20"
                         "2"
                         "3"
                         "0.5"
                         "0"
                         "-1"
                         "3"
                         "1.5" |]
              with
              | Some(Pointer event) ->
                  Expect.equal event.Id 7L "Which one."
                  Expect.equal event.Kind Touch "A finger."
                  Expect.equal event.Position { X = 10.5f; Y = 20f } "Where."
                  Expect.equal event.ChangedButton (Some Secondary) "The right button."
                  Expect.equal event.Buttons (set [ Primary; Secondary ]) "Both are down."
                  Expect.equal event.WheelDelta.Y -1f "A notch down."
                  Expect.isTrue (event.Modifiers.Ctrl && event.Modifiers.Shift) "With Ctrl and Shift."
                  Expect.isFalse event.Modifiers.Alt "And no other."
                  Expect.equal event.Timestamp 1500000L "In nanoseconds."
              | other -> failtest $"It read {other}."
          }

          test "a dialog that takes any file asks for no kind" {
              let sheets =
                  { Name = "Sheets"
                    Extensions = [ "xlsx"; "csv" ] }

              Expect.equal (WebInput.accept [ sheets; sheets ]) ".xlsx,.csv" "Each kind once."
              Expect.equal (WebInput.accept [ sheets; { Name = "All"; Extensions = [] } ]) "" "All of them."
          } ]
