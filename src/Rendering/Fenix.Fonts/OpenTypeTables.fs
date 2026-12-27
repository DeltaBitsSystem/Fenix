namespace Fenix.Fonts

open System
open System.Buffers.Binary
open System.Collections.Concurrent
open System.Collections.Generic
open System.Text

/// A glyph on its way to its place. `Cluster` is where its characters start in the text, so carets and selections can
/// go back from glyphs to text. Distances are in font units, y up.
[<Struct>]
type ShapedGlyph =
    { Glyph: int
      Cluster: int
      Advance: int
      OffsetX: int
      OffsetY: int }

/// GSUB and GPOS, the tables where a font says which glyphs replace others and how they fit together. It does single,
/// multiple and ligature substitutions, pair adjustments and marks over bases, which cover alphabets whose letters do
/// not change with their neighbours. Contextual rules are ignored.
[<Sealed>]
type OpenTypeTables internal (data: byte[], gsub: int option, gpos: int option, kern: int option) =
    let u16 at =
        int (BinaryPrimitives.ReadUInt16BigEndian(ReadOnlySpan(data, at, 2)))

    let i16 at =
        int (BinaryPrimitives.ReadInt16BigEndian(ReadOnlySpan(data, at, 2)))

    let u32 at =
        int (BinaryPrimitives.ReadUInt32BigEndian(ReadOnlySpan(data, at, 4)))

    let tag at = Encoding.ASCII.GetString(data, at, 4)

    /// The place of a glyph in a coverage table, or -1.
    let coverage table glyph =
        let count = u16 (table + 2)
        let mutable low, high, found = 0, count - 1, -1

        if u16 table = 1 then
            while low <= high do
                let middle = (low + high) / 2
                let value = u16 (table + 4 + 2 * middle)

                if glyph < value then
                    high <- middle - 1
                elif glyph > value then
                    low <- middle + 1
                else
                    found <- middle
                    low <- high + 1
        else
            while low <= high do
                let middle = (low + high) / 2
                let at = table + 4 + 6 * middle

                if glyph < u16 at then
                    high <- middle - 1
                elif glyph > u16 (at + 2) then
                    low <- middle + 1
                else
                    found <- u16 (at + 4) + glyph - u16 at
                    low <- high + 1

        found

    let classOf table glyph =
        if u16 table = 1 then
            let first = u16 (table + 2)

            if glyph >= first && glyph < first + u16 (table + 4) then
                u16 (table + 6 + 2 * (glyph - first))
            else
                0
        else
            let mutable low, high, found = 0, u16 (table + 2) - 1, 0

            while low <= high do
                let middle = (low + high) / 2
                let at = table + 4 + 6 * middle

                if glyph < u16 at then
                    high <- middle - 1
                elif glyph > u16 (at + 2) then
                    low <- middle + 1
                else
                    found <- u16 (at + 4)
                    low <- high + 1

            found

    /// The features of a table for a script, each with its lookups.
    let features table script =
        let scripts = table + u16 (table + 4)

        let places =
            dict
                [ for index in 0 .. u16 scripts - 1 ->
                      tag (scripts + 2 + 6 * index), scripts + u16 (scripts + 6 + 6 * index) ]

        [ script; "DFLT"; "latn" ]
        |> List.tryPick (fun name ->
            match places.TryGetValue name with
            | true, place when u16 place <> 0 -> Some(place + u16 place)
            | _ -> None)
        |> Option.map (fun language ->
            let list = table + u16 (table + 6)

            [ for index in 0 .. u16 (language + 4) - 1 do
                  let at = list + 2 + 6 * u16 (language + 6 + 2 * index)
                  let feature = list + u16 (at + 4)
                  tag at, [ for lookup in 0 .. u16 (feature + 2) - 1 -> u16 (feature + 4 + 2 * lookup) ] ])
        |> Option.defaultValue []

    /// The kind and subtables of the lookups of some features, in the order of the font.
    let lookups extension table script (wanted: Set<string>) =
        let list = table + u16 (table + 8)

        features table script
        |> List.collect (fun (name, lookups) -> if wanted.Contains name then lookups else [])
        |> List.distinct
        |> List.sort
        |> List.map (fun index ->
            let lookup = list + u16 (list + 2 + 2 * index)
            let kind = u16 lookup

            let subtables =
                [| for index in 0 .. u16 (lookup + 4) - 1 -> lookup + u16 (lookup + 6 + 2 * index) |]

            if kind = extension && subtables.Length > 0 then
                struct (u16 (subtables[0] + 2), subtables |> Array.map (fun at -> at + u32 (at + 4)))
            else
                struct (kind, subtables))
        |> List.toArray

    let cache =
        ConcurrentDictionary<struct (bool * string * Set<string>), struct (int * int[])[]>()

    let find isPosition table script wanted =
        cache.GetOrAdd(
            struct (isPosition, script, wanted),
            fun _ -> lookups (if isPosition then 9 else 7) table script wanted
        )

    let substitute kind subtable (glyphs: ResizeArray<ShapedGlyph>) index =
        let glyph = glyphs[index]
        let covered = coverage (subtable + u16 (subtable + 2)) glyph.Glyph

        if covered < 0 then
            false
        else
            match kind with
            | 1 ->
                let next =
                    if u16 subtable = 1 then
                        (glyph.Glyph + i16 (subtable + 4)) &&& 0xFFFF
                    else
                        u16 (subtable + 6 + 2 * covered)

                glyphs[index] <- { glyph with Glyph = next }
                true
            | 2 ->
                let sequence = subtable + u16 (subtable + 6 + 2 * covered)
                glyphs.RemoveAt index

                for item in 0 .. u16 sequence - 1 do
                    glyphs.Insert(
                        index + item,
                        { glyph with
                            Glyph = u16 (sequence + 2 + 2 * item) }
                    )

                true
            | 4 ->
                let set = subtable + u16 (subtable + 6 + 2 * covered)
                let mutable choice, found = 0, false

                while not found && choice < u16 set do
                    let ligature = set + u16 (set + 2 + 2 * choice)
                    let parts = u16 (ligature + 2)

                    let mutable matches = index + parts <= glyphs.Count
                    let mutable part = 1

                    while matches && part < parts do
                        matches <- glyphs[index + part].Glyph = u16 (ligature + 4 + 2 * (part - 1))
                        part <- part + 1

                    if matches then
                        glyphs[index] <- { glyph with Glyph = u16 ligature }
                        glyphs.RemoveRange(index + 1, parts - 1)
                        found <- true

                    choice <- choice + 1

                found
            | _ -> false

    let bits (value: int) =
        Numerics.BitOperations.PopCount(uint32 value)

    /// The horizontal advance in an adjustment, of which `format` says what it holds.
    let advanceIn at format =
        if format &&& 4 <> 0 then
            i16 (at + 2 * bits (format &&& 3))
        else
            0

    /// How much to move two glyphs closer, if the subtable knows them.
    let pair subtable first second =
        let covered = coverage (subtable + u16 (subtable + 2)) first

        if covered < 0 then
            ValueNone
        else
            let format1, format2 = u16 (subtable + 4), u16 (subtable + 6)
            let size = 2 * (bits format1 + bits format2)

            if u16 subtable = 1 then
                let set = subtable + u16 (subtable + 10 + 2 * covered)
                let mutable low, high, found = 0, u16 set - 1, ValueNone

                while low <= high do
                    let middle = (low + high) / 2
                    let at = set + 2 + middle * (2 + size)
                    let value = u16 at

                    if second < value then
                        high <- middle - 1
                    elif second > value then
                        low <- middle + 1
                    else
                        found <- ValueSome(advanceIn (at + 2) format1)
                        low <- high + 1

                found
            else
                let class1 = classOf (subtable + u16 (subtable + 8)) first
                let class2 = classOf (subtable + u16 (subtable + 10)) second
                let at = subtable + 16 + (class1 * u16 (subtable + 14) + class2) * size
                ValueSome(advanceIn at format1)

    /// Where a mark goes over a base, from the origin of the base.
    let attach subtable basis mark =
        let markAt = coverage (subtable + u16 (subtable + 2)) mark
        let baseAt = coverage (subtable + u16 (subtable + 4)) basis

        if markAt < 0 || baseAt < 0 then
            ValueNone
        else
            let marks, bases = subtable + u16 (subtable + 8), subtable + u16 (subtable + 10)
            let record = marks + 2 + 4 * markAt
            let anchor = u16 (bases + 2 + 2 * (baseAt * u16 (subtable + 6) + u16 record))

            if anchor = 0 then
                ValueNone
            else
                let from, target = marks + u16 (record + 2), bases + anchor
                ValueSome(struct (i16 (target + 2) - i16 (from + 2), i16 (target + 4) - i16 (from + 4)))

    /// The older table of pairs, sorted by both glyphs.
    let oldPair first second =
        match kern with
        | Some table when u16 table = 0 && u16 (table + 2) > 0 && u16 (table + 8) >>> 8 = 0 ->
            let wanted = (int64 first <<< 16) ||| int64 second
            let mutable low, high, found = 0, u16 (table + 10) - 1, 0

            while low <= high do
                let middle = (low + high) / 2
                let at = table + 18 + 6 * middle
                let value = (int64 (u16 at) <<< 16) ||| int64 (u16 (at + 2))

                if wanted < value then
                    high <- middle - 1
                elif wanted > value then
                    low <- middle + 1
                else
                    found <- i16 (at + 4)
                    low <- high + 1

            found
        | _ -> 0

    /// The features the font has, like `smcp` for small capitals.
    member _.Features: string list =
        [ for table in Option.toList gsub @ Option.toList gpos do
              yield! features table "latn" |> List.map fst ]
        |> List.distinct

    member internal _.Substitute(script: string, wanted: Set<string>, glyphs: ResizeArray<ShapedGlyph>) =
        gsub
        |> Option.iter (fun table ->
            for struct (kind, subtables) in find false table script wanted do
                let mutable index = 0

                while index < glyphs.Count do
                    subtables
                    |> Array.exists (fun subtable -> substitute kind subtable glyphs index)
                    |> ignore

                    index <- index + 1)

    member internal _.Position(script: string, wanted: Set<string>, glyphs: ResizeArray<ShapedGlyph>) =
        let hasPairs =
            match gpos with
            | Some table -> features table script |> List.exists (fun (name, _) -> name = "kern")
            | None -> false

        if not hasPairs && wanted.Contains "kern" then
            for index in 0 .. glyphs.Count - 2 do
                let first = glyphs[index]

                glyphs[index] <-
                    { first with
                        Advance = first.Advance + oldPair first.Glyph glyphs[index + 1].Glyph }

        match gpos with
        | None -> ()
        | Some table ->
            for struct (kind, subtables) in find true table script wanted do
                match kind with
                | 2 ->
                    for index in 0 .. glyphs.Count - 2 do
                        let first, second = glyphs[index], glyphs[index + 1]
                        let mutable at = 0

                        while at < subtables.Length do
                            match pair subtables[at] first.Glyph second.Glyph with
                            | ValueSome change ->
                                glyphs[index] <-
                                    { first with
                                        Advance = first.Advance + change }

                                at <- subtables.Length
                            | ValueNone -> at <- at + 1
                | 4 ->
                    for index in 1 .. glyphs.Count - 1 do
                        // The base is the last glyph before that takes room.
                        let mutable basis = index - 1

                        while basis > 0 && glyphs[basis].Advance = 0 do
                            basis <- basis - 1

                        let mark = glyphs[index]

                        subtables
                        |> Array.tryPick (fun subtable ->
                            match attach subtable glyphs[basis].Glyph mark.Glyph with
                            | ValueSome place -> Some place
                            | ValueNone -> None)
                        |> Option.iter (fun struct (x, y) ->
                            let mutable between = 0

                            for item in basis .. index - 1 do
                                between <- between + glyphs[item].Advance

                            glyphs[index] <-
                                { mark with
                                    OffsetX = x - between
                                    OffsetY = y
                                    Advance = 0 })
                | _ -> ()
