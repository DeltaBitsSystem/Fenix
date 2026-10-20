module Fenix.Layout.Tests.TextLayoutTests

open Expecto
open Fenix.Core
open Fenix.Layout

let private style: TextStyle =
    { FontFamily = "Arial"
      Size = 10f
      Color = Color.Black
      Bold = false
      Italic = false }

let private measureText (text: string) (_: TextStyle) =
    { Width = float32 text.Length * 10f
      Height = 20f
      Baseline = 15f }

let tests =
    testList
        "TextLayout"
        [ test "breakLines splits explicit newlines without wrapping" {
              Expect.sequenceEqual
                  (TextLayout.breakLines measureText style false 60f "a\nbb\nccc")
                  [ "a"; "bb"; "ccc" ]
                  "Every explicit line is preserved"
          }
          test "breakLines never clips a line when wrapping is off" {
              let lines = TextLayout.breakLines measureText style false 60f "hello world"
              Expect.sequenceEqual lines [ "hello world" ] "No wrap keeps the full line"
          }
          test "breakLines wraps on word boundaries" {
              let lines = TextLayout.breakLines measureText style true 60f "hello world"
              Expect.sequenceEqual lines [ "hello"; "world" ] "Words move to the next line"
          }
          test "breakLines breaks a word longer than the width" {
              let lines = TextLayout.breakLines measureText style true 35f "abcdefghij"
              Expect.sequenceEqual lines [ "abc"; "def"; "ghi"; "j" ] "Long words break by character"
          }
          test "breakLines preserves empty explicit lines" {
              let lines = TextLayout.breakLines measureText style true 60f "a\n\nb"
              Expect.sequenceEqual lines [ "a"; ""; "b" ] "Blank lines count as lines"
          }
          test "measure reports the widest line and wrapped height" {
              let size = TextLayout.measure measureText style true 0 60f "hello world"
              Expect.equal size.Width 50f "Width is the widest wrapped line"
              Expect.equal size.Height 40f "Height is two line heights"
          }
          test "measure without wrapping reports the full width" {
              let size = TextLayout.measure measureText style false 0 60f "hello world"
              Expect.equal size.Width 110f "No wrap measures the full text"
              Expect.equal size.Height 20f "One line height"
          }
          test "measure caps the height at maxLines" {
              let size = TextLayout.measure measureText style false 2 60f "a\nbb\nccc"
              Expect.equal size.Width 20f "Width still covers visible lines"
              Expect.equal size.Height 40f "Only two lines are measured"
          } ]
