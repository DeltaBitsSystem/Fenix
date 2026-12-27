namespace Fenix.Fonts

open System
open System.Buffers.Binary
open System.Collections.Concurrent
open System.Collections.Generic
open System.IO
open System.Text

/// A step of the outline of a letter, in font units with y up. Curves are quadratic, as TrueType keeps them.
[<Struct>]
type OutlineStep =
    | Start of startX: float32 * startY: float32
    | Line of lineX: float32 * lineY: float32
    | Curve of controlX: float32 * controlY: float32 * x: float32 * y: float32
    | Finish

/// The parts of a TrueType file that measuring and embedding text need, read without native code.
/// Outlines stay as bytes: renderers that draw them have their own rasterizer.
[<Sealed>]
type TrueTypeFont(data: byte[], offset: int) =
    let u16 at =
        int (BinaryPrimitives.ReadUInt16BigEndian(ReadOnlySpan(data, at, 2)))

    let i16 at =
        int (BinaryPrimitives.ReadInt16BigEndian(ReadOnlySpan(data, at, 2)))

    let u32 at =
        int (BinaryPrimitives.ReadUInt32BigEndian(ReadOnlySpan(data, at, 4)))

    let tables =
        dict
            [ for index in 0 .. u16 (offset + 4) - 1 do
                  let at = offset + 12 + 16 * index
                  Encoding.ASCII.GetString(data, at, 4), struct (u32 (at + 8), u32 (at + 12)) ]

    let start name =
        match tables.TryGetValue name with
        | true, struct (offset, _) -> offset
        | _ -> invalidArg "data" $"The font has no '{name}' table."

    let head, hhea, hmtx, maxp, loca, glyf =
        start "head", start "hhea", start "hmtx", start "maxp", start "loca", start "glyf"

    let glyphCount = u16 (maxp + 4)
    let measures = u16 (hhea + 34)
    let isLong = u16 (head + 50) <> 0

    let place glyph =
        if isLong then
            u32 (loca + 4 * glyph)
        else
            2 * u16 (loca + 2 * glyph)

    /// The offset and format of the character map: all of Unicode when the font has it, or its first plane.
    let characterMap =
        let cmap = start "cmap"

        [ for index in 0 .. u16 (cmap + 2) - 1 do
              let at = cmap + 4 + 8 * index
              let map = cmap + u32 (at + 4)

              match u16 at, u16 (at + 2), u16 map with
              | (0 | 3), _, 12 -> 0, map, 12
              | 3, 1, 4
              | 0, _, 4 -> 1, map, 4
              | _ -> () ]
        |> List.sort
        |> List.tryHead

    let find code =
        match characterMap with
        | Some(_, map, 12) ->
            let mutable low, high, glyph = 0, u32 (map + 12) - 1, 0

            while low <= high do
                let middle = (low + high) / 2
                let at = map + 16 + 12 * middle

                if code < u32 at then
                    high <- middle - 1
                elif code > u32 (at + 4) then
                    low <- middle + 1
                else
                    glyph <- u32 (at + 8) + code - u32 at
                    low <- high + 1

            glyph
        | Some(_, map, _) when code < 0x10000 ->
            let doubled = u16 (map + 6)
            let ends = map + 14
            let mutable segment = 0

            while u16 (ends + segment) < code do
                segment <- segment + 2

            let starts = ends + doubled + 2
            let first = u16 (starts + segment)

            if code < first then
                0
            else
                let delta = i16 (starts + doubled + segment)
                let rangeAt = starts + 2 * doubled + segment
                let range = u16 rangeAt

                if range = 0 then
                    (code + delta) &&& 0xFFFF
                else
                    match u16 (rangeAt + range + 2 * (code - first)) with
                    | 0 -> 0
                    | glyph -> (glyph + delta) &&& 0xFFFF
        | _ -> 0

    // Fonts are shared between threads: one can write a document while another draws.
    let glyphs = ConcurrentDictionary<int, int>()
    let findGlyph = Func<int, int> find

    /// The glyphs a composite glyph is made of.
    let parts glyph =
        let first, last = place glyph, place (glyph + 1)

        if last - first < 10 || i16 (glyf + first) >= 0 then
            []
        else
            let rec read at =
                let flags = u16 at
                let part = u16 (at + 2)

                let next =
                    at
                    + 4
                    + (if flags &&& 1 <> 0 then 4 else 2)
                    + (if flags &&& 8 <> 0 then 2
                       elif flags &&& 0x40 <> 0 then 4
                       elif flags &&& 0x80 <> 0 then 8
                       else 0)

                part :: (if flags &&& 0x20 <> 0 then read next else [])

            read (glyf + first + 10)

    /// The points of a glyph by contour: x, y and whether the outline passes through them.
    let rec contours depth glyph : struct (float32 * float32 * bool)[] list =
        let first, last = place glyph, place (glyph + 1)

        if depth > 8 || last - first < 10 then
            []
        else
            let at = glyf + first
            let count = i16 at

            if count >= 0 then
                let ends = [| for index in 0 .. count - 1 -> u16 (at + 10 + 2 * index) |]
                let points = if count = 0 then 0 else ends[count - 1] + 1
                let mutable read = at + 10 + 2 * count
                read <- read + 2 + u16 read
                let flags = Array.zeroCreate<int> points
                let mutable index = 0

                while index < points do
                    let flag = int data[read]
                    read <- read + 1
                    flags[index] <- flag
                    index <- index + 1

                    if flag &&& 8 <> 0 then
                        for _ in 1 .. int data[read] do
                            if index < points then
                                flags[index] <- flag
                                index <- index + 1

                        read <- read + 1

                let coordinates short same =
                    let mutable value = 0

                    [| for flag in flags do
                           if flag &&& short <> 0 then
                               let step = int data[read]
                               read <- read + 1
                               value <- value + (if flag &&& same <> 0 then step else -step)
                           elif flag &&& same = 0 then
                               value <- value + i16 read
                               read <- read + 2

                           value |]

                let xs = coordinates 2 16
                let ys = coordinates 4 32

                [ for contour in 0 .. count - 1 do
                      let start = if contour = 0 then 0 else ends[contour - 1] + 1

                      [| for point in start .. ends[contour] ->
                             struct (float32 xs[point], float32 ys[point], flags[point] &&& 1 <> 0) |] ]
            else
                let f2dot14 at = float32 (i16 at) / 16384f

                let rec read at =
                    let flags, part = u16 at, u16 (at + 2)
                    let isWide = flags &&& 1 <> 0

                    let dx, dy =
                        if flags &&& 2 = 0 then
                            0f, 0f
                        elif isWide then
                            float32 (i16 (at + 4)), float32 (i16 (at + 6))
                        else
                            float32 (sbyte data[at + 4]), float32 (sbyte data[at + 5])

                    let next = at + (if isWide then 8 else 6)

                    let struct (a, b, c, d, next) =
                        if flags &&& 8 <> 0 then
                            struct (f2dot14 next, 0f, 0f, f2dot14 next, next + 2)
                        elif flags &&& 0x40 <> 0 then
                            struct (f2dot14 next, 0f, 0f, f2dot14 (next + 2), next + 4)
                        elif flags &&& 0x80 <> 0 then
                            struct (f2dot14 next, f2dot14 (next + 2), f2dot14 (next + 4), f2dot14 (next + 6), next + 8)
                        else
                            struct (1f, 0f, 0f, 1f, next)

                    let moved =
                        contours (depth + 1) part
                        |> List.map (
                            Array.map (fun struct (x, y, on) -> struct (a * x + c * y + dx, b * x + d * y + dy, on))
                        )

                    moved @ (if flags &&& 0x20 <> 0 then read next else [])

                read (at + 10)

    let middle struct (ax: float32, ay: float32, _: bool) struct (bx: float32, by: float32, _: bool) =
        struct ((ax + bx) / 2f, (ay + by) / 2f, true)

    let outline glyph =
        [| for points in contours 0 glyph do
               if points.Length > 1 then
                   let isOn struct (_, _, on) = on
                   // Contours can start between two points that are not on the outline.
                   let first = points |> Array.tryFindIndex isOn |> Option.defaultValue 0
                   let count = points.Length
                   let at index = points[(first + index) % count]
                   let start = if isOn (at 0) then at 0 else middle (at 0) (at (count - 1))
                   let struct (startX, startY, _) = start
                   Start(startX, startY)
                   let mutable index = if isOn (at 0) then 1 else 0

                   while index < count do
                       let point = at index
                       let struct (x, y, on) = point

                       if on then
                           Line(x, y)
                       else
                           let next = if index + 1 >= count then start else at (index + 1)
                           let target = if isOn next then next else middle point next
                           let struct (toX, toY, _) = target
                           Curve(x, y, toX, toY)

                           if isOn next then
                               index <- index + 1

                       index <- index + 1

                   Finish |]

    let outlines = ConcurrentDictionary<int, OutlineStep[]>()
    let findOutline = Func<int, OutlineStep[]> outline

    let shaping =
        lazy
            (let table name =
                match tables.TryGetValue name with
                | true, struct (place, length) when length > 0 -> Some place
                | _ -> None

             OpenTypeTables(data, table "GSUB", table "GPOS", table "kern"))

    /// The font of a file with only one.
    new(data: byte[]) = TrueTypeFont(data, 0)

    /// Where the fonts of a file start: one, or several in a collection.
    static member Offsets(data: byte[]) : int list =
        if data.Length > 12 && Encoding.ASCII.GetString(data, 0, 4) = "ttcf" then
            let count = BinaryPrimitives.ReadInt32BigEndian(ReadOnlySpan(data, 8, 4))
            [ for index in 0 .. count - 1 -> BinaryPrimitives.ReadInt32BigEndian(ReadOnlySpan(data, 12 + 4 * index, 4)) ]
        else
            [ 0 ]

    /// The outline of a glyph. It is shared: do not write to it.
    member _.Outline(glyph: int) : OutlineStep[] =
        if glyph < 0 || glyph >= glyphCount then
            [||]
        else
            outlines.GetOrAdd(glyph, findOutline)

    /// Substitutions and adjustments between glyphs that the font brings.
    member _.Shaping: OpenTypeTables = shaping.Value

    member _.UnitsPerEm = u16 (head + 18)
    /// Font units, up from the baseline.
    member _.Ascender = i16 (hhea + 4)
    /// Font units; negative, because it goes down from the baseline.
    member _.Descender = i16 (hhea + 6)
    member _.GlyphCount = glyphCount
    /// Left, bottom, right and top of a box that holds every glyph.
    member _.Bounds = i16 (head + 36), i16 (head + 38), i16 (head + 40), i16 (head + 42)

    member _.ItalicAngle =
        match tables.TryGetValue "post" with
        | true, struct (post, _) -> float (i16 (post + 4)) + float (u16 (post + 6)) / 65536.0
        | _ -> 0.0

    /// The glyph of a Unicode character; 0, the empty box, when the font does not have it.
    member _.Glyph(code: int) = glyphs.GetOrAdd(code, findGlyph)

    /// How far the pen moves after a glyph, in font units.
    member _.Advance(glyph: int) =
        u16 (hmtx + 4 * min glyph (measures - 1))

    /// Width of a text at a size, without kerning, as the renderers draw it.
    member this.Width(text: string, size: float32) =
        let mutable units = 0

        for rune in text.EnumerateRunes() do
            units <- units + this.Advance(this.Glyph rune.Value)

        float32 units * size / float32 this.UnitsPerEm

    /// Whether the font has every character of a text.
    member this.Has(text: string) =
        let mutable all = true

        for rune in text.EnumerateRunes() do
            if this.Glyph rune.Value = 0 then
                all <- false

        all

    /// A font with only these glyphs, which keep their numbers. For embedding in documents: it has no names or
    /// character map.
    member _.Subset(wanted: seq<int>) : byte[] =
        let kept = HashSet<int>()

        let rec keep glyph =
            if glyph < glyphCount && kept.Add glyph then
                List.iter keep (parts glyph)

        keep 0
        Seq.iter keep wanted

        let write (value: int) (output: Stream) =
            let bytes = Array.zeroCreate 4
            BinaryPrimitives.WriteInt32BigEndian(Span bytes, value)
            output.Write(bytes, 0, 4)

        let outlines, places = new MemoryStream(), new MemoryStream()

        for glyph in 0 .. glyphCount - 1 do
            write (int outlines.Length) places

            if kept.Contains glyph then
                outlines.Write(data, glyf + place glyph, place (glyph + 1) - place glyph)

                while outlines.Length % 4L <> 0L do
                    outlines.WriteByte 0uy

        write (int outlines.Length) places

        let copy name =
            match tables.TryGetValue name with
            | true, struct (offset, length) -> Some(name, Array.sub data offset length)
            | _ -> None

        let header = snd (copy "head").Value
        // Places are written with four bytes; the checksum of the whole is not used by readers of documents.
        header[50] <- 0uy
        header[51] <- 1uy

        let contents =
            [ copy "cvt "
              copy "fpgm"
              Some("glyf", outlines.ToArray())
              Some("head", header)
              copy "hhea"
              copy "hmtx"
              Some("loca", places.ToArray())
              copy "maxp"
              copy "prep" ]
            |> List.choose id

        let result = new MemoryStream()
        let count = contents.Length
        let power = 1 <<< (31 - Numerics.BitOperations.LeadingZeroCount(uint32 count))
        write 0x00010000 result
        write ((count <<< 16) ||| (16 * power)) result
        write ((Numerics.BitOperations.Log2(uint32 power) <<< 16) ||| (16 * (count - power))) result

        let mutable offset = 12 + 16 * count

        for name, bytes in contents do
            let mutable sum = 0u

            for at in 0..4 .. bytes.Length - 1 do
                for index in 0..3 do
                    if at + index < bytes.Length then
                        sum <- sum + (uint32 bytes[at + index] <<< (24 - 8 * index))

            result.Write(Encoding.ASCII.GetBytes name, 0, 4)
            write (int sum) result
            write offset result
            write bytes.Length result
            offset <- offset + (bytes.Length + 3) / 4 * 4

        for _, bytes in contents do
            result.Write(bytes, 0, bytes.Length)

            while result.Length % 4L <> 0L do
                result.WriteByte 0uy

        result.ToArray()
