namespace Fenix.Fonts

open System
open System.Globalization
open System.Text

/// Turns text into the glyphs of a font, in their places. The result depends only on the text and the font, never on a
/// screen or a zoom, so what is laid out with it is the same on screen, in a browser and on paper.
module Shaper =
    /// What every text gets. Others, like `smcp`, `onum` or `tnum`, are asked for.
    let usual = set [ "ccmp"; "locl"; "rlig"; "liga"; "clig"; "kern"; "mark" ]

    /// The name fonts give to the script of a character, if it tells one.
    let private scriptOf code =
        if code < 0x41 then
            None
        elif code < 0x250 then
            Some "latn"
        elif code >= 0x370 && code < 0x400 || code >= 0x1F00 && code < 0x2000 then
            Some "grek"
        elif code >= 0x400 && code < 0x530 then
            Some "cyrl"
        elif code >= 0x530 && code < 0x590 then
            Some "armn"
        elif code >= 0x590 && code < 0x600 then
            Some "hebr"
        elif code >= 0x1E00 && code < 0x1F00 then
            Some "latn"
        else
            None

    let private isLetterOrMark (rune: Rune) =
        match Rune.GetUnicodeCategory rune with
        | UnicodeCategory.NonSpacingMark
        | UnicodeCategory.EnclosingMark -> true
        | category -> category <= UnicodeCategory.OtherLetter

    let private isMark (character: char) =
        character >= '\u0300'
        && Char.GetUnicodeCategory character = UnicodeCategory.NonSpacingMark

    let shape (font: TrueTypeFont) (features: Set<string>) (text: string) : ShapedGlyph[] =
        let glyphs = ResizeArray<ShapedGlyph> text.Length
        let mutable script = "latn"
        let mutable isKnown = false

        let add at code =
            glyphs.Add
                { Glyph = font.Glyph code
                  Cluster = at
                  Advance = 0
                  OffsetX = 0
                  OffsetY = 0 }

        let mutable index = 0

        while index < text.Length do
            let mutable rune = Rune.ReplacementChar
            let mutable length = 0
            Rune.DecodeFromUtf16(text.AsSpan index, &rune, &length) |> ignore

            if not isKnown && isLetterOrMark rune then
                scriptOf rune.Value
                |> Option.iter (fun found ->
                    script <- found
                    isKnown <- true)

            // A letter and its marks, as the letter that has them when the font brings it.
            let mutable finish = index + length

            while finish < text.Length && isMark text[finish] do
                finish <- finish + 1

            let composed =
                if finish = index + length then
                    ""
                else
                    text.Substring(index, finish - index).Normalize NormalizationForm.FormC

            if composed <> "" && font.Has composed then
                for part in composed.EnumerateRunes() do
                    add index part.Value

                index <- finish
            else
                add index rune.Value
                index <- index + length

        font.Shaping.Substitute(script, features, glyphs)

        for index in 0 .. glyphs.Count - 1 do
            glyphs[index] <-
                { glyphs[index] with
                    Advance = font.Advance glyphs[index].Glyph }

        font.Shaping.Position(script, features, glyphs)
        glyphs.ToArray()

    let width (glyphs: ShapedGlyph[]) = glyphs |> Array.sumBy _.Advance
