#nowarn "9" "51"

namespace Fenix.Render.WebGPU

open System
open System.Collections.Generic
open System.IO
open System.Runtime.InteropServices
open Fenix.Core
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
        { XMin: nativeint
          YMin: nativeint
          XMax: nativeint
          YMax: nativeint }

    [<Struct; StructLayout(LayoutKind.Sequential)>]
    type Vector = { X: nativeint; Y: nativeint }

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
        { Width: nativeint
          Height: nativeint
          HoriBearingX: nativeint
          HoriBearingY: nativeint
          HoriAdvance: nativeint
          VertBearingX: nativeint
          VertBearingY: nativeint
          VertAdvance: nativeint }

    /// The prefix of FT_GlyphSlotRec through bitmap_top. Later fields are not read.
    [<Struct; StructLayout(LayoutKind.Sequential)>]
    type GlyphSlotRec =
        { Library: nativeint
          Face: nativeint
          Next: nativeint
          GlyphIndex: uint32
          Padding0: uint32
          Generic: Generic
          Metrics: GlyphMetrics
          LinearHoriAdvance: nativeint
          LinearVertAdvance: nativeint
          Advance: Vector
          Format: int32
          Padding1: int32
          Bitmap: Bitmap
          BitmapLeft: int32
          BitmapTop: int32 }

    /// The prefix of FT_FaceRec through size. Family and style names are not used.
    [<Struct; StructLayout(LayoutKind.Sequential)>]
    type FaceRec =
        { NumFaces: nativeint
          FaceIndex: nativeint
          FaceFlags: nativeint
          StyleFlags: nativeint
          NumGlyphs: nativeint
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
    extern int FT_Init_FreeType(nativeint)

    [<DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)>]
    extern int FT_Done_FreeType(nativeint library)

    [<DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)>]
    extern int FT_New_Face(
        nativeint library,
        [<MarshalAs(UnmanagedType.LPUTF8Str)>] string filepath,
        int faceIndex,
        nativeint face
    )

    [<DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)>]
    extern int FT_Done_Face(nativeint face)

    [<DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)>]
    extern int FT_Set_Pixel_Sizes(nativeint face, uint32 width, uint32 height)

    [<DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)>]
    extern int FT_Load_Char(nativeint face, uint64 charCode, int32 loadFlags)

    [<DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)>]
    extern uint32 FT_Get_Char_Index(nativeint face, uint64 charCode)

    [<DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)>]
    extern int FT_Get_Kerning(nativeint face, uint32 leftGlyph, uint32 rightGlyph, uint32 kernMode, nativeint vector)

    [<Literal>]
    let LoadDefault = 0

    [<Literal>]
    let LoadRender = 4

    [<Literal>]
    let KerningDefault = 0u

    let check code label =
        if code <> 0 then
            failwithf "FreeType %s failed with error %d." label code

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
    extern nativeint FcFontMatch(nativeint config, nativeint pattern, nativeint result)

    [<DllImport("fontconfig", CallingConvention = CallingConvention.Cdecl)>]
    extern int FcPatternGetString(nativeint pattern, string name, int index, nativeint value)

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

    let private ensureInitialized () =
        if not initialized then
            if FcInit() <> 0 then
                initialized <- true

    let tryResolve (family: string) (bold: bool) (italic: bool) : string option =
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
                    let matched = FcFontMatch(0n, pattern, NativePtr.toNativeInt (&&result))

                    if matched = 0n then
                        None
                    else
                        try
                            let mutable filePointer = 0n

                            if
                                FcPatternGetString(matched, File, 0, NativePtr.toNativeInt (&&filePointer)) = 0
                                && filePointer <> 0n
                            then
                                Some(Marshal.PtrToStringUTF8 filePointer)
                            else
                                None
                        finally
                            FcPatternDestroy matched
                finally
                    FcPatternDestroy pattern
        with
        | :? DllNotFoundException -> None
        | :? EntryPointNotFoundException -> None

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

    let resolve (family: string) (bold: bool) (italic: bool) : string =
        match FontConfig.tryResolve family bold italic with
        | Some path when File.Exists path -> path
        | _ ->
            let files = allFontFiles.Value

            if files.Length = 0 then
                failwith "No TrueType or OpenType fonts were found on this system."

            files
            |> Array.maxBy (score family bold italic)
            |> fun path ->
                if score family bold italic path <= 0 then
                    // Keep the engine usable on minimal systems: fall back to the first font.
                    files[0]
                else
                    path

type internal GlyphBitmap =
    { Index: uint32
      CharCode: int
      Width: int
      Height: int
      BearingX: int
      BearingY: int
      Advance: float32
      Pixels: byte[] }

/// One FreeType face at one pixel size. All members are called from the render thread.
type internal FontFace(id: int, library: nativeint, face: nativeptr<FreeType.FaceRec>, pixelSize: float32) =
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
        FreeType.FT_Get_Char_Index(NativePtr.toNativeInt face, uint64 charCode)

    member _.Kerning(leftGlyph: uint32, rightGlyph: uint32) =
        let mutable vector = Unchecked.defaultof<FreeType.Vector>

        if
            FreeType.FT_Get_Kerning(
                NativePtr.toNativeInt face,
                leftGlyph,
                rightGlyph,
                FreeType.KerningDefault,
                NativePtr.toNativeInt (&&vector)
            ) = 0
        then
            float32 vector.X / 64f
        else
            0f

    member _.LoadGlyph(charCode: int) : GlyphBitmap =
        match glyphs.TryGetValue charCode with
        | true, glyph -> glyph
        | _ ->
            FreeType.check
                (FreeType.FT_Load_Char(NativePtr.toNativeInt face, uint64 charCode, FreeType.LoadRender))
                "FT_Load_Char"

            let slotRecord = NativePtr.read face |> fun value -> value.Glyph

            if NativePtr.toNativeInt slotRecord = 0n then
                failwith "FreeType returned no glyph slot."

            let slot = NativePtr.read slotRecord
            let bitmap = slot.Bitmap
            let width = int bitmap.Width
            let height = int bitmap.Rows
            let advance = float32 slot.Advance.X / 64f

            let pixels =
                if width <= 0 || height <= 0 || NativePtr.toNativeInt bitmap.Buffer = 0n then
                    Array.empty<byte>
                else
                    let result = Array.zeroCreate<byte> (width * height)
                    let pitch = int bitmap.Pitch
                    let rowBytes = width

                    for row in 0 .. height - 1 do
                        let sourceRow =
                            if pitch < 0 then
                                (height - 1 - row) * (-pitch)
                            else
                                row * pitch

                        Marshal.Copy(
                            NativePtr.toNativeInt bitmap.Buffer + nativeint sourceRow,
                            result,
                            row * rowBytes,
                            rowBytes
                        )

                    result

            let glyph =
                { Index = slot.GlyphIndex
                  CharCode = charCode
                  Width = width
                  Height = height
                  BearingX = int slot.BitmapLeft
                  BearingY = int slot.BitmapTop
                  Advance = advance
                  Pixels = pixels }

            glyphs[charCode] <- glyph
            glyph

/// Resolves and caches FreeType faces for Fenix text styles.
/// The cache is intentionally owned by one renderer thread.
type internal FontManager() =
    let mutable libraryPointer = 0n
    do FreeType.check (FreeType.FT_Init_FreeType(NativePtr.toNativeInt (&&libraryPointer))) "FT_Init_FreeType"
    let mutable library = libraryPointer
    let faces = Dictionary<struct (string * int), FontFace>()
    let paths = Dictionary<struct (string * bool * bool), string>()
    let mutable nextId = 1

    let resolvePath (family: string) (bold: bool) (italic: bool) =
        let key = struct (family, bold, italic)

        match paths.TryGetValue key with
        | true, path -> path
        | _ ->
            let path = FontFiles.resolve family bold italic
            paths[key] <- path
            path

    member _.GetFace(style: TextStyle, scale: float32) : FontFace =
        let pixelSize =
            max 1 (int (MathF.Round(style.Size * max 0.1f scale, MidpointRounding.AwayFromZero)))

        let path = resolvePath style.FontFamily style.Bold style.Italic
        let key = struct (path, pixelSize)

        match faces.TryGetValue key with
        | true, face -> face
        | _ ->
            let mutable facePointer = NativePtr.nullPtr<FreeType.FaceRec>
            let faceAddress = NativePtr.toNativeInt (&&facePointer)

            FreeType.check (FreeType.FT_New_Face(library, path, 0, faceAddress)) $"FT_New_Face({path})"

            try
                FreeType.check
                    (FreeType.FT_Set_Pixel_Sizes(NativePtr.toNativeInt facePointer, 0u, uint32 pixelSize))
                    "FT_Set_Pixel_Sizes"

                let id = nextId
                nextId <- nextId + 1
                let face = new FontFace(id, library, facePointer, float32 pixelSize)
                faces[key] <- face
                face
            with _ ->
                FreeType.FT_Done_Face(NativePtr.toNativeInt facePointer) |> ignore
                reraise ()

    interface IDisposable with
        member _.Dispose() =
            for face in faces.Values do
                FreeType.FT_Done_Face(NativePtr.toNativeInt face.Face) |> ignore

            faces.Clear()

            if library <> 0n then
                FreeType.FT_Done_FreeType library |> ignore
                library <- 0n
