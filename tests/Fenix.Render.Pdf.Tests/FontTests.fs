module Fenix.Render.Pdf.Tests.FontTests

open Expecto
open Fenix.Fonts

let private inter = BundledFonts.load (BundledFonts.defaultResource false false)

let tests =
    testList
        "fonts"
        [ test "characters have different glyphs and widths" {
              Expect.notEqual (inter.Glyph(int 'i')) 0 "It has an i."
              Expect.isGreaterThan (inter.Width("W", 16f)) (inter.Width("i", 16f)) "W is wider."
              Expect.equal (inter.Glyph 0x10FFFF) 0 "What it does not have is the empty box."
          }

          test "a width grows with the size and adds its characters" {
              let width = inter.Width("Total", 10f)
              Expect.floatClose Accuracy.medium (float (inter.Width("Total", 20f))) (2.0 * float width) "Twice."

              Expect.floatClose
                  Accuracy.medium
                  (float (inter.Width("TotalTotal", 10f)))
                  (2.0 * float width)
                  "There is no kerning."
          }

          test "a monospaced font gives one width" {
              let mono = BundledFonts.load (BundledFonts.resolve "Consolas" false false)
              Expect.equal (mono.Width("iiii", 12f)) (mono.Width("WWWW", 12f)) "All alike."
          }

          test "a list of families takes the first one there is" {
              Expect.equal
                  (BundledFonts.resolve "Nobody has this, Menlo" true false)
                  (BundledFonts.resolve "JetBrains Mono" true false)
                  "The second."

              Expect.equal
                  (BundledFonts.resolve "Nobody has this" false true)
                  (BundledFonts.defaultResource false true)
                  "Or the usual one."
          }

          test "a subset is small and keeps glyph numbers and widths" {
              let text = "Áé 100%"
              let glyphs = [ for rune in text.EnumerateRunes() -> inter.Glyph rune.Value ]
              let bytes = inter.Subset glyphs
              Expect.isLessThan bytes.Length 60000 "Most of the font is gone."

              // It has no character map on purpose, so its tables are read by hand.
              let word at =
                  (int bytes[at] <<< 8) ||| int bytes[at + 1]

              let long at = (word at <<< 16) ||| word (at + 2)

              let table name =
                  Seq.init (word 4) (fun index -> 12 + 16 * index)
                  |> Seq.find (fun at -> System.Text.Encoding.ASCII.GetString(bytes, at, 4) = name)
                  |> fun at -> long (at + 8)

              for glyph in glyphs do
                  Expect.equal (word (table "hmtx" + 4 * glyph)) (inter.Advance glyph) "Its width."

              let size glyph =
                  long (table "loca" + 4 * glyph + 4) - long (table "loca" + 4 * glyph)

              Expect.isGreaterThan (size (inter.Glyph(int 'Á'))) 0 "Used ones have an outline."
              Expect.equal (size (inter.Glyph(int 'Q'))) 0 "The rest do not."
          } ]
