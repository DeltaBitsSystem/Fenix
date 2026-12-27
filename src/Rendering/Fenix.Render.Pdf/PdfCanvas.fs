namespace Fenix.Render.Pdf

open System
open System.Collections.Generic
open System.Numerics
open System.Text
open Fenix.Core
open Fenix.Fonts
open Fenix.Render

/// What the pages of a document share: fonts, images and transparencies are written once.
[<Sealed>]
type internal PdfResources(file: PdfFile) =
    let fonts = Dictionary<string, struct (string * int * Dictionary<int, string>)>()
    let images = Dictionary<ImageData, string * int>(HashIdentity.Reference)
    let states = Dictionary<string, string * int>()
    let shadings = ResizeArray<string * int>()

    member _.Font(resource: string) =
        match fonts.TryGetValue resource with
        | true, struct (name, _, used) -> name, used
        | _ ->
            let name, used = $"F{fonts.Count + 1}", Dictionary<int, string>()
            fonts[resource] <- struct (name, file.Reserve(), used)
            name, used

    member _.State(entries: string) =
        match states.TryGetValue entries with
        | true, (name, _) -> name
        | _ ->
            let name = $"G{states.Count + 1}"
            states[entries] <- (name, file.Add $"<< /Type /ExtGState {entries} >>")
            name

    member _.Shading(body: string) =
        let name = $"S{shadings.Count + 1}"
        shadings.Add(name, file.Add body)
        name

    member _.Image(image: ImageData) =
        match images.TryGetValue image with
        | true, (name, _) -> name
        | _ ->
            let count = image.Width * image.Height

            let colors, alphas =
                Array.zeroCreate<byte> (3 * count), Array.zeroCreate<byte> count

            for index in 0 .. count - 1 do
                Array.blit image.Pixels (4 * index) colors (3 * index) 3
                alphas[index] <- image.Pixels[4 * index + 3]

            let size =
                $"/Type /XObject /Subtype /Image /Width {image.Width} /Height {image.Height} /BitsPerComponent 8"

            let mask = file.AddStream($"{size} /ColorSpace /DeviceGray", alphas)
            let id = file.AddStream($"{size} /ColorSpace /DeviceRGB /SMask {mask} 0 R", colors)
            let name = $"I{images.Count + 1}"
            images[image] <- (name, id)
            name

    /// The dictionary every page points to.
    member _.Dictionary =
        let entries kind (items: seq<string * int>) =
            let items = items |> Seq.map (fun (name, id) -> $"/{name} {id} 0 R")
            $"/{kind} << {String.Join(' ', items)} >>"

        String.Join(
            ' ',
            [ "<<"
              entries "Font" (fonts.Values |> Seq.map (fun struct (name, id, _) -> name, id))
              entries "ExtGState" states.Values
              entries "Shading" shadings
              entries "XObject" images.Values
              ">>" ]
        )

    /// Writes the fonts, each with only the glyphs the document used.
    member _.WriteFonts() =
        for KeyValue(resource, struct (_, id, used)) in fonts do
            let face = FontLibrary.load resource
            let font = face.Font.Value
            let scale (units: int) = units * 1000 / font.UnitsPerEm

            let name =
                let letters = face.Family |> String.filter Char.IsAsciiLetterOrDigit

                let bold, italic =
                    (if face.Bold then "Bold" else ""), (if face.Italic then "Italic" else "")

                $"FENIXA+{letters}-{bold}{italic}{id}"

            let bytes = font.Subset used.Keys
            let program = file.AddStream($"/Length1 {bytes.Length}", bytes)
            let left, bottom, right, top = font.Bounds

            let descriptor =
                file.Add(
                    $"<< /Type /FontDescriptor /FontName /{name} /Flags {if font.ItalicAngle <> 0.0 then 68 else 4} "
                    + $"/FontBBox [{scale left} {scale bottom} {scale right} {scale top}] "
                    + $"/ItalicAngle {Pdf.number (float32 font.ItalicAngle)} /Ascent {scale font.Ascender} "
                    + $"/Descent {scale font.Descender} /CapHeight {scale font.Ascender} /StemV 80 "
                    + $"/FontFile2 {program} 0 R >>"
                )

            let glyphs = used |> Seq.sortBy _.Key |> Seq.toList

            let widths =
                glyphs
                |> List.map (fun pair ->
                    let width = float32 (font.Advance pair.Key) * 1000f / float32 font.UnitsPerEm
                    $"{pair.Key} [{Pdf.number width}]")

            let descendant =
                file.Add(
                    $"<< /Type /Font /Subtype /CIDFontType2 /BaseFont /{name} "
                    + "/CIDSystemInfo << /Registry (Adobe) /Ordering (Identity) /Supplement 0 >> "
                    + $"/FontDescriptor {descriptor} 0 R /CIDToGIDMap /Identity /W [{String.Join(' ', widths)}] >>"
                )

            // From glyphs back to characters, so text can be searched and copied.
            let characters =
                glyphs
                |> List.filter (fun pair -> pair.Value <> "")
                |> List.map (fun pair ->
                    let code = Encoding.BigEndianUnicode.GetBytes pair.Value
                    $"<{pair.Key:X4}> <{Convert.ToHexString code}>")
                |> List.chunkBySize 100
                |> List.map (fun lines -> $"{lines.Length} beginbfchar\n{String.Join('\n', lines)}\nendbfchar")

            let map =
                "/CIDInit /ProcSet findresource begin 12 dict begin begincmap\n"
                + "/CIDSystemInfo << /Registry (Adobe) /Ordering (UCS) /Supplement 0 >> def\n"
                + "/CMapName /Adobe-Identity-UCS def /CMapType 2 def\n"
                + "1 begincodespacerange <0000> <FFFF> endcodespacerange\n"
                + String.Join('\n', characters)
                + "\nendcmap CMapName currentdict /CMap defineresource pop end end"

            let unicode = file.AddStream("", Encoding.ASCII.GetBytes map)

            file.Write(
                id,
                $"<< /Type /Font /Subtype /Type0 /BaseFont /{name} /Encoding /Identity-H "
                + $"/DescendantFonts [{descendant} 0 R] /ToUnicode {unicode} 0 R >>"
            )

/// Draws one page. Shapes stay shapes and text stays text. Shadows and blurs, which PDF does not have, are left out.
[<Sealed>]
type internal PdfCanvas(resources: PdfResources, page: Rect) =
    let content = StringBuilder()
    /// Transparency of the layers around what is drawn; one entry for each saved state.
    let opacities = Stack<float32>([ 1f ])

    let emit (text: string) =
        content.Append(text).Append('\n') |> ignore

    let push opacity =
        emit "q"
        opacities.Push opacity

    let pop () =
        if opacities.Count > 1 then
            emit "Q"
            opacities.Pop() |> ignore

    let color (value: Color) =
        Pdf.numbers [ float32 value.R / 255f; float32 value.G / 255f; float32 value.B / 255f ]

    let transparency (alpha: byte) =
        let value = opacities.Peek() * float32 alpha / 255f
        let value = Pdf.number value
        let state = resources.State $"/ca {value} /CA {value}"
        emit $"/{state} gs"

    let rectangle (rect: Rect) =
        emit (Pdf.numbers [ rect.X; rect.Y; rect.Width; rect.Height ] + " re")

    let moveTo x y = emit (Pdf.numbers [ x; y ] + " m")
    let lineTo x y = emit (Pdf.numbers [ x; y ] + " l")

    let curveTo a b c d x y =
        emit (Pdf.numbers [ a; b; c; d; x; y ] + " c")

    /// An arc as curves of at most a quarter turn.
    let arc (center: Point) radiusX radiusY start sweep =
        let steps = max 1 (int (MathF.Ceiling(abs sweep / (MathF.PI / 2f) - 0.001f)))
        let step = sweep / float32 steps
        let reach = 4f / 3f * MathF.Tan(step / 4f)

        for index in 0 .. steps - 1 do
            let first = start + step * float32 index
            let last = first + step

            curveTo
                (center.X + radiusX * (cos first - reach * sin first))
                (center.Y + radiusY * (sin first + reach * cos first))
                (center.X + radiusX * (cos last + reach * sin last))
                (center.Y + radiusY * (sin last - reach * cos last))
                (center.X + radiusX * cos last)
                (center.Y + radiusY * sin last)

    let rounded (rect: Rect) radius =
        let radius = max 0f (min radius (min rect.Width rect.Height / 2f))

        if radius = 0f then
            rectangle rect
        else
            let quarter = MathF.PI / 2f

            let corner x y turn =
                arc { X = x; Y = y } radius radius (quarter * turn) quarter

            moveTo (rect.X + radius) rect.Y
            lineTo (rect.Right - radius) rect.Y
            corner (rect.Right - radius) (rect.Y + radius) 3f
            lineTo rect.Right (rect.Bottom - radius)
            corner (rect.Right - radius) (rect.Bottom - radius) 0f
            lineTo (rect.X + radius) rect.Bottom
            corner (rect.X + radius) (rect.Bottom - radius) 1f
            lineTo rect.X (rect.Y + radius)
            corner (rect.X + radius) (rect.Y + radius) 2f
            emit "h"

    let outline (path: Path) =
        let mutable current: Point = { X = 0f; Y = 0f }
        let mutable first = current
        let mutable isOpen = false

        for command in path.Commands do
            match command with
            | PathCommand.MoveTo point ->
                moveTo point.X point.Y
                current <- point
                first <- point
                isOpen <- true
            | PathCommand.LineTo point ->
                lineTo point.X point.Y
                current <- point
            | PathCommand.QuadraticTo(control, finish) ->
                let near (a: float32) (b: float32) = a + 2f / 3f * (b - a)

                curveTo
                    (near current.X control.X)
                    (near current.Y control.Y)
                    (near finish.X control.X)
                    (near finish.Y control.Y)
                    finish.X
                    finish.Y

                current <- finish
            | PathCommand.CubicTo(a, b, finish) ->
                curveTo a.X a.Y b.X b.Y finish.X finish.Y
                current <- finish
            | PathCommand.ArcTo(center, radiusX, radiusY, start, sweep) ->
                let x, y = center.X + radiusX * cos start, center.Y + radiusY * sin start

                if isOpen then
                    lineTo x y
                else
                    moveTo x y
                    first <- { X = x; Y = y }
                    isOpen <- true

                arc center radiusX radiusY start sweep

                current <-
                    { X = center.X + radiusX * cos (start + sweep)
                      Y = center.Y + radiusY * sin (start + sweep) }
            | PathCommand.Close ->
                emit "h"
                current <- first

    let fill draw operator (style: FillStyle) =
        transparency style.Color.A
        emit (color style.Color + " rg")
        draw ()
        emit operator

    let stroke draw (style: StrokeStyle) =
        if style.Width > 0f then
            transparency style.Color.A
            emit (color style.Color + " RG")
            emit (Pdf.number style.Width + " w")
            draw ()
            emit "S"

    /// Strokes of boxes go inside them, as on screen.
    let boxStroke (rect: Rect) radius (style: StrokeStyle) =
        let inset = style.Width / 2f

        let inner: Rect =
            { X = rect.X + inset
              Y = rect.Y + inset
              Width = max 0f (rect.Width - style.Width)
              Height = max 0f (rect.Height - style.Width) }

        stroke (fun () -> rounded inner (max 0f (radius - inset))) style

    let box rect radius fillStyle strokeStyle =
        fillStyle |> Option.iter (fill (fun () -> rounded rect radius) "f")
        strokeStyle |> Option.iter (boxStroke rect radius)

    let gradient draw (bounds: Rect) (value: LinearGradient) =
        let stops = value.Stops |> Array.sortBy _.Offset

        if stops.Length > 0 then
            let start, finish = PathGradient.axis bounds value.Direction

            let blend (a: GradientStop) (b: GradientStop) =
                $"<< /FunctionType 2 /Domain [0 1] /C0 [{color a.Color}] /C1 [{color b.Color}] /N 1 >>"

            let first, last = stops[0], stops[stops.Length - 1]

            let all =
                Array.concat [ [| { first with Offset = 0f } |]; stops; [| { last with Offset = 1f } |] ]
                |> Array.pairwise
                |> Array.filter (fun (a, b) -> b.Offset > a.Offset)

            let functions = String.Join(' ', all |> Array.map (fun (a, b) -> blend a b))

            let limits =
                all[.. all.Length - 2] |> Array.map (fun (_, b) -> b.Offset) |> Array.toList

            let encode = String.Join(' ', all |> Array.map (fun _ -> "0 1"))

            let name =
                resources.Shading(
                    $"<< /ShadingType 2 /ColorSpace /DeviceRGB /Extend [true true] "
                    + $"/Coords [{Pdf.numbers [ start.X; start.Y; finish.X; finish.Y ]}] "
                    + $"/Function << /FunctionType 3 /Domain [0 1] /Functions [{functions}] "
                    + $"/Bounds [{Pdf.numbers limits}] /Encode [{encode}] >> >>"
                )

            emit "q"
            transparency (byte (stops |> Array.averageBy (fun stop -> float32 stop.Color.A)))
            draw ()
            emit $"W n /{name} sh"
            emit "Q"

    let rule (path: Path) =
        match path.FillRule with
        | NonZero -> ""
        | EvenOdd -> "*"

    let drawPath path fillStyle strokeStyle (options: PathStrokeOptions) =
        fillStyle |> Option.iter (fill (fun () -> outline path) ("f" + rule path))

        strokeStyle
        |> Option.iter (fun style ->
            let join =
                match options.Join with
                | LineJoin.Miter -> 0
                | LineJoin.Round -> 1
                | LineJoin.Bevel -> 2

            let cap =
                match options.Cap with
                | LineCap.Butt -> 0
                | LineCap.Round -> 1
                | LineCap.Square -> 2

            emit "q"
            emit $"{join} j {cap} J {Pdf.number options.MiterLimit} M"

            options.DashPattern
            |> Option.iter (fun pattern ->
                emit $"[{Pdf.numbers (List.ofArray pattern)}] {Pdf.number options.DashOffset} d")

            stroke (fun () -> outline path) style
            emit "Q")

    let face (style: TextStyle) =
        let resource = BundledFonts.resolve style.FontFamily style.Bold style.Italic
        resource, BundledFonts.load resource

    member _.Content = content.ToString()

    interface IGlyphCanvas with
        member _.DrawGlyphs(run, origin, value) =
            let font = (FontLibrary.load run.Face).Font.Value
            let name, used = resources.Font run.Face
            let perEm = float32 font.UnitsPerEm
            transparency value.A
            emit (color value + " rg")
            emit $"BT /{name} {Pdf.number run.Size} Tf"
            let line = StringBuilder()
            let mutable pen, height = 0f, Single.NaN

            let flush () =
                if line.Length > 0 then
                    emit $"[{line}] TJ"
                    line.Clear() |> ignore

            for index in 0 .. run.Glyphs.Length - 1 do
                let glyph, place = run.Glyphs[index], run.Places[index]

                match used.TryGetValue glyph with
                | true, text when text <> "" -> ()
                | _ -> used[glyph] <- run.Texts[index]

                if place.Y <> height then
                    flush ()
                    // The page grows downwards, so letters are turned back up.
                    emit $"1 0 0 -1 {Pdf.numbers [ origin.X + place.X; origin.Y + place.Y ]} Tm"
                    pen <- place.X
                    height <- place.Y

                // Thousandths of the size, to the left.
                let shift = (pen - place.X) * 1000f / run.Size

                if abs shift > 0.05f then
                    line.Append(Pdf.number shift) |> ignore
                    pen <- place.X

                line.Append('<').Append(glyph.ToString "X4").Append('>') |> ignore
                pen <- pen + float32 (font.Advance glyph) * run.Size / perEm

            flush ()
            emit "ET"

    interface IStyledPathCanvas with
        member _.DrawPathStroked(path, fillStyle, strokeStyle, options) =
            drawPath path fillStyle (Some strokeStyle) options

    interface IGradientPathCanvas with
        member _.DrawPathGradient(path, value, strokeStyle) =
            gradient (fun () -> outline path) path.Bounds value
            drawPath path None strokeStyle PathStrokeOptions.Default

    interface IPathClipCanvas with
        member _.PushClipPath path =
            push (opacities.Peek())
            outline path
            emit $"W{rule path} n"

    interface ICanvas with
        member _.Clear value =
            fill (fun () -> rectangle page) "f" { Color = value }

        member _.DrawRect(rect, fillStyle, strokeStyle) = box rect 0f fillStyle strokeStyle

        member _.DrawRoundedRect(rect, radius, fillStyle, strokeStyle) = box rect radius fillStyle strokeStyle

        member _.DrawLine(start, finish, style) =
            stroke
                (fun () ->
                    moveTo start.X start.Y
                    lineTo finish.X finish.Y)
                style

        member _.DrawText(text, position, style) =
            if not (String.IsNullOrEmpty text) then
                let resource, font = face style
                let name, used = resources.Font resource
                let codes = StringBuilder()

                for rune in text.EnumerateRunes() do
                    let glyph = font.Glyph rune.Value
                    used.TryAdd(glyph, rune.ToString()) |> ignore
                    codes.Append(glyph.ToString "X4") |> ignore

                transparency style.Color.A
                emit (color style.Color + " rg")
                // The page grows downwards, so letters are turned back up.
                emit $"BT /{name} {Pdf.number style.Size} Tf 1 0 0 -1 {Pdf.numbers [ position.X; position.Y ]} Tm"
                emit $"<{codes}> Tj ET"

        member _.MeasureText(text, style) =
            let _, font = face style
            let units = style.Size / float32 font.UnitsPerEm

            { Width = font.Width((if isNull text then "" else text), style.Size)
              Height = float32 (font.Ascender - font.Descender) * units
              Baseline = float32 font.Ascender * units }

        member this.DrawImage(image, rect) =
            (this :> ICanvas).DrawImage(image, rect, ImageOptions.Default)

        member _.DrawImage(ImageHandle image, rect, options) =
            if rect.Width > 0f && rect.Height > 0f && image.Width > 0 && image.Height > 0 then
                let source: Rect =
                    options.Source
                    |> Option.defaultValue
                        { X = 0f
                          Y = 0f
                          Width = float32 image.Width
                          Height = float32 image.Height }

                let across, down = rect.Width / source.Width, rect.Height / source.Height

                let across, down =
                    match options.Fit with
                    | ImageFit.Contain -> min across down, min across down
                    | ImageFit.Cover -> max across down, max across down
                    | ImageFit.ScaleDown -> min 1f (min across down), min 1f (min across down)
                    | ImageFit.Fill -> across, down

                let left = rect.X + (rect.Width - source.Width * across) / 2f - source.X * across
                let top = rect.Y + (rect.Height - source.Height * down) / 2f - source.Y * down
                let width, height = float32 image.Width * across, float32 image.Height * down
                emit "q"
                rounded rect options.CornerRadius
                emit "W n"
                transparency (byte (255f * max 0f (min 1f options.Opacity)))

                emit (
                    Pdf.numbers [ width; 0f; 0f; -height; left; top + height ]
                    + $" cm /{resources.Image image} Do"
                )

                emit "Q"

        member _.PushClip rect =
            push (opacities.Peek())
            rectangle rect
            emit "W n"

        member _.PopClip() = pop ()

        member _.PushTransform(matrix: Matrix3x2) =
            push (opacities.Peek())

            emit (
                Pdf.numbers [ matrix.M11; matrix.M12; matrix.M21; matrix.M22; matrix.M31; matrix.M32 ]
                + " cm"
            )

        member _.PopTransform() = pop ()

        member _.Save() =
            let depth = opacities.Count
            push (opacities.Peek())
            depth

        member _.RestoreTo depth =
            while opacities.Count > max 1 depth do
                pop ()

        member _.DrawRectGradient(rect, value, strokeStyle) =
            gradient (fun () -> rectangle rect) rect value
            box rect 0f None strokeStyle

        member _.DrawRoundedRectGradient(rect, radius, value, strokeStyle) =
            gradient (fun () -> rounded rect radius) rect value
            box rect radius None strokeStyle

        member _.DrawRectShadow(rect, _, fillStyle, strokeStyle) = box rect 0f fillStyle strokeStyle

        member _.DrawRoundedRectShadow(rect, radius, _, fillStyle, strokeStyle) = box rect radius fillStyle strokeStyle

        member _.DrawPath(path, fillStyle, strokeStyle) =
            drawPath path fillStyle strokeStyle PathStrokeOptions.Default

        member _.PushLayer options =
            push (opacities.Peek() * options.Opacity)

            options.Clip
            |> Option.iter (fun rect ->
                rectangle rect
                emit "W n")

        member _.PopLayer() = pop ()
