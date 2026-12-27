#nowarn "9" "51"

namespace Fenix.Render.WebGPU

open System
open System.Collections.Generic
open System.IO
open System.Reflection
open System.Runtime.InteropServices
open Fenix.Core
open Fenix.Fonts
open Microsoft.FSharp.NativeInterop

/// Minimal FreeType binding. Only the structures needed by the glyph rasterizer are
/// declared; FreeType guarantees their published layout.
module internal FreeType =
    [<Struct; StructLayout(LayoutKind.Sequential)>]
    type Generic =
        { Data: nativeint
          Finalizer: nativeint }

    [<Struct; StructLayout(LayoutKind.Sequential)>]
    type BBox =
        { XMin: CLong
          YMin: CLong
          XMax: CLong
          YMax: CLong }

    [<Struct; StructLayout(LayoutKind.Sequential)>]
    type Vector = { X: CLong; Y: CLong }

    [<Struct; StructLayout(LayoutKind.Sequential)>]
    type Bitmap =
        { Rows: uint32
          Width: uint32
          Pitch: int32
          Buffer: nativeptr<byte>
          NumGrays: uint16
          PixelMode: byte
          PaletteMode: byte
          Palette: nativeint }

    [<Struct; StructLayout(LayoutKind.Sequential)>]
    type Outline =
        { NContours: uint16
          NPoints: uint16
          Points: nativeint
          Tags: nativeint
          Contours: nativeint
          Flags: int32 }

    [<Struct; StructLayout(LayoutKind.Sequential)>]
    type GlyphMetrics =
        { Width: CLong
          Height: CLong
          HoriBearingX: CLong
          HoriBearingY: CLong
          HoriAdvance: CLong
          VertBearingX: CLong
          VertBearingY: CLong
          VertAdvance: CLong }

    /// The prefix of FT_GlyphSlotRec through bitmap_top. Later fields are not read.
    [<Struct; StructLayout(LayoutKind.Sequential)>]
    type GlyphSlotRec =
        { Library: nativeint
          Face: nativeint
          Next: nativeint
          GlyphIndex: uint32
          Generic: Generic
          Metrics: GlyphMetrics
          LinearHoriAdvance: CLong
          LinearVertAdvance: CLong
          Advance: Vector
          Format: int32
          Bitmap: Bitmap
          BitmapLeft: int32
          BitmapTop: int32 }

    /// The prefix of FT_FaceRec through size. Family and style names are not used.
    [<Struct; StructLayout(LayoutKind.Sequential)>]
    type FaceRec =
        { NumFaces: CLong
          FaceIndex: CLong
          FaceFlags: CLong
          StyleFlags: CLong
          NumGlyphs: CLong
          FamilyName: nativeint
          StyleName: nativeint
          NumFixedSizes: int32
          AvailableSizes: nativeint
          NumCharmaps: int32
          Charmaps: nativeint
          Generic: Generic
          BBox: BBox
          UnitsPerEm: uint16
          Ascender: int16
          Descender: int16
          Height: int16
          MaxAdvanceWidth: int16
          MaxAdvanceHeight: int16
          UnderlinePosition: int16
          UnderlineThickness: int16
          Glyph: nativeptr<GlyphSlotRec>
          Size: nativeint }

    [<Literal>]
    let private LibraryName = "freetype"

    [<DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)>]
    extern int FT_Init_FreeType(nativeint& library)

    [<DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)>]
    extern int FT_Done_FreeType(nativeint library)

    [<DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)>]
    extern int FT_New_Face(
        nativeint library,
        [<MarshalAs(UnmanagedType.LPUTF8Str)>] string filepath,
        CLong faceIndex,
        nativeint& face
    )

    [<DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)>]
    extern int FT_New_Memory_Face(
        nativeint library,
        nativeint fileBase,
        CLong fileSize,
        CLong faceIndex,
        nativeint& face
    )

    [<DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)>]
    extern int FT_Done_Face(nativeint face)

    [<DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)>]
    extern int FT_Set_Pixel_Sizes(nativeint face, uint32 width, uint32 height)

    [<DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)>]
    extern int FT_Load_Char(nativeint face, CULong charCode, int32 loadFlags)

    [<DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)>]
    extern uint32 FT_Get_Char_Index(nativeint face, CULong charCode)

    [<DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)>]
    extern int FT_Get_Kerning(nativeint face, uint32 leftGlyph, uint32 rightGlyph, uint32 kernMode, Vector& vector)

    [<DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)>]
    extern int FT_Set_Char_Size(nativeint face, CLong width, CLong height, uint32 dpiAcross, uint32 dpiDown)

    [<DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)>]
    extern int FT_Load_Glyph(nativeint face, uint32 glyph, int32 loadFlags)

    [<DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)>]
    extern void FT_Set_Transform(nativeint face, nativeint matrix, Vector& delta)

    [<Literal>]
    let LoadDefault = 0

    [<Literal>]
    let LoadNoHinting = 2

    [<Literal>]
    let LoadNoBitmap = 8

    [<Literal>]
    let LoadRender = 4

    [<Literal>]
    let LoadTargetLight = 1 <<< 16

    [<Literal>]
    let KerningDefault = 0u

    let check code label =
        if code <> 0 then
            failwithf "FreeType %s failed with error %d." label code

    /// Creates one FreeType library. The out parameter is marshalled by reference, so the GC can
    /// never move the slot FreeType writes into while the call runs on another thread's heap.
    let createLibrary () =
        let mutable library = 0n
        check (FT_Init_FreeType(&library)) "FT_Init_FreeType"

        if library = 0n then
            failwith "FreeType FT_Init_FreeType returned no library."

        library

/// Fontconfig resolves family names and aliases (Arial -> Liberation Sans, for
/// example) exactly the way desktop applications expect.
module internal FontConfig =
    [<DllImport("fontconfig", CallingConvention = CallingConvention.Cdecl)>]
    extern int FcInit()

    [<DllImport("fontconfig", CallingConvention = CallingConvention.Cdecl)>]
    extern nativeint FcPatternCreate()

    [<DllImport("fontconfig", CallingConvention = CallingConvention.Cdecl)>]
    extern int FcPatternAddString(nativeint pattern, string name, string value)

    [<DllImport("fontconfig", CallingConvention = CallingConvention.Cdecl)>]
    extern int FcPatternAddInteger(nativeint pattern, string name, int value)

    [<DllImport("fontconfig", CallingConvention = CallingConvention.Cdecl)>]
    extern int FcConfigSubstitute(nativeint config, nativeint pattern, int kind)

    [<DllImport("fontconfig", CallingConvention = CallingConvention.Cdecl)>]
    extern void FcDefaultSubstitute(nativeint pattern)

    [<DllImport("fontconfig", CallingConvention = CallingConvention.Cdecl)>]
    extern nativeint FcFontMatch(nativeint config, nativeint pattern, int& result)

    [<DllImport("fontconfig", CallingConvention = CallingConvention.Cdecl)>]
    extern int FcPatternGetString(nativeint pattern, string name, int index, nativeint& value)

    [<DllImport("fontconfig", CallingConvention = CallingConvention.Cdecl)>]
    extern void FcPatternDestroy(nativeint pattern)

    [<Literal>]
    let Family = "family"

    [<Literal>]
    let Weight = "weight"

    [<Literal>]
    let Slant = "slant"

    [<Literal>]
    let File = "file"

    [<Literal>]
    let WeightRegular = 80

    [<Literal>]
    let WeightBold = 200

    [<Literal>]
    let SlantRoman = 0

    [<Literal>]
    let SlantItalic = 100

    let mutable private initialized = false
    let private gate = obj ()

    let private ensureInitialized () =
        if not initialized then
            if FcInit() <> 0 then
                initialized <- true

    /// Fontconfig's initialization and default configuration are process-global and not safe to
    /// race, so every query is serialized. Results are cached per `FontManager`.
    let tryResolve (family: string) (bold: bool) (italic: bool) : string option =
        lock gate (fun () ->
            try
                ensureInitialized ()

                if not initialized then
                    None
                else
                    let pattern = FcPatternCreate()

                    try
                        FcPatternAddString(pattern, Family, family) |> ignore

                        FcPatternAddInteger(pattern, Weight, (if bold then WeightBold else WeightRegular))
                        |> ignore

                        FcPatternAddInteger(pattern, Slant, (if italic then SlantItalic else SlantRoman))
                        |> ignore

                        FcConfigSubstitute(0n, pattern, 0) |> ignore
                        FcDefaultSubstitute pattern
                        let mutable result = 0
                        let matched = FcFontMatch(0n, pattern, &result)

                        if matched = 0n then
                            None
                        else
                            try
                                let mutable filePointer = 0n

                                if FcPatternGetString(matched, File, 0, &filePointer) = 0 && filePointer <> 0n then
                                    Some(Marshal.PtrToStringUTF8 filePointer)
                                else
                                    None
                            finally
                                FcPatternDestroy matched
                    finally
                        FcPatternDestroy pattern
            with
            | :? DllNotFoundException -> None
            | :? EntryPointNotFoundException -> None)

type internal FontSource =
    | Bundled of resourceName: string
    | SystemFile of path: string

module internal FontFiles =
    let private aliases =
        dict
            [ "arial", [ "liberation sans"; "dejavu sans" ]
              "helvetica", [ "liberation sans"; "dejavu sans" ]
              "segoe ui", [ "dejavu sans"; "liberation sans" ]
              "sf pro", [ "dejavu sans"; "liberation sans" ]
              "system-ui", [ "dejavu sans"; "liberation sans" ]
              "sans-serif", [ "dejavu sans"; "liberation sans" ]
              "monospace", [ "dejavu sans mono"; "liberation mono" ] ]

    let private normalize (value: string) =
        value.ToLowerInvariant().Replace(" ", "").Replace("-", "").Replace("_", "")

    let private fontDirectories () =
        let home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)

        [| "/usr/share/fonts"
           "/usr/local/share/fonts"
           Path.Combine(home, ".local/share/fonts")
           Path.Combine(home, ".fonts")
           "/System/Library/Fonts"
           "/Library/Fonts"
           Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Fonts") |]
        |> Array.filter Directory.Exists

    let private allFontFiles =
        lazy
            (fontDirectories ()
             |> Array.collect (fun directory ->
                 try
                     Directory.EnumerateFiles(directory, "*.*", SearchOption.AllDirectories)
                     |> Seq.filter (fun path ->
                         let extension = Path.GetExtension(path).ToLowerInvariant()
                         extension = ".ttf" || extension = ".otf" || extension = ".ttc")
                     |> Seq.toArray
                 with _ ->
                     [||])
             |> Array.distinct)

    let private score (family: string) (bold: bool) (italic: bool) (path: string) =
        let name = Path.GetFileNameWithoutExtension(path) |> normalize
        let wanted = normalize family

        let familyScore =
            if name.Contains wanted then
                120
            else
                match aliases.TryGetValue(family.ToLowerInvariant()) with
                | true, candidates ->
                    candidates
                    |> List.mapi (fun index candidate -> index, normalize candidate)
                    |> List.tryPick (fun (index, candidate) ->
                        if name.Contains candidate then
                            Some(120 - index * 10)
                        else
                            None)
                    |> Option.defaultValue 0
                | _ -> 0

        let boldScore =
            if bold then
                if name.Contains "bold" then 30
                elif name.Contains "semibold" then 20
                else -25
            else if name.Contains "bold" then
                -25
            else
                10

        let italicScore =
            if italic then
                if name.Contains "italic" || name.Contains "oblique" then
                    30
                else
                    -20
            else if name.Contains "italic" || name.Contains "oblique" then
                -20
            else
                10

        familyScore + boldScore + italicScore

    let private familyCandidates (family: string) =
        match
            family.Split([| ','; ';' |], StringSplitOptions.RemoveEmptyEntries ||| StringSplitOptions.TrimEntries)
            |> Array.toList
        with
        | [] -> [ family ]
        | candidates -> candidates

    let private tryCandidate (family: string) (bold: bool) (italic: bool) =
        match BundledFonts.tryResolve family bold italic with
        | Some resource -> Some(Bundled resource)
        | None ->
            match FontConfig.tryResolve family bold italic with
            | Some path when File.Exists path -> Some(SystemFile path)
            | _ -> None

    let resolve (family: string) (bold: bool) (italic: bool) : FontSource =
        let candidates = familyCandidates family

        match candidates |> List.tryPick (fun candidate -> tryCandidate candidate bold italic) with
        | Some source -> source
        | None ->
            let files = allFontFiles.Value

            let installed =
                candidates
                |> List.tryPick (fun candidate ->
                    if files.Length = 0 then
                        None
                    else
                        let path = files |> Array.maxBy (score candidate bold italic)

                        if score candidate bold italic path <= 0 then
                            None
                        else
                            Some(SystemFile path))

            match installed with
            | Some source -> source
            | None -> Bundled(BundledFonts.defaultResource bold italic)

type internal GlyphBitmap =
    { Index: uint32
      CharCode: int
      Width: int
      Height: int
      BearingX: int
      BearingY: int
      Advance: float32
      Pixels: byte[] }

module internal GlyphSlot =
    /// Copies the glyph that a face has just drawn.
    let read (face: nativeptr<FreeType.FaceRec>) charCode : GlyphBitmap =
        let slotRecord = NativePtr.read face |> fun value -> value.Glyph

        if NativePtr.toNativeInt slotRecord = 0n then
            failwith "FreeType returned no glyph slot."

        let slot = NativePtr.read slotRecord
        let bitmap = slot.Bitmap
        let width = int bitmap.Width
        let height = int bitmap.Rows
        let advance = float32 slot.Advance.X.Value / 64f

        let pixels =
            if width <= 0 || height <= 0 || NativePtr.toNativeInt bitmap.Buffer = 0n then
                Array.empty<byte>
            else
                let result = Array.zeroCreate<byte> (width * height)
                let pitch = int bitmap.Pitch

                for row in 0 .. height - 1 do
                    let sourceRow =
                        if pitch < 0 then
                            (height - 1 - row) * (-pitch)
                        else
                            row * pitch

                    Marshal.Copy(NativePtr.toNativeInt bitmap.Buffer + nativeint sourceRow, result, row * width, width)

                result

        { Index = slot.GlyphIndex
          CharCode = charCode
          Width = width
          Height = height
          BearingX = int slot.BitmapLeft
          BearingY = int slot.BitmapTop
          Advance = advance
          Pixels = pixels }

/// One face of `FontLibrary` that draws glyphs at any size, unhinted and at fractions of a pixel.
type internal GlyphSource(library: nativeint, source: Typeface) =
    let handle = GCHandle.Alloc(source.Bytes.Value, GCHandleType.Pinned)

    let face =
        let mutable address = 0n

        let code =
            FreeType.FT_New_Memory_Face(
                library,
                handle.AddrOfPinnedObject(),
                CLong(source.Bytes.Value.Length),
                CLong(source.Index),
                &address
            )

        if code <> 0 then
            handle.Free()

        FreeType.check code $"FT_New_Memory_Face({source.Key})"
        address

    let mutable size = 0

    /// `size` and `shift`, the part of a pixel to the right, are in 64ths of a pixel.
    member _.Draw(glyph: int, wanted: int, shift: int) : GlyphBitmap =
        if size <> wanted then
            FreeType.check (FreeType.FT_Set_Char_Size(face, CLong(0), CLong(wanted), 72u, 72u)) "FT_Set_Char_Size"
            size <- wanted

        let mutable delta: FreeType.Vector = { X = CLong(shift); Y = CLong(0) }
        FreeType.FT_Set_Transform(face, 0n, &delta)

        let code =
            FreeType.FT_Load_Glyph(
                face,
                uint32 glyph,
                FreeType.LoadRender ||| FreeType.LoadNoHinting ||| FreeType.LoadNoBitmap
            )

        FreeType.check code "FT_Load_Glyph"
        GlyphSlot.read (NativePtr.ofNativeInt face) glyph

    member _.Dispose() =
        FreeType.FT_Done_Face face |> ignore
        handle.Free()

/// One FreeType face at one pixel size. All members are called from the render thread.
type internal FontFace
    (id: int, library: nativeint, face: nativeptr<FreeType.FaceRec>, pixelSize: float32, memory: GCHandle option) =
    let glyphs = Dictionary<int, GlyphBitmap>()
    let faceRecord = NativePtr.read face

    let units =
        if faceRecord.UnitsPerEm = 0us then
            1000f
        else
            float32 faceRecord.UnitsPerEm

    let ascent = float32 faceRecord.Ascender * pixelSize / units
    let descent = -float32 faceRecord.Descender * pixelSize / units
    let lineHeight = float32 faceRecord.Height * pixelSize / units

    member _.Id = id
    member _.PixelSize = pixelSize
    member _.Ascent = ascent
    member _.Descent = descent
    member _.LineHeight = lineHeight
    member _.Face = face
    member _.Library = library

    member _.CharIndex(charCode: int) =
        FreeType.FT_Get_Char_Index(NativePtr.toNativeInt face, CULong(uint32 charCode))

    member _.Kerning(leftGlyph: uint32, rightGlyph: uint32) =
        let mutable vector = Unchecked.defaultof<FreeType.Vector>

        if
            FreeType.FT_Get_Kerning(NativePtr.toNativeInt face, leftGlyph, rightGlyph, FreeType.KerningDefault, &vector) = 0
        then
            float32 vector.X.Value / 64f
        else
            0f

    member _.LoadGlyph(charCode: int) : GlyphBitmap =
        match glyphs.TryGetValue charCode with
        | true, glyph -> glyph
        | _ ->
            FreeType.check
                (FreeType.FT_Load_Char(
                    NativePtr.toNativeInt face,
                    CULong(uint32 charCode),
                    FreeType.LoadRender ||| FreeType.LoadTargetLight
                ))
                "FT_Load_Char"

            let glyph = GlyphSlot.read face charCode
            glyphs[charCode] <- glyph
            glyph

    member _.Dispose() =
        FreeType.FT_Done_Face(NativePtr.toNativeInt face) |> ignore
        memory |> Option.iter (fun handle -> handle.Free())

/// Resolves and caches FreeType faces for Fenix text styles. Each manager owns one FreeType
/// library and is used by one renderer thread; managers on different threads are independent.
type internal FontManager() =
    let mutable library = FreeType.createLibrary ()
    let faces = Dictionary<struct (string * int), FontFace>()
    let sources = Dictionary<struct (string * bool * bool), FontSource>()
    let glyphSources = Dictionary<string, GlyphSource>()
    let glyphSizes = Dictionary<struct (string * int), int>()
    let mutable nextId = 1

    let resolveSource (family: string) (bold: bool) (italic: bool) =
        let key = struct (family, bold, italic)

        match sources.TryGetValue key with
        | true, source -> source
        | _ ->
            let source = FontFiles.resolve family bold italic
            sources[key] <- source
            source

    let sourceKey source =
        match source with
        | Bundled resource -> "bundled:" + resource
        | SystemFile path -> "file:" + path

    member _.GlyphSource(key: string) : GlyphSource =
        match glyphSources.TryGetValue key with
        | true, source -> source
        | _ ->
            let source = GlyphSource(library, FontLibrary.load key)
            glyphSources[key] <- source
            source

    /// A number for a face at a size, apart from those of `GetFace`.
    member _.GlyphSizeId(key: string, size: int) : int =
        match glyphSizes.TryGetValue(struct (key, size)) with
        | true, id -> id
        | _ ->
            let id = nextId
            nextId <- nextId + 1
            glyphSizes[struct (key, size)] <- id
            id

    member _.GetFace(style: TextStyle, scale: float32) : FontFace =
        let pixelSize =
            max 1 (int (MathF.Round(style.Size * max 0.1f scale, MidpointRounding.AwayFromZero)))

        let source = resolveSource style.FontFamily style.Bold style.Italic
        let key = struct (sourceKey source, pixelSize)

        match faces.TryGetValue key with
        | true, face -> face
        | _ ->
            let mutable faceAddress = 0n
            let mutable memory = None

            try
                match source with
                | Bundled resource ->
                    let bytes = BundledFonts.read resource
                    let handle = GCHandle.Alloc(bytes, GCHandleType.Pinned)
                    memory <- Some handle

                    FreeType.check
                        (FreeType.FT_New_Memory_Face(
                            library,
                            handle.AddrOfPinnedObject(),
                            CLong(bytes.Length),
                            CLong(0),
                            &faceAddress
                        ))
                        $"FT_New_Memory_Face({resource})"
                | SystemFile path ->
                    FreeType.check (FreeType.FT_New_Face(library, path, CLong(0), &faceAddress)) $"FT_New_Face({path})"

                FreeType.check (FreeType.FT_Set_Pixel_Sizes(faceAddress, 0u, uint32 pixelSize)) "FT_Set_Pixel_Sizes"

                let id = nextId
                nextId <- nextId + 1

                let face =
                    new FontFace(
                        id,
                        library,
                        NativePtr.ofNativeInt<FreeType.FaceRec> faceAddress,
                        float32 pixelSize,
                        memory
                    )

                memory <- None
                faces[key] <- face
                face
            with _ ->
                if faceAddress <> 0n then
                    FreeType.FT_Done_Face faceAddress |> ignore

                memory |> Option.iter (fun handle -> handle.Free())
                reraise ()

    interface IDisposable with
        member _.Dispose() =
            for face in faces.Values do
                face.Dispose()

            faces.Clear()

            for source in glyphSources.Values do
                source.Dispose()

            glyphSources.Clear()

            if library <> 0n then
                FreeType.FT_Done_FreeType library |> ignore
                library <- 0n
