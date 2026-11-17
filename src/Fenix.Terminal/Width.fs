namespace Fenix.Terminal

open System
open System.Globalization
open System.Text

[<Struct>]
type Utf8Decoder = { Pending: byte[]; Count: int }

module Utf8Decoder =

    let empty =
        { Pending = Array.zeroCreate 4
          Count = 0 }

    let private replacement = Rune(0xFFFD)

    let private isContinuation (value: byte) = (value &&& 0xC0uy) = 0x80uy

    let private expectedLength (value: int) =
        if value < 0x80 then 1
        elif value >= 0xC2 && value <= 0xDF then 2
        elif value >= 0xE0 && value <= 0xEF then 3
        elif value >= 0xF0 && value <= 0xF4 then 4
        else 0

    let private decodeScalar (buffer: byte[]) (start: int) (expected: int) =
        let b0 = int buffer[start]
        let b1 = if expected > 1 then int buffer[start + 1] else 0
        let b2 = if expected > 2 then int buffer[start + 2] else 0
        let b3 = if expected > 3 then int buffer[start + 3] else 0

        let valid =
            match expected with
            | 2 -> true
            | 3 ->
                if b0 = 0xE0 then b1 >= 0xA0
                elif b0 = 0xED then b1 <= 0x9F
                else true
            | 4 ->
                if b0 = 0xF0 then b1 >= 0x90
                elif b0 = 0xF4 then b1 <= 0x8F
                else true
            | _ -> false

        if not valid then
            replacement
        else
            let codePoint =
                match expected with
                | 2 -> ((b0 &&& 0x1F) <<< 6) ||| (b1 &&& 0x3F)
                | 3 -> ((b0 &&& 0x0F) <<< 12) ||| ((b1 &&& 0x3F) <<< 6) ||| (b2 &&& 0x3F)
                | 4 ->
                    ((b0 &&& 0x07) <<< 18)
                    ||| ((b1 &&& 0x3F) <<< 12)
                    ||| ((b2 &&& 0x3F) <<< 6)
                    ||| (b3 &&& 0x3F)
                | _ -> 0xFFFD

            Rune(codePoint)

    let decode (decoder: Utf8Decoder) (bytes: byte[]) : Rune[] * Utf8Decoder =
        if isNull bytes || bytes.Length = 0 then
            [||], decoder
        else
            let total = decoder.Count + bytes.Length
            let buffer = Array.zeroCreate total
            Array.blit decoder.Pending 0 buffer 0 decoder.Count
            Array.blit bytes 0 buffer decoder.Count bytes.Length
            let runes = ResizeArray<Rune>(bytes.Length)
            let mutable index = 0
            let mutable leftover = 0

            while index < total do
                let b0 = int buffer[index]
                let expected = expectedLength b0

                if b0 < 0x80 then
                    runes.Add(Rune(b0))
                    index <- index + 1
                elif expected = 0 then
                    runes.Add(replacement)
                    index <- index + 1
                else
                    let available = total - index
                    let mutable valid = true
                    let checkCount = min (expected - 1) (available - 1)

                    for offset in 1..checkCount do
                        if not (isContinuation buffer[index + offset]) then
                            valid <- false

                    if not valid then
                        runes.Add(replacement)
                        index <- index + 1
                    elif available < expected then
                        leftover <- available
                        index <- total
                    else
                        runes.Add(decodeScalar buffer index expected)
                        index <- index + expected

            if leftover = 0 then
                runes.ToArray(),
                { Pending = Array.zeroCreate 4
                  Count = 0 }
            else
                let pending = Array.zeroCreate 4
                let start = total - leftover
                Array.blit buffer start pending 0 leftover
                runes.ToArray(), { Pending = pending; Count = leftover }

    let flush (decoder: Utf8Decoder) : Rune[] * Utf8Decoder =
        if decoder.Count = 0 then
            [||], decoder
        else
            [| replacement |],
            { Pending = Array.zeroCreate 4
              Count = 0 }

    let decodeAll (bytes: byte[]) : Rune[] =
        let runes, decoder = decode empty bytes
        let flushed, _ = flush decoder
        Array.append runes flushed

    let decodeString (bytes: byte[]) : string =
        let builder = StringBuilder()

        for rune in decodeAll bytes do
            builder.Append(rune.ToString()) |> ignore

        builder.ToString()

    let encode (text: string) : byte[] =
        if isNull text then
            Array.empty
        else
            Encoding.UTF8.GetBytes text

module Width =

    let private wideRanges =
        [| (0x1100, 0x115F)
           (0x231A, 0x231B)
           (0x2329, 0x232A)
           (0x23E9, 0x23EC)
           (0x23F0, 0x23F0)
           (0x23F3, 0x23F3)
           (0x25FD, 0x25FE)
           (0x2614, 0x2615)
           (0x2648, 0x2653)
           (0x267F, 0x267F)
           (0x2693, 0x2693)
           (0x26A1, 0x26A1)
           (0x26AA, 0x26AB)
           (0x26BD, 0x26BE)
           (0x26C4, 0x26C5)
           (0x26CE, 0x26CE)
           (0x26D4, 0x26D4)
           (0x26EA, 0x26EA)
           (0x26F2, 0x26F3)
           (0x26F5, 0x26F5)
           (0x26FA, 0x26FA)
           (0x26FD, 0x26FD)
           (0x2705, 0x2705)
           (0x270A, 0x270B)
           (0x2728, 0x2728)
           (0x274C, 0x274C)
           (0x274E, 0x274E)
           (0x2753, 0x2755)
           (0x2757, 0x2757)
           (0x2795, 0x2797)
           (0x27B0, 0x27B0)
           (0x27BF, 0x27BF)
           (0x2B1B, 0x2B1C)
           (0x2B50, 0x2B50)
           (0x2B55, 0x2B55)
           (0x2E80, 0x2E99)
           (0x2E9B, 0x2EF3)
           (0x2F00, 0x2FD5)
           (0x2FF0, 0x2FFB)
           (0x3000, 0x303E)
           (0x3041, 0x3096)
           (0x3099, 0x30FF)
           (0x3105, 0x312F)
           (0x3131, 0x318E)
           (0x3190, 0x31E3)
           (0x31F0, 0x321E)
           (0x3220, 0x3247)
           (0x3250, 0x4DBF)
           (0x4E00, 0xA48C)
           (0xA490, 0xA4C6)
           (0xA960, 0xA97C)
           (0xAC00, 0xD7A3)
           (0xF900, 0xFAFF)
           (0xFE10, 0xFE19)
           (0xFE30, 0xFE52)
           (0xFE54, 0xFE66)
           (0xFE68, 0xFE6B)
           (0xFF01, 0xFF60)
           (0xFFE0, 0xFFE6)
           (0x16FE0, 0x16FE4)
           (0x17000, 0x187F7)
           (0x18800, 0x18CD5)
           (0x18D00, 0x18D08)
           (0x1B000, 0x1B11E)
           (0x1B150, 0x1B152)
           (0x1B164, 0x1B167)
           (0x1B170, 0x1B2FB)
           (0x1F004, 0x1F004)
           (0x1F0CF, 0x1F0CF)
           (0x1F18E, 0x1F18E)
           (0x1F191, 0x1F19A)
           (0x1F200, 0x1F320)
           (0x1F32D, 0x1F335)
           (0x1F337, 0x1F37C)
           (0x1F37E, 0x1F393)
           (0x1F3A0, 0x1F3CA)
           (0x1F3CF, 0x1F3D3)
           (0x1F3E0, 0x1F3F0)
           (0x1F3F4, 0x1F3F4)
           (0x1F3F8, 0x1F43E)
           (0x1F440, 0x1F440)
           (0x1F442, 0x1F4FC)
           (0x1F4FF, 0x1F53D)
           (0x1F54B, 0x1F54E)
           (0x1F550, 0x1F567)
           (0x1F57A, 0x1F57A)
           (0x1F595, 0x1F596)
           (0x1F5A4, 0x1F5A4)
           (0x1F5FB, 0x1F64F)
           (0x1F680, 0x1F6C5)
           (0x1F6CC, 0x1F6CC)
           (0x1F6D0, 0x1F6D2)
           (0x1F6D5, 0x1F6D7)
           (0x1F6EB, 0x1F6EC)
           (0x1F6F4, 0x1F6FC)
           (0x1F7E0, 0x1F7EB)
           (0x1F90C, 0x1F93A)
           (0x1F93C, 0x1F945)
           (0x1F947, 0x1F9FF)
           (0x1FA70, 0x1FA74)
           (0x1FA78, 0x1FA7A)
           (0x1FA80, 0x1FA86)
           (0x1FA90, 0x1FAA8)
           (0x1FAB0, 0x1FAB6)
           (0x1FAC0, 0x1FAC2)
           (0x1FAD0, 0x1FAD6)
           (0x20000, 0x2FFFD)
           (0x30000, 0x3FFFD) |]

    let private zeroWidthRanges =
        [| (0x200B, 0x200F)
           (0x202A, 0x202E)
           (0x2060, 0x2064)
           (0x2066, 0x206F)
           (0xFEFF, 0xFEFF)
           (0x1D167, 0x1D169)
           (0xE0001, 0xE0001)
           (0xE0020, 0xE007F) |]

    let private inRanges (ranges: (int * int)[]) (value: int) =
        let mutable low = 0
        let mutable high = ranges.Length - 1
        let mutable found = false

        while low <= high && not found do
            let middle = (low + high) / 2
            let first, last = ranges[middle]

            if value < first then high <- middle - 1
            elif value > last then low <- middle + 1
            else found <- true

        found

    let isZeroWidth (rune: Rune) =
        let value = rune.Value

        if value < 0x20 || (value >= 0x7F && value <= 0x9F) then
            true
        else
            match Rune.GetUnicodeCategory rune with
            | UnicodeCategory.NonSpacingMark
            | UnicodeCategory.EnclosingMark
            | UnicodeCategory.Format -> true
            | _ -> inRanges zeroWidthRanges value

    let isWide (rune: Rune) =
        let value = rune.Value

        if value < 0x1100 || isZeroWidth rune then
            false
        else
            inRanges wideRanges value

    let width (rune: Rune) =
        if isZeroWidth rune then 0
        elif isWide rune then 2
        else 1

    let attach (text: string) (rune: Rune) =
        if width rune = 0 then text + rune.ToString() else text
