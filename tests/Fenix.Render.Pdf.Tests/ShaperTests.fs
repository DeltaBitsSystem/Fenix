module Fenix.Render.Pdf.Tests.ShaperTests

open System
open System.IO
open Expecto
open Fenix.Core
open Fenix.Fonts
open Fenix.Render
open Fenix.Render.Pdf

let private inter = FontLibrary.find "Inter" false false
let private barlow = FontLibrary.find "Barlow Condensed" false false

let private shape (face: Typeface) text =
    Shaper.shape face.Font.Value Shaper.usual text

let private run (face: Typeface) size text : GlyphRun =
    let glyphs = shape face text
    let unit = size / float32 face.Font.Value.UnitsPerEm
    let pens = glyphs |> Array.scan (fun pen glyph -> pen + glyph.Advance) 0

    { Face = face.Key
      Size = size
      Glyphs = glyphs |> Array.map _.Glyph
      Places =
        glyphs
        |> Array.mapi (fun index glyph ->
            { X = float32 (pens[index] + glyph.OffsetX) * unit
              Y = float32 -glyph.OffsetY * unit })
      Texts =
        glyphs
        |> Array.mapi (fun index glyph ->
            let finish =
                if index + 1 < glyphs.Length then
                    glyphs[index + 1].Cluster
                else
                    text.Length

            text.Substring(glyph.Cluster, finish - glyph.Cluster)) }

let tests =
    testList
        "shaper"
        [ test "pairs of letters come closer" {
              let font = inter.Font.Value
              let apart = font.Advance(font.Glyph(int 'A')) + font.Advance(font.Glyph(int 'V'))
              Expect.isLessThan (Shaper.width (shape inter "AV")) apart "A and V fit into each other."
              Expect.equal (Shaper.shape font Set.empty "AV" |> Shaper.width) apart "Only when it is asked for."
          }

          test "an accent on its own joins its letter" {
              let glyphs = shape inter "cafe\u0301s"
              Expect.equal (glyphs |> Array.map _.Glyph) (shape inter "cafés" |> Array.map _.Glyph) "The same letters."
              Expect.equal (glyphs |> Array.map _.Cluster) [| 0; 1; 2; 3; 5 |] "And they know their place in the text."
          }

          test "a mark without a composed letter goes over its base" {
              let glyphs = shape inter "x\u0301"
              Expect.equal glyphs.Length 2 "Two glyphs."
              Expect.equal glyphs[1].Advance 0 "The mark takes no room."
          }

          test "characters outside the first plane are one glyph" {
              Expect.equal (shape inter "a𝒳b" |> Array.map _.Cluster) [| 0; 1; 3 |] "The pair counts as two."
          }

          test "outlines are closed and inside the box of the font" {
              for face in [ inter; barlow ] do
                  let font = face.Font.Value
                  let left, bottom, right, top = font.Bounds

                  for letter in "aBcé8&" do
                      let steps = font.Outline(font.Glyph(int letter))
                      Expect.isNonEmpty steps $"{letter} has a shape."

                      let count kind =
                          steps |> Array.filter kind |> Array.length

                      Expect.equal
                          (count (fun step -> step.IsStart))
                          (count (fun step -> step.IsFinish))
                          "Every contour ends."

                      for step in steps do
                          match step with
                          | Start(x, y)
                          | Line(x, y)
                          | Curve(_, _, x, y) ->
                              Expect.isTrue
                                  (x >= float32 left
                                   && x <= float32 right
                                   && y >= float32 bottom
                                   && y <= float32 top)
                                  $"{letter} fits."
                          | Finish -> ()

              Expect.isEmpty (inter.Font.Value.Outline(inter.Font.Value.Glyph 32)) "A space has none."
          }

          test "families are found, and missing ones have a substitute" {
              Expect.equal (FontLibrary.find "inter" true true).Key "Fenix.Fonts.Inter-BoldItalic.ttf" "Any case."
              Expect.equal (FontLibrary.find "Nobody has this" false false).Family "Inter" "Something is drawn."
              Expect.contains (FontLibrary.families ()) "JetBrains Mono" "The ones of Fenix are listed."
              Expect.equal (FontLibrary.load inter.Key).Key inter.Key "A key goes back to its face."
          }

          test "a font a document brings wins over the others" {
              let name = "Only In Tests"
              Expect.isFalse (FontLibrary.has name) "Not yet."
              FontLibrary.add name false false (BundledFonts.read "Fenix.Fonts.JetBrainsMono-Regular.ttf")
              let face = FontLibrary.find name false false
              Expect.equal face.Family name "It is there."
              Expect.equal (FontLibrary.load face.Key).Family name "Renderers find it."
          }

          test "placed letters keep their text in a document" {
              let letters = run inter 24f "AVión, cafe\u0301 To."
              let place: Point = { X = 10f; Y = 50f }
              use output = new MemoryStream()

              PdfDocument.write
                  output
                  "Letters"
                  [ { Size = { Width = 300f; Height = 100f }
                      Draw = fun canvas -> CanvasGlyphs.draw canvas letters place Color.Black } ]

              Expect.isGreaterThan output.Length 1000L "It has a font and a page."

              match Environment.GetEnvironmentVariable "FENIX_PDF_SAMPLES" with
              | null -> ()
              | folder -> File.WriteAllBytes(Path.Combine(folder, "letters.pdf"), output.ToArray())
          } ]
