namespace Fenix.Fonts

open System
open System.Buffers.Binary
open System.Collections.Concurrent
open System.Collections.Generic
open System.IO
open System.Text

/// One style of a family. `Key` names it in glyph runs, and every renderer of the process finds it by it.
[<ReferenceEquality>]
type Typeface =
    {
        Key: string
        Family: string
        Bold: bool
        Italic: bool
        /// Its place in a collection of fonts; 0 in other files.
        Index: int
        Bytes: Lazy<byte[]>
        Font: Lazy<TrueTypeFont>
    }

/// The fonts a document can use: those of Fenix, those of the system and those the document brings. Only TrueType
/// outlines, which every renderer can draw and a PDF can embed.
module FontLibrary =
    let private face key family bold italic index (bytes: Lazy<byte[]>) =
        { Key = key
          Family = family
          Bold = bold
          Italic = italic
          Index = index
          Bytes = bytes
          Font =
            lazy
                (let data = bytes.Value
                 TrueTypeFont(data, List.item index (TrueTypeFont.Offsets data))) }

    let private bundled =
        [ for family, name in [ "Inter", "Inter"; "JetBrains Mono", "JetBrainsMono" ] do
              for bold, italic, style in
                  [ false, false, "Regular"
                    true, false, "Bold"
                    false, true, "Italic"
                    true, true, "BoldItalic" ] do
                  let key = $"Fenix.Fonts.{name}-{style}.ttf"
                  face key family bold italic 0 (lazy (BundledFonts.read key))
          for bold, style in [ false, "SemiBold"; true, "ExtraBold" ] do
              let key = $"Fenix.Fonts.BarlowCondensed-{style}.ttf"
              face key "Barlow Condensed" bold false 0 (lazy (BundledFonts.read key)) ]

    let private directories () =
        let home = Environment.GetFolderPath Environment.SpecialFolder.UserProfile
        let local = Environment.GetFolderPath Environment.SpecialFolder.LocalApplicationData
        let windows = Environment.GetFolderPath Environment.SpecialFolder.Windows

        [ "/usr/share/fonts"
          "/usr/local/share/fonts"
          "/system/fonts"
          "/System/Library/Fonts"
          "/Library/Fonts"
          if home <> "" then
              Path.Combine(home, ".local/share/fonts")
              Path.Combine(home, ".fonts")
              Path.Combine(home, "Library/Fonts")
          if windows <> "" then
              Path.Combine(windows, "Fonts")
              Path.Combine(local, "Microsoft/Windows/Fonts") ]
        |> List.filter Directory.Exists

    /// The family and style of the fonts of a file, from the few bytes that say them.
    let private describe (path: string) : (int * string * bool * bool) list =
        try
            use file = File.OpenRead path

            let read (at: int) length =
                let bytes = Array.zeroCreate<byte> length
                file.Position <- int64 (uint32 at)
                file.ReadExactly(bytes, 0, length)
                bytes

            let u16 (bytes: byte[]) at =
                int (BinaryPrimitives.ReadUInt16BigEndian(ReadOnlySpan(bytes, at, 2)))

            let u32 (bytes: byte[]) at =
                int (BinaryPrimitives.ReadUInt32BigEndian(ReadOnlySpan(bytes, at, 4)))

            let header = read 0 12

            let offsets =
                if Encoding.ASCII.GetString(header, 0, 4) = "ttcf" then
                    let count = u32 header 8
                    let places = read 12 (4 * count)
                    [ for index in 0 .. count - 1 -> u32 places (4 * index) ]
                else
                    [ 0 ]

            [ for index, offset in List.indexed offsets do
                  let count = u16 (read offset 12) 4
                  let directory = read (offset + 12) (16 * count)

                  let tables =
                      dict
                          [ for item in 0 .. count - 1 ->
                                Encoding.ASCII.GetString(directory, 16 * item, 4),
                                (u32 directory (16 * item + 8), u32 directory (16 * item + 12)) ]

                  if
                      tables.ContainsKey "glyf"
                      && tables.ContainsKey "name"
                      && tables.ContainsKey "cmap"
                  then
                      let names = tables["name"] ||> read
                      let strings = u16 names 4

                      let name wanted =
                          [ for item in 0 .. u16 names 2 - 1 do
                                let at = 6 + 12 * item

                                if u16 names (at + 6) = wanted && (u16 names at = 3 || u16 names at = 0) then
                                    let text =
                                        Encoding.BigEndianUnicode.GetString(
                                            names,
                                            strings + u16 names (at + 10),
                                            u16 names (at + 8)
                                        )

                                    // The name in English when there are several.
                                    (if u16 names (at + 4) = 0x409 then 0 else 1), text ]
                          |> List.sortBy fst
                          |> List.tryHead
                          |> Option.map snd

                      match name 1 with
                      | Some family when family <> "" && not (family.StartsWith '.') ->
                          let style = (name 2 |> Option.defaultValue "").ToLowerInvariant()
                          index, family, style.Contains "bold", (style.Contains "italic" || style.Contains "oblique")
                      | _ -> () ]
        with _ ->
            // A font that cannot be read is a font that is not there.
            []

    let private installed =
        lazy
            (directories ()
             |> Seq.collect (fun directory ->
                 try
                     Directory.GetFiles(directory, "*.tt?", SearchOption.AllDirectories)
                 with _ ->
                     [||])
             |> Seq.distinct
             |> Seq.sort
             |> Seq.toArray
             |> Array.Parallel.collect (fun path ->
                 let bytes = lazy (File.ReadAllBytes path)

                 [| for index, family, bold, italic in describe path ->
                        face $"file:{path}#{index}" family bold italic index bytes |])
             |> Array.toList)

    let private added = ConcurrentDictionary<string, Typeface>()
    let private byKey = ConcurrentDictionary<string, Typeface>()

    let private fold (name: string) = name.Trim().ToLowerInvariant()

    let private group (faces: Typeface list) =
        let families = Dictionary<string, Typeface list>()

        for name, faces in faces |> List.groupBy (fun face -> fold face.Family) do
            families[name] <- faces

        families

    let private bundledFamilies = lazy (group bundled)
    let private installedFamilies = lazy (group installed.Value)

    let private familyOf name =
        let name = fold name

        let brought =
            added.Values |> Seq.filter (fun face -> fold face.Family = name) |> List.ofSeq

        if not brought.IsEmpty then
            Some brought
        else
            match bundledFamilies.Value.TryGetValue name with
            | true, faces -> Some faces
            | _ ->
                match installedFamilies.Value.TryGetValue name with
                | true, faces -> Some faces
                | _ -> None

    let private nearest bold italic (faces: Typeface list) =
        faces
        |> List.minBy (fun face -> (if face.Bold <> bold then 1 else 0) + (if face.Italic <> italic then 2 else 0))

    let private remember face =
        byKey.TryAdd(face.Key, face) |> ignore
        face

    /// Adds a font for this process, like one that comes inside a document. It wins over an installed one.
    let add (family: string) (bold: bool) (italic: bool) (bytes: byte[]) =
        let name = Convert.ToHexString(Security.Cryptography.SHA256.HashData bytes, 0, 8)
        let key = $"added:{name}"
        added[key] <- remember (face key family bold italic 0 (lazy bytes))

    /// Families in alphabetical order. The first call reads the names of all the installed fonts.
    let families () : string list =
        [ yield! bundled; yield! added.Values; yield! installed.Value ]
        |> List.distinctBy (fun face -> fold face.Family)
        |> List.map _.Family
        |> List.sortBy fold

    let has (family: string) = (familyOf family).IsSome

    /// The face of a family closest to a style, or the usual substitute when the family is not here.
    let find (family: string) (bold: bool) (italic: bool) : Typeface =
        match familyOf family with
        | Some faces -> remember (nearest bold italic faces)
        | None ->
            let key = BundledFonts.resolve family bold italic
            remember (bundled |> List.find (fun face -> face.Key = key))

    /// The face with a key, or Inter if this process does not know it.
    let load (key: string) : Typeface =
        match byKey.TryGetValue key with
        | true, face -> face
        | _ ->
            bundled
            |> List.tryFind (fun face -> face.Key = key)
            |> Option.defaultWith (fun () ->
                installed.Value
                |> List.tryFind (fun face -> face.Key = key)
                |> Option.defaultValue bundled.Head)
            |> remember

    let private substitutes =
        ConcurrentDictionary<struct (int * bool * bool), Typeface option>()

    /// Families with many characters, looked at first so that a missing one does not read every font.
    let private broad =
        [ "Noto Sans"
          "DejaVu Sans"
          "Segoe UI"
          "Arial"
          "Segoe UI Symbol"
          "Noto Sans Symbols"
          "Noto Sans Symbols 2" ]

    /// A face that has a character the chosen one lacks.
    let substitute (code: int) (bold: bool) (italic: bool) : Typeface option =
        substitutes.GetOrAdd(
            struct (code, bold, italic),
            fun _ ->
                let has (face: Typeface) =
                    try
                        face.Font.Value.Glyph code <> 0
                    with _ ->
                        false

                seq {
                    for family in broad do
                        match familyOf family with
                        | Some faces -> nearest bold italic faces
                        | None -> ()

                    for faces in installedFamilies.Value.Values do
                        nearest bold italic faces
                }
                |> Seq.tryFind has
                |> Option.map remember
        )
