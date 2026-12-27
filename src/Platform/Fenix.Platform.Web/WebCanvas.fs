namespace Fenix.Platform.Web

open System
open System.Collections.Generic
open System.Globalization
open System.Numerics
open Fenix.Core
open Fenix.Fonts
open Fenix.Render

/// Writes a frame as one list of numbers and one of texts, which `draw` in fenix.js reads. Crossing to the page once a
/// frame costs much less than once a shape.
///
/// Text is measured here, from the fonts themselves, so views are laid out as on the desktop. The numbers of the commands
/// are those of `draw`.
[<Sealed>]
type internal WebCanvas
    (
        loadFont: int -> byte[] -> unit,
        loadGlyph: int -> string -> unit,
        loadImage: int -> ImageData -> unit,
        measure: int -> float32 -> string -> float32
    ) =
    let numbers = ResizeArray<float>()
    let texts = ResizeArray<string>()
    let textPlaces = Dictionary<string, int>(StringComparer.Ordinal)
    let fonts = Dictionary<string, struct (int * TrueTypeFont)>(StringComparer.Ordinal)
    let faces = Dictionary<struct (string * bool * bool), struct (int * TrueTypeFont)>()
    let images = Dictionary<ImageData, int>(HashIdentity.Reference)
    /// Widths the page measured, of texts with characters the bundled fonts do not have.
    let measured = Dictionary<struct (int * float32 * string), float32>()
    let glyphs = Dictionary<struct (string * int), int>()
    let mutable depth = 0

    let add (value: float32) = numbers.Add(float value)

    let code (value: int) = numbers.Add(float value)

    let color (value: Color) =
        numbers.Add(
            float (
                (uint32 value.R <<< 24)
                ||| (uint32 value.G <<< 16)
                ||| (uint32 value.B <<< 8)
                ||| uint32 value.A
            )
        )

    let point (value: Point) =
        add value.X
        add value.Y

    let box (rect: Rect) =
        add rect.X
        add rect.Y
        add rect.Width
        add rect.Height

    let hasArea (rect: Rect) = rect.Width > 0f && rect.Height > 0f

    let face (style: TextStyle) =
        let key = struct (style.FontFamily, style.Bold, style.Italic)

        match faces.TryGetValue key with
        | true, found -> found
        | _ ->
            let resource = BundledFonts.resolve style.FontFamily style.Bold style.Italic

            let found =
                match fonts.TryGetValue resource with
                | true, found -> found
                | _ ->
                    let found = struct (fonts.Count, BundledFonts.load resource)
                    loadFont fonts.Count (BundledFonts.read resource)
                    fonts[resource] <- found
                    found

            faces[key] <- found
            found

    let width (text: string) (style: TextStyle) =
        let struct (index, font) = face style

        if font.Has text then
            font.Width(text, style.Size)
        else
            let key = struct (index, style.Size, text)

            match measured.TryGetValue key with
            | true, found -> found
            | _ ->
                if measured.Count > 4000 then
                    measured.Clear()

                let found = measure index style.Size text
                measured[key] <- found
                found

    /// The outline of a glyph as the path of an SVG, in font units with y down. The page keeps it.
    let glyphId (font: TrueTypeFont) key glyph =
        match glyphs.TryGetValue(struct (key, glyph)) with
        | true, id -> id
        | _ ->
            let path = System.Text.StringBuilder()

            let put (letter: char) (values: float32 list) =
                path.Append letter |> ignore

                for value in values do
                    path.Append(value.ToString("0.##", CultureInfo.InvariantCulture)).Append ' '
                    |> ignore

            for step in font.Outline glyph do
                match step with
                | OutlineStep.Start(x, y) -> put 'M' [ x; -y ]
                | OutlineStep.Line(x, y) -> put 'L' [ x; -y ]
                | OutlineStep.Curve(controlX, controlY, x, y) -> put 'Q' [ controlX; -controlY; x; -y ]
                | OutlineStep.Finish -> put 'Z' []

            let id = if path.Length = 0 then 0 else glyphs.Count + 1

            if id > 0 then
                loadGlyph id (path.ToString())

            glyphs[struct (key, glyph)] <- id
            id

    let save () =
        depth <- depth + 1
        code 5

    let restore () =
        if depth > 0 then
            depth <- depth - 1
            code 6

    let fill (rect: Rect) radius (style: FillStyle) =
        code 1
        box rect
        add radius
        color style.Color

    let stroke (rect: Rect) radius (style: StrokeStyle) =
        if style.Width > 0f then
            code 2
            box rect
            add radius
            add style.Width
            color style.Color

    let shape (rect: Rect) radius fillStyle strokeStyle =
        if hasArea rect then
            fillStyle |> Option.iter (fill rect radius)
            strokeStyle |> Option.iter (stroke rect radius)

    let shadow (rect: Rect) radius (value: Shadow) =
        if hasArea rect && value.Color.A > 0uy then
            code 22

            box
                { X = rect.X + value.OffsetX - value.Spread
                  Y = rect.Y + value.OffsetY - value.Spread
                  Width = rect.Width + 2f * value.Spread
                  Height = rect.Height + 2f * value.Spread }

            add radius
            add value.Blur
            color value.Color

    let outline (path: Path) =
        code 10

        for command in path.Commands do
            match command with
            | PathCommand.MoveTo at ->
                code 11
                point at
            | PathCommand.LineTo at ->
                code 12
                point at
            | PathCommand.QuadraticTo(control, finish) ->
                code 13
                point control
                point finish
            | PathCommand.CubicTo(first, second, finish) ->
                code 14
                point first
                point second
                point finish
            | PathCommand.ArcTo(center, radiusX, radiusY, start, sweep) ->
                code 15
                point center
                add radiusX
                add radiusY
                add start
                add (start + sweep)
            | PathCommand.Close -> code 16

    let rule (path: Path) =
        match path.FillRule with
        | NonZero -> 0
        | EvenOdd -> 1

    /// Fills the current path.
    let gradient rule (bounds: Rect) (value: LinearGradient) =
        let start, finish = PathGradient.axis bounds value.Direction
        code 20
        code rule
        add start.X
        add start.Y
        add finish.X
        add finish.Y
        code value.Stops.Length

        for stop in value.Stops do
            add stop.Offset
            color stop.Color

    let shapeGradient (rect: Rect) radius value strokeStyle =
        if hasArea rect then
            let radius = max 0f (min radius (min rect.Width rect.Height / 2f))
            let quarter = MathF.PI / 2f

            let corner x y turn =
                PathCommand.ArcTo({ X = x; Y = y }, radius, radius, quarter * turn, quarter)

            outline (
                if radius > 0f then
                    Path.Create(
                        NonZero,
                        [ corner (rect.X + radius) (rect.Y + radius) 2f
                          corner (rect.Right - radius) (rect.Y + radius) 3f
                          corner (rect.Right - radius) (rect.Bottom - radius) 0f
                          corner (rect.X + radius) (rect.Bottom - radius) 1f
                          PathCommand.Close ]
                    )
                else
                    Path.Rectangle rect
            )

            gradient 0 rect value
            strokeStyle |> Option.iter (stroke rect radius)

    let strokePath (style: StrokeStyle) (options: PathStrokeOptions) =
        if style.Width > 0f then
            let dashes = options.DashPattern |> Option.defaultValue [||]
            code 18
            color style.Color
            add style.Width

            code (
                match options.Join with
                | LineJoin.Miter -> 0
                | LineJoin.Round -> 1
                | LineJoin.Bevel -> 2
            )

            code (
                match options.Cap with
                | LineCap.Butt -> 0
                | LineCap.Round -> 1
                | LineCap.Square -> 2
            )

            add options.MiterLimit
            add options.DashOffset
            code dashes.Length
            Array.iter add dashes

    let drawPath (path: Path) fillStyle strokeStyle options =
        if not path.IsEmpty then
            outline path

            fillStyle
            |> Option.iter (fun (style: FillStyle) ->
                code 17
                code (rule path)
                color style.Color)

            strokeStyle |> Option.iter (fun style -> strokePath style options)

    let mutable size: Size = { Width = 0f; Height = 0f }

    member _.Begin(scale: float32, logicalSize: Size) =
        numbers.Clear()
        texts.Clear()
        textPlaces.Clear()
        depth <- 0
        size <- logicalSize
        add scale

    member _.Numbers = numbers.ToArray()
    member _.Texts = texts.ToArray()

    interface IGlyphCanvas with
        member _.DrawGlyphs(run, origin, value) =
            let font = (FontLibrary.load run.Face).Font.Value

            let drawn =
                [| for index in 0 .. run.Glyphs.Length - 1 do
                       match glyphId font run.Face run.Glyphs[index] with
                       | 0 -> ()
                       | id -> struct (id, run.Places[index]) |]

            if drawn.Length > 0 then
                code 24
                color value
                add (run.Size / float32 font.UnitsPerEm)
                code drawn.Length

                for struct (id, place) in drawn do
                    code id
                    add (origin.X + place.X)
                    add (origin.Y + place.Y)

    interface IStyledPathCanvas with
        member _.DrawPathStroked(path, fillStyle, strokeStyle, options) =
            drawPath path fillStyle (Some strokeStyle) options

    interface IGradientPathCanvas with
        member _.DrawPathGradient(path, value, strokeStyle) =
            if not path.IsEmpty then
                outline path
                gradient (rule path) path.Bounds value

                strokeStyle
                |> Option.iter (fun style -> strokePath style PathStrokeOptions.Default)

    interface IPathClipCanvas with
        member _.PushClipPath path =
            save ()
            outline path
            code 19
            code (rule path)

    interface ICanvas with
        member _.Clear value =
            fill
                { X = 0f
                  Y = 0f
                  Width = size.Width
                  Height = size.Height }
                0f
                { Color = value }

        member _.DrawRect(rect, fillStyle, strokeStyle) = shape rect 0f fillStyle strokeStyle

        member _.DrawRoundedRect(rect, radius, fillStyle, strokeStyle) = shape rect radius fillStyle strokeStyle

        member _.DrawLine(start, finish, style) =
            if style.Width > 0f then
                code 3
                point start
                point finish
                add style.Width
                color style.Color

        member _.DrawText(text, position, style) =
            if not (String.IsNullOrEmpty text) then
                let struct (index, _) = face style

                let place =
                    match textPlaces.TryGetValue text with
                    | true, place -> place
                    | _ ->
                        texts.Add text
                        textPlaces[text] <- texts.Count - 1
                        texts.Count - 1

                code 4
                code place
                point position
                code index
                add style.Size
                color style.Color

        member _.MeasureText(text, style) =
            let struct (_, font) = face style
            let unit = style.Size / float32 font.UnitsPerEm

            { Width = (if String.IsNullOrEmpty text then 0f else width text style)
              Height = float32 (font.Ascender - font.Descender) * unit
              Baseline = float32 font.Ascender * unit }

        member this.DrawImage(image, rect) =
            (this :> ICanvas).DrawImage(image, rect, ImageOptions.Default)

        member _.DrawImage(ImageHandle image, rect, options) =
            if hasArea rect && image.Width > 0 && image.Height > 0 then
                let id =
                    match images.TryGetValue image with
                    | true, id -> id
                    | _ ->
                        let id = images.Count + 1
                        loadImage id image
                        images[image] <- id
                        id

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

                let width, height = source.Width * across, source.Height * down
                code 21
                code id
                box source
                box rect

                box
                    { X = rect.X + (rect.Width - width) / 2f
                      Y = rect.Y + (rect.Height - height) / 2f
                      Width = width
                      Height = height }

                add options.CornerRadius
                add (max 0f (min 1f options.Opacity))

        member _.PushClip rect =
            save ()
            code 7
            box rect

        member _.PopClip() = restore ()

        member _.PushTransform(matrix: Matrix3x2) =
            save ()
            code 8
            add matrix.M11
            add matrix.M12
            add matrix.M21
            add matrix.M22
            add matrix.M31
            add matrix.M32

        member _.PopTransform() = restore ()

        member _.Save() =
            let before = depth
            save ()
            before

        member _.RestoreTo before =
            while depth > max 0 before do
                restore ()

        member _.DrawRectGradient(rect, value, strokeStyle) = shapeGradient rect 0f value strokeStyle

        member _.DrawRoundedRectGradient(rect, radius, value, strokeStyle) =
            shapeGradient rect radius value strokeStyle

        member _.DrawRectShadow(rect, value, fillStyle, strokeStyle) =
            shadow rect 0f value
            shape rect 0f fillStyle strokeStyle

        member _.DrawRoundedRectShadow(rect, radius, value, fillStyle, strokeStyle) =
            shadow rect radius value
            shape rect radius fillStyle strokeStyle

        member _.DrawPath(path, fillStyle, strokeStyle) =
            drawPath path fillStyle strokeStyle PathStrokeOptions.Default

        /// The transparency goes to each thing of the layer and not to the layer as a whole. Blurs are left out.
        member _.PushLayer options =
            save ()

            options.Clip
            |> Option.iter (fun rect ->
                code 7
                box rect)

            code 23
            add (max 0f (min 1f options.Opacity))

            code (
                match options.BlendMode with
                | Normal -> 0
                | Additive -> 1
                | Multiply -> 2
                | Screen -> 3
            )

        member _.PopLayer() = restore ()
