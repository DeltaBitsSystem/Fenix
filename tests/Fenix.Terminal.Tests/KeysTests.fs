module Fenix.Terminal.Tests.KeysTests

open System.Text
open Expecto
open Fenix.Platform
open Fenix.Terminal

let private noModifiers =
    { Ctrl = false
      Shift = false
      Alt = false
      Meta = false }

let private ctrl = { noModifiers with Ctrl = true }
let private shift = { noModifiers with Shift = true }
let private alt = { noModifiers with Alt = true }

let private normal = Keys.defaultContext

let private application =
    { normal with
        ApplicationCursorKeys = true }

let private expectBytes (expected: int list) (actual: byte[]) =
    Expect.equal actual (expected |> List.map byte |> Array.ofList) "bytes"

let tests =
    testList
        "Keys"
        [ test "Ctrl+A sends the control code" { Keys.encodeKey normal ctrl KeyA |> expectBytes [ 0x01 ] }

          test "Ctrl+Z sends the control code" { Keys.encodeKey normal ctrl KeyZ |> expectBytes [ 0x1A ] }

          test "Ctrl+C sends ETX" { Keys.encodeKey normal ctrl KeyC |> expectBytes [ 0x03 ] }

          test "Ctrl+J sends a newline" { Keys.encodeKey normal ctrl KeyJ |> expectBytes [ 0x0A ] }

          test "Alt prefixes with escape" { Keys.encodeKey normal alt KeyA |> expectBytes [ 0x1B; int 'a' ] }

          test "Shift produces uppercase letters" { Keys.encodeKey normal shift KeyA |> expectBytes [ int 'A' ] }

          test "Shift produces digit symbols" { Keys.encodeKey normal shift Digit1 |> expectBytes [ int '!' ] }

          test "plain letters are lowercase" { Keys.encodeKey normal noModifiers KeyQ |> expectBytes [ int 'q' ] }

          test "normal arrows use CSI" {
              Keys.encodeKey normal noModifiers ArrowUp
              |> expectBytes [ 0x1B; int '['; int 'A' ]
          }

          test "application arrows use SS3" {
              Keys.encodeKey application noModifiers ArrowLeft
              |> expectBytes [ 0x1B; int 'O'; int 'D' ]
          }

          test "Home and End use CSI normally" {
              Keys.encodeKey normal noModifiers Home |> expectBytes [ 0x1B; int '['; int 'H' ]
              Keys.encodeKey normal noModifiers End |> expectBytes [ 0x1B; int '['; int 'F' ]
          }

          test "Home and End use SS3 in application mode" {
              Keys.encodeKey application noModifiers Home
              |> expectBytes [ 0x1B; int 'O'; int 'H' ]

              Keys.encodeKey application noModifiers End
              |> expectBytes [ 0x1B; int 'O'; int 'F' ]
          }

          test "PageUp and PageDown use their scancodes" {
              Keys.encodeKey normal noModifiers (Key.Unknown 75)
              |> expectBytes [ 0x1B; int '['; int '5'; int '~' ]

              Keys.encodeKey normal noModifiers (Key.Unknown 78)
              |> expectBytes [ 0x1B; int '['; int '6'; int '~' ]
          }

          test "Insert and Delete use tilde sequences" {
              Keys.encodeKey normal noModifiers Insert
              |> expectBytes [ 0x1B; int '['; int '2'; int '~' ]

              Keys.encodeKey normal noModifiers Delete
              |> expectBytes [ 0x1B; int '['; int '3'; int '~' ]
          }

          test "function keys use classic xterm sequences" {
              Keys.encodeKey normal noModifiers F1 |> expectBytes [ 0x1B; int 'O'; int 'P' ]
              Keys.encodeKey normal noModifiers F4 |> expectBytes [ 0x1B; int 'O'; int 'S' ]

              Keys.encodeKey normal noModifiers F5
              |> expectBytes [ 0x1B; int '['; int '1'; int '5'; int '~' ]

              Keys.encodeKey normal noModifiers F12
              |> expectBytes [ 0x1B; int '['; int '2'; int '4'; int '~' ]
          }

          test "Backspace sends DEL" { Keys.encodeKey normal noModifiers Backspace |> expectBytes [ 0x7F ] }

          test "Ctrl+Backspace sends BS" { Keys.encodeKey normal ctrl Backspace |> expectBytes [ 0x08 ] }

          test "Tab sends HT" { Keys.encodeKey normal noModifiers Tab |> expectBytes [ 0x09 ] }

          test "Shift+Tab sends backtab" { Keys.encodeKey normal shift Tab |> expectBytes [ 0x1B; int '['; int 'Z' ] }

          test "Enter sends CR and Escape sends ESC" {
              Keys.encodeKey normal noModifiers Enter |> expectBytes [ 0x0D ]
              Keys.encodeKey normal noModifiers Key.Escape |> expectBytes [ 0x1B ]
          }

          test "Ctrl+Space sends NUL" { Keys.encodeKey normal ctrl Space |> expectBytes [ 0x00 ] }

          test "plain space sends a space" { Keys.encodeKey normal noModifiers Space |> expectBytes [ 0x20 ] }

          test "Ctrl punctuation maps to control bytes" {
              Keys.encodeKey normal ctrl (Key.Unknown 47) |> expectBytes [ 0x1B ]
              Keys.encodeKey normal ctrl (Key.Unknown 49) |> expectBytes [ 0x1C ]
              Keys.encodeKey normal ctrl (Key.Unknown 48) |> expectBytes [ 0x1D ]

              Keys.encodeKey normal { ctrl with Shift = true } (Key.Unknown 45)
              |> expectBytes [ 0x1F ]
          }

          test "shifted punctuation produces symbols" {
              Keys.encodeKey normal shift (Key.Unknown 45) |> expectBytes [ int '_' ]
              Keys.encodeKey normal shift (Key.Unknown 52) |> expectBytes [ int '"' ]
              Keys.encodeKey normal shift (Key.Unknown 56) |> expectBytes [ int '?' ]
          }

          test "committed text is encoded as UTF-8" {
              Expect.equal (Keys.encodeText "Fénix 终端 😀") (Encoding.UTF8.GetBytes "Fénix 终端 😀") "text"
          }

          test "committed text with Alt gets a prefix" {
              Expect.equal
                  (Keys.encodeTextWith alt "é")
                  (Array.append [| 0x1Buy |] (Encoding.UTF8.GetBytes "é"))
                  "alt text"
          }

          test "paste is sent raw without brackets by default" {
              Expect.equal (Keys.encodePaste false "hello\nworld") (Encoding.UTF8.GetBytes "hello\nworld") "paste"
          }

          test "bracketed paste wraps the payload" {
              Expect.equal
                  (Keys.encodePaste true "hello")
                  (Encoding.UTF8.GetBytes "\u001b[200~hello\u001b[201~")
                  "bracketed paste"
          }

          test "Meta is not sent to the shell" {
              Keys.encodeKey normal { noModifiers with Meta = true } KeyA
              |> expectBytes [ int 'a' ]
          }

          test "Alt arrows prefix the escape sequence" {
              Keys.encodeKey normal alt ArrowUp
              |> expectBytes [ 0x1B; 0x1B; int '['; int 'A' ]
          }

          test "Ctrl+Digit three sends escape" { Keys.encodeKey normal ctrl Digit3 |> expectBytes [ 0x1B ] } ]
