module Fenix.Render.Tests.UnitTests

open System
open System.IO
open System.IO.Compression
open Expecto
open Fenix.Core
open Fenix.Render

/// 20 by 12 pixels, half red and half blue, marked as taken with the camera on its side.
let private redAndBlue =
    "/9j/4AAQSkZJRgABAQAAAQABAAD/4QAiRXhpZgAATU0AKgAAAAgAAQESAAMAAAABAAYAAAAAAAD/2wBDAAYEBQYFBAYGBQYHBwYIChAKCgkJChQODwwQFxQYGBcUFhYaHSUfGhsjHBYWICwgIyYnKSopGR8tMC0oMCUoKSj/2wBDAQcHBwoIChMKChMoGhYaKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCj/wAARCAAMABQDASIAAhEBAxEB/8QAFgABAQEAAAAAAAAAAAAAAAAABgAE/8QAGhABAAEFAAAAAAAAAAAAAAAAAAEDBTWBsf/EABUBAQEAAAAAAAAAAAAAAAAAAAcE/8QAGxEAAgIDAQAAAAAAAAAAAAAAAAIBNQZysgf/2gAMAwEAAhEDEQA/AD45dshV1yCMcu2Qq65CvBbB9J6UQPQa1N45YxpIrA+f/9k="

let private redAndBlueProgressive =
    "/9j/4AAQSkZJRgABAQAAAQABAAD/4QAiRXhpZgAATU0AKgAAAAgAAQESAAMAAAABAAYAAAAAAAD/2wBDAAYEBQYFBAYGBQYHBwYIChAKCgkJChQODwwQFxQYGBcUFhYaHSUfGhsjHBYWICwgIyYnKSopGR8tMC0oMCUoKSj/2wBDAQcHBwoIChMKChMoGhYaKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCj/wgARCAAMABQDASIAAhEBAxEB/8QAFgABAQEAAAAAAAAAAAAAAAAABQAD/8QAFQEBAQAAAAAAAAAAAAAAAAAABgP/2gAMAwEAAhADEAAAATzUjaoMalY//8QAFxAAAwEAAAAAAAAAAAAAAAAAAAMzEP/aAAgBAQABBQIbTG0P/8QAGREAAQUAAAAAAAAAAAAAAAAAAQYQNHHB/9oACAEDAQE/AVBGF4W//8QAGREAAQUAAAAAAAAAAAAAAAAAAQUQNHHB/9oACAECAQE/AUKQa0N//8QAFhABAQEAAAAAAAAAAAAAAAAAARAA/9oACAEBAAY/As1n/8QAFBABAAAAAAAAAAAAAAAAAAAAIP/aAAgBAQABPyFSf//aAAwDAQACAAMAAAAQW+//xAAVEQEBAAAAAAAAAAAAAAAAAAAQof/aAAgBAwEBPxCWH//EABURAQEAAAAAAAAAAAAAAAAAABCh/9oACAECAQE/EKYf/8QAFxABAQEBAAAAAAAAAAAAAAAAsQEQAP/aAAgBAQABPxDgk0JM/9k="

let private linePath x0 y0 x1 y1 =
    let builder = PathBuilder()
    builder.MoveTo(x0, y0)
    builder.LineTo(x1, y1)
    builder.Build()

let private cornerPath (_: float32) =
    let builder = PathBuilder()
    builder.MoveTo(0f, 0f)
    builder.LineTo(100f, 0f)
    builder.LineTo(100f, 100f)
    builder.Build()

let private maxX (mesh: PathMesh) =
    mesh.Vertices |> Array.map (fun v -> v.Px) |> Array.max

let private minX (mesh: PathMesh) =
    mesh.Vertices |> Array.map (fun v -> v.Px) |> Array.min

let private rgba (r: byte) (g: byte) (b: byte) (a: byte) =
    { Width = 1
      Height = 1
      Pixels = [| r; g; b; a |] }

let private image width height (pixels: byte[]) =
    { Width = width
      Height = height
      Pixels = pixels }

let private crcTable =
    let table = Array.zeroCreate<uint32> 256

    for n in 0..255 do
        let mutable c = uint32 n

        for _ in 0..7 do
            c <-
                if c &&& 1u <> 0u then
                    0xEDB88320u ^^^ (c >>> 1)
                else
                    c >>> 1

        table[n] <- c

    table

let private crc32 (data: byte[]) =
    let mutable crc = 0xFFFFFFFFu

    for value in data do
        crc <- crcTable[int ((crc ^^^ uint32 value) &&& 0xFFu)] ^^^ (crc >>> 8)

    crc ^^^ 0xFFFFFFFFu

let private be32 (value: uint32) =
    [| byte (value >>> 24); byte (value >>> 16); byte (value >>> 8); byte value |]

let private chunk (kind: string) (data: byte[]) =
    let typeBytes = Text.Encoding.ASCII.GetBytes kind

    Array.concat
        [ be32 (uint32 data.Length)
          typeBytes
          data
          be32 (crc32 (Array.append typeBytes data)) ]

let private pngBytes (width: int) (height: int) (colorType: byte) (channels: int) (pixels: byte[]) =
    let signature = [| 137uy; 80uy; 78uy; 71uy; 13uy; 10uy; 26uy; 10uy |]

    let header =
        Array.concat
            [ be32 (uint32 width)
              be32 (uint32 height)
              [| 8uy; colorType; 0uy; 0uy; 0uy |] ]

    let raw = ResizeArray<byte>()
    let stride = width * channels

    for row in 0 .. height - 1 do
        raw.Add 0uy
        raw.AddRange(Array.sub pixels (row * stride) stride)

    use compressed = new MemoryStream()

    (use zlib = new ZLibStream(compressed, CompressionLevel.Optimal, true)
     zlib.Write(raw.ToArray(), 0, raw.Count))

    Array.concat
        [ signature
          chunk "IHDR" header
          chunk "IDAT" (compressed.ToArray())
          chunk "IEND" Array.empty ]

/// Packed-depth PNG: `scanlines` are already byte-aligned row bytes without filter bytes.
let private packedPng
    (width: int)
    (height: int)
    (bitDepth: byte)
    (colorType: byte)
    (extraChunks: (string * byte[]) list)
    (scanlines: byte[] list)
    =
    let signature = [| 137uy; 80uy; 78uy; 71uy; 13uy; 10uy; 26uy; 10uy |]

    let header =
        Array.concat
            [ be32 (uint32 width)
              be32 (uint32 height)
              [| bitDepth; colorType; 0uy; 0uy; 0uy |] ]

    let raw = ResizeArray<byte>()

    for row in scanlines do
        raw.Add 0uy
        raw.AddRange row

    use compressed = new MemoryStream()

    (use zlib = new ZLibStream(compressed, CompressionLevel.Optimal, true)
     zlib.Write(raw.ToArray(), 0, raw.Count))

    Array.concat
        [ signature
          chunk "IHDR" header
          yield! extraChunks |> List.map (fun (kind, data) -> chunk kind data)
          chunk "IDAT" (compressed.ToArray())
          chunk "IEND" Array.empty ]

let tests =
    testList
        "Fenix.Render.Unit"
        [ testList
              "Png encode"
              [ test "encoded pixels decode back unchanged" {
                    let width, height = 37, 23
                    let random = Random(7)

                    let pixels =
                        Array.init (width * height * 4) (fun index ->
                            if index % 97 = 0 then
                                byte (random.Next 256)
                            else
                                byte ((index / 4 / width) * 11))

                    match Png.decode (Png.encode width height pixels) with
                    | Ok image ->
                        Expect.equal (image.Width, image.Height) (width, height) "Size"
                        Expect.equal image.Pixels pixels "Pixels survive the round trip"
                    | Error message -> failtest message
                }

                test "encode rejects incomplete frames" {
                    Expect.equal
                        (ImageFile.size (Png.encode 3 1 (Array.zeroCreate 12)))
                        (Some(struct (3, 1)))
                        "Its size alone"

                    Expect.throws (fun () -> Png.encode 2 2 [| 0uy |] |> ignore) "Short buffer"
                } ]
          testList
              "RenderStats"
              [ testCase "Empty stats satisfy the documented invariants" (fun _ ->
                    let stats = RenderStats.Empty
                    Expect.equal stats.FrameNumber 0L "frame"
                    Expect.equal stats.DrawCalls 0 "draws"
                    Expect.equal stats.Instances 0 "instances"
                    Expect.equal stats.UploadBytes 0L "upload"
                    Expect.equal stats.GlyphAtlasPages 0 "pages"
                    Expect.isTrue (stats.EstimatedGpuBytes >= 0L) "GPU bytes are non-negative") ]

          testList
              "Png"
              [ testCase "Decodes an RGBA fixture to tightly packed pixels" (fun _ ->
                    let pixels =
                        [| 255uy
                           0uy
                           0uy
                           255uy
                           0uy
                           255uy
                           0uy
                           128uy
                           0uy
                           0uy
                           255uy
                           255uy
                           255uy
                           255uy
                           255uy
                           0uy |]

                    let bytes = pngBytes 2 2 6uy 4 pixels

                    match Png.decode bytes with
                    | Error message -> failtest message
                    | Ok decoded ->
                        Expect.equal decoded.Width 2 "width"
                        Expect.equal decoded.Height 2 "height"
                        Expect.equal decoded.Pixels pixels "pixels")

                testCase "Decodes an RGB fixture and expands alpha" (fun _ ->
                    let bytes = pngBytes 1 2 2uy 3 [| 10uy; 20uy; 30uy; 40uy; 50uy; 60uy |]

                    match Png.decode bytes with
                    | Error message -> failtest message
                    | Ok decoded ->
                        Expect.equal
                            decoded.Pixels
                            [| 10uy; 20uy; 30uy; 255uy; 40uy; 50uy; 60uy; 255uy |]
                            "RGB expansion")

                testCase "Decodes grayscale and gray-alpha fixtures" (fun _ ->
                    match Png.decode (pngBytes 2 1 0uy 1 [| 12uy; 200uy |]) with
                    | Error message -> failtest message
                    | Ok decoded ->
                        Expect.equal decoded.Pixels [| 12uy; 12uy; 12uy; 255uy; 200uy; 200uy; 200uy; 255uy |] "gray"

                    match Png.decode (pngBytes 1 1 4uy 2 [| 10uy; 90uy |]) with
                    | Error message -> failtest message
                    | Ok decoded -> Expect.equal decoded.Pixels [| 10uy; 10uy; 10uy; 90uy |] "gray alpha")

                testCase "Decodes 4-bit indexed and 1-bit grayscale fixtures" (fun _ ->
                    let palette = [| 255uy; 0uy; 0uy; 0uy; 255uy; 0uy |]

                    let bytes =
                        packedPng 3 2 4uy 3uy [ "PLTE", palette ] [ [| 0x01uy; 0x00uy |]; [| 0x10uy; 0x10uy |] ]

                    match Png.decode bytes with
                    | Error message -> failtest message
                    | Ok decoded ->
                        Expect.equal
                            decoded.Pixels
                            [| 255uy
                               0uy
                               0uy
                               255uy
                               0uy
                               255uy
                               0uy
                               255uy
                               255uy
                               0uy
                               0uy
                               255uy
                               0uy
                               255uy
                               0uy
                               255uy
                               255uy
                               0uy
                               0uy
                               255uy
                               0uy
                               255uy
                               0uy
                               255uy |]
                            "4-bit indices expand to palette colours"

                    match Png.decode (packedPng 8 1 1uy 0uy [] [ [| 0xAAuy |] ]) with
                    | Error message -> failtest message
                    | Ok decoded ->
                        Expect.equal
                            decoded.Pixels
                            [| 255uy
                               255uy
                               255uy
                               255uy
                               0uy
                               0uy
                               0uy
                               255uy
                               255uy
                               255uy
                               255uy
                               255uy
                               0uy
                               0uy
                               0uy
                               255uy
                               255uy
                               255uy
                               255uy
                               255uy
                               0uy
                               0uy
                               0uy
                               255uy
                               255uy
                               255uy
                               255uy
                               255uy
                               0uy
                               0uy
                               0uy
                               255uy |]
                            "1-bit grey becomes black and white")

                testCase "Rejects data without a PNG signature" (fun _ ->
                    match Png.decode [| 1uy; 2uy; 3uy |] with
                    | Error _ -> ()
                    | Ok _ -> failtest "Invalid data must not decode") ]

          testList
              "Jpeg"
              [ for name, data in [ "baseline", redAndBlue; "progressive", redAndBlueProgressive ] do
                    yield
                        testCase $"A {name} photo comes out upright, with its colours" (fun _ ->
                            let bytes = Convert.FromBase64String data

                            match ImageFile.decode bytes with
                            | Error message -> failtest message
                            | Ok image ->
                                // It was taken lying down: red to the left is red above once it is turned.
                                Expect.equal (image.Width, image.Height) (12, 20) "Turned"
                                Expect.equal (ImageFile.size bytes) (Some(struct (12, 20))) "Its size without decoding"

                                let near x y (r, g, b) =
                                    let at = (y * image.Width + x) * 4
                                    let pixel = [ for channel in 0..2 -> int image.Pixels[at + channel] ]

                                    for found, wanted in List.zip pixel [ r; g; b ] do
                                        Expect.isLessThan
                                            (abs (found - wanted))
                                            12
                                            $"The colour at {x}, {y}: %A{pixel}"

                                near 6 3 (255, 40, 40)
                                near 6 17 (30, 60, 220))

                yield
                    testCase "Damaged data is an error, never an exception" (fun _ ->
                        let random = Random 7

                        for data in [ redAndBlue; redAndBlueProgressive ] do
                            let bytes = Convert.FromBase64String data

                            for _ in 1..2000 do
                                let damaged = Array.copy bytes

                                for _ in 1..3 do
                                    damaged[random.Next damaged.Length] <- byte (random.Next 256)

                                // A size that is not true would ask for a lot of memory.
                                match Jpeg.size damaged with
                                | Some struct (width, height) when width * height > 1_000_000 -> ()
                                | _ ->
                                    ImageFile.decode (Array.truncate (random.Next(2, damaged.Length)) damaged)
                                    |> ignore) ]

          testList
              "ImageCache"
              [ testCase "A hundred images stay under the byte budget" (fun _ ->
                    let cache = ImageCache(64L * 1024L * 1024L)
                    let pixels = Array.create (64 * 64 * 4) 255uy

                    for index in 1..100 do
                        cache.Add($"image-{index}", 1L, image 64 64 pixels) |> ignore

                    let stats = cache.Stats
                    Expect.equal stats.Entries 100 "entries"
                    Expect.isTrue (stats.Bytes <= 64L * 1024L * 1024L) "byte budget")

                testCase "LRU eviction preserves pinned entries" (fun _ ->
                    let cache = ImageCache(32L * 1024L)
                    let pixels = Array.create (16 * 16 * 4) 255uy
                    cache.Add("pinned", 1L, image 16 16 pixels) |> ignore
                    cache.Pin "pinned"

                    for index in 1..20 do
                        cache.Add($"other-{index}", 1L, image 16 16 pixels) |> ignore

                    Expect.isSome (cache.TryGet("pinned", 1L)) "pinned entry is retained"
                    Expect.isTrue (cache.Stats.Bytes >= 0L) "bytes are accounted")

                testCase "A changed version misses and reloads" (fun _ ->
                    let cache = ImageCache(1024L)
                    let pixels = Array.create (4 * 4 * 4) 255uy
                    cache.Add("asset", 1L, image 4 4 pixels) |> ignore
                    Expect.isSome (cache.TryGet("asset", 1L)) "hit"
                    Expect.isNone (cache.TryGet("asset", 2L)) "version miss") ]

          testList
              "PathTessellator"
              [ testCase "A rectangle fills to two triangles with the expected area" (fun _ ->
                    let path =
                        Path.Rectangle
                            { X = 0f
                              Y = 0f
                              Width = 100f
                              Height = 50f }

                    let mesh = PathTessellator.fill path 0.25f
                    Expect.equal mesh.TriangleCount 2 "triangles"

                    let area =
                        [ for index in 0..3 .. mesh.Indices.Length - 3 do
                              let a = mesh.Vertices[mesh.Indices[index]]
                              let b = mesh.Vertices[mesh.Indices[index + 1]]
                              let c = mesh.Vertices[mesh.Indices[index + 2]]

                              yield abs ((b.Px - a.Px) * (c.Py - a.Py) - (b.Py - a.Py) * (c.Px - a.Px)) * 0.5f ]
                        |> List.sum

                    Expect.isTrue (abs (area - 5000f) < 1f) $"area was {area}")

                testCase "Curves and arcs flatten into connected contours" (fun _ ->
                    let builder = PathBuilder()
                    builder.MoveTo(0f, 0f)
                    builder.CubicTo(0f, 50f, 50f, 50f, 50f, 0f)
                    builder.QuadraticTo(50f, -20f, 0f, 0f)
                    builder.ArcTo({ X = 25f; Y = 25f }, 10f, 10f, 0f, MathF.PI)
                    let path = builder.Build()
                    let contours = PathTessellator.flatten path 0.2f
                    Expect.isGreaterThan contours.Length 0 "contours"
                    Expect.isGreaterThan contours[0].Length 12 "curve points")

                testCase "Strokes expand lines into triangles" (fun _ ->
                    let builder = PathBuilder()
                    builder.MoveTo(0f, 0f)
                    builder.LineTo(100f, 0f)

                    let mesh =
                        PathTessellator.strokeWith PathStrokeOptions.Default (builder.Build()) 4f 0.25f

                    Expect.isGreaterThan mesh.TriangleCount 0 "stroke triangles")

                testCase "Butt caps add no geometry beyond the segment quad" (fun _ ->
                    let options =
                        { PathStrokeOptions.Default with
                            Cap = LineCap.Butt }

                    let mesh = PathTessellator.strokeWith options (linePath 0f 0f 100f 0f) 10f 0.25f
                    Expect.equal mesh.TriangleCount 2 "quad only"
                    Expect.equal (maxX mesh) 100f "no extension at the end"
                    Expect.equal (minX mesh) 0f "no extension at the start")

                testCase "Square caps extend by half the width" (fun _ ->
                    let options =
                        { PathStrokeOptions.Default with
                            Cap = LineCap.Square }

                    let mesh = PathTessellator.strokeWith options (linePath 0f 0f 100f 0f) 10f 0.25f
                    Expect.equal mesh.TriangleCount 6 "quad plus two cap quads"
                    Expect.isTrue (abs (maxX mesh - 105f) < 1e-3f) "end extension"
                    Expect.isTrue (abs (minX mesh + 5f) < 1e-3f) "start extension")

                testCase "Round caps add fans that stay within the cap radius" (fun _ ->
                    let options =
                        { PathStrokeOptions.Default with
                            Cap = LineCap.Round }

                    let mesh = PathTessellator.strokeWith options (linePath 0f 0f 100f 0f) 10f 0.25f
                    Expect.isGreaterThan mesh.TriangleCount 6 "fan triangles"
                    Expect.isTrue (maxX mesh > 104f && maxX mesh <= 105f + 1e-3f) "round extent"
                    Expect.isTrue (minX mesh < -4f && minX mesh >= -5f - 1e-3f) "round extent")

                testCase "Bevel joins add one triangle at the corner" (fun _ ->
                    let options =
                        { PathStrokeOptions.Default with
                            Join = LineJoin.Bevel
                            Cap = LineCap.Butt }

                    let mesh = PathTessellator.strokeWith options (cornerPath 90f) 10f 0.25f
                    Expect.equal mesh.TriangleCount 5 "two quads plus bevel")

                testCase "Miter joins extend to the miter tip within the limit" (fun _ ->
                    let options =
                        { PathStrokeOptions.Default with
                            Join = LineJoin.Miter
                            Cap = LineCap.Butt }

                    let mesh = PathTessellator.strokeWith options (cornerPath 90f) 10f 0.25f
                    Expect.equal mesh.TriangleCount 6 "two quads plus miter"
                    Expect.isTrue (abs (maxX mesh - 105f) < 1e-3f) "miter tip x"

                    Expect.isTrue
                        (mesh.Vertices
                         |> Array.exists (fun v -> abs (v.Px - 105f) < 1e-3f && abs (v.Py + 5f) < 1e-3f))
                        "miter tip")

                testCase "Miter joins beyond the limit fall back to bevel" (fun _ ->
                    let options =
                        { PathStrokeOptions.Default with
                            Join = LineJoin.Miter
                            Cap = LineCap.Butt
                            MiterLimit = 1.2f }

                    let mesh = PathTessellator.strokeWith options (cornerPath 90f) 10f 0.25f
                    Expect.equal mesh.TriangleCount 5 "bevel fallback"
                    Expect.isTrue (maxX mesh < 100.5f + 5f) "no tip")

                testCase "Round joins add a fan around the corner" (fun _ ->
                    let options =
                        { PathStrokeOptions.Default with
                            Join = LineJoin.Round
                            Cap = LineCap.Butt }

                    let mesh = PathTessellator.strokeWith options (cornerPath 90f) 10f 0.25f
                    Expect.isGreaterThan mesh.TriangleCount 5 "fan triangles"
                    Expect.isTrue (maxX mesh <= 105f + 1e-3f) "stays inside the miter")

                testCase "Collinear points add no join geometry" (fun _ ->
                    let builder = PathBuilder()
                    builder.MoveTo(0f, 0f)
                    builder.LineTo(50f, 0f)
                    builder.LineTo(100f, 0f)

                    let options =
                        { PathStrokeOptions.Default with
                            Cap = LineCap.Butt }

                    let mesh = PathTessellator.strokeWith options (builder.Build()) 10f 0.25f
                    Expect.equal mesh.TriangleCount 4 "two quads")

                testCase "A circle without an explicit PathCommand.MoveTo starts at its arc" (fun _ ->
                    let mesh = PathTessellator.fill (Path.Circle({ X = 20f; Y = 20f }, 16f)) 0.25f
                    Expect.isGreaterThan mesh.TriangleCount 0 "circle triangles"
                    Expect.isLessThan mesh.Vertices[0].Px 37f "first point is on the circle"
                    Expect.isGreaterThan mesh.Vertices[0].Px 3f "first point is on the circle")

                testCase "The mesh cache is bounded and reports hits" (fun _ ->
                    let cache = TessellationCache(8, 64L * 1024L)

                    for index in 1..100 do
                        let path =
                            Path.Rectangle
                                { X = 0f
                                  Y = 0f
                                  Width = float32 index
                                  Height = 10f }

                        cache.GetOrAdd(path, true, 0f, PathStrokeOptions.Default, 1f, 0.25f) |> ignore

                    let stats = cache.Stats
                    Expect.isLessThanOrEqual stats.Entries 8 "entry budget"
                    Expect.isGreaterThan stats.Misses 0L "misses"

                    let path =
                        Path.Rectangle
                            { X = 0f
                              Y = 0f
                              Width = 10f
                              Height = 10f }

                    cache.GetOrAdd(path, true, 0f, PathStrokeOptions.Default, 1f, 0.25f) |> ignore
                    cache.GetOrAdd(path, true, 0f, PathStrokeOptions.Default, 1f, 0.25f) |> ignore
                    Expect.isGreaterThan cache.Stats.Hits 0L "hits") ] ]
