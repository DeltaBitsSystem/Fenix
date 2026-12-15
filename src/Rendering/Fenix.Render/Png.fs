namespace Fenix.Render

open System
open System.IO
open System.IO.Compression
open Fenix.Core

/// Minimal managed PNG decoder for the renderer asset path. It accepts non-interlaced grayscale
/// (1, 2, 4 and 8 bits), indexed (1, 2, 4 and 8 bits), RGB, gray+alpha and RGBA images. The
/// result is always tightly packed RGBA8, the same representation as ImageData.
module Png =
    let private signature = [| 137uy; 80uy; 78uy; 71uy; 13uy; 10uy; 26uy; 10uy |]

    let private readUInt32 (data: byte[]) (offset: int) =
        (uint32 data[offset] <<< 24)
        ||| (uint32 data[offset + 1] <<< 16)
        ||| (uint32 data[offset + 2] <<< 8)
        ||| uint32 data[offset + 3]

    let private readChunkType (data: byte[]) (offset: int) =
        String(Array.init 4 (fun index -> char data[offset + index]))

    let private paeth (a: int) (b: int) (c: int) =
        let p = a + b - c
        let pa = abs (p - a)
        let pb = abs (p - b)
        let pc = abs (p - c)

        if pa <= pb && pa <= pc then a
        elif pb <= pc then b
        else c

    let private unfilter (compressed: byte[]) (stride: int) (height: int) (bpp: int) : Result<byte[], string> =
        let expected = (stride + 1) * height

        if stride <= 0 || height <= 0 then
            Error "PNG dimensions are invalid."
        elif compressed.Length < expected then
            Error $"PNG image data is truncated: expected {expected} bytes, received {compressed.Length}."
        else
            let result = Array.zeroCreate<byte> (stride * height)
            let mutable source = 0
            let mutable valid = true

            for row in 0 .. height - 1 do
                let filter = int compressed[source]
                source <- source + 1

                let rowOffset = row * stride
                let previousOffset = (row - 1) * stride

                for column in 0 .. stride - 1 do
                    let raw = int compressed[source + column]

                    let left =
                        if column >= bpp then
                            int result[rowOffset + column - bpp]
                        else
                            0

                    let above = if row > 0 then int result[previousOffset + column] else 0

                    let aboveLeft =
                        if row > 0 && column >= bpp then
                            int result[previousOffset + column - bpp]
                        else
                            0

                    let value =
                        match filter with
                        | 0 -> raw
                        | 1 -> raw + left
                        | 2 -> raw + above
                        | 3 -> raw + ((left + above) / 2)
                        | 4 -> raw + paeth left above aboveLeft
                        | _ ->
                            valid <- false
                            0

                    result[rowOffset + column] <- byte (value &&& 0xFF)

                source <- source + stride

            if valid then
                Ok result
            else
                Error "PNG uses an unknown scanline filter."

    type private Header =
        { Width: int
          Height: int
          BitDepth: int
          ColorType: int
          Interlace: int }

    let decode (bytes: byte[]) : Result<ImageData, string> =
        try
            if isNull bytes || bytes.Length < 8 then
                Error "PNG data is too short."
            elif not (Array.forall2 (=) (Array.sub bytes 0 8) signature) then
                Error "The data does not start with a PNG signature."
            else
                let mutable offset = 8
                let mutable header = None
                let mutable palette = None
                let mutable transparency = None
                let chunks = ResizeArray<byte[]>()
                let mutable failure = None

                while failure.IsNone && offset + 8 <= bytes.Length do
                    let length = int (readUInt32 bytes offset)

                    if length < 0 || offset + 12 + length > bytes.Length then
                        failure <- Some "PNG chunk length is outside the file."
                    else
                        let chunkType = readChunkType bytes (offset + 4)
                        let dataOffset = offset + 8
                        let data = Array.sub bytes dataOffset length

                        match chunkType with
                        | "IHDR" ->
                            if length < 13 then
                                failure <- Some "PNG IHDR chunk is truncated."
                            else
                                header <-
                                    Some
                                        { Width = int (readUInt32 data 0)
                                          Height = int (readUInt32 data 4)
                                          BitDepth = int data[8]
                                          ColorType = int data[9]
                                          Interlace = int data[12] }
                        | "PLTE" -> palette <- Some data
                        | "tRNS" -> transparency <- Some data
                        | "IDAT" -> chunks.Add data
                        | "IEND" -> offset <- bytes.Length
                        | _ -> ()

                        offset <- offset + 12 + length

                match failure, header with
                | Some message, _ -> Error message
                | None, None -> Error "PNG is missing its IHDR chunk."
                | None, Some header ->
                    if header.Width <= 0 || header.Height <= 0 then
                        Error "PNG dimensions are invalid."
                    elif
                        header.BitDepth <> 8
                        && not (
                            (header.ColorType = 0 || header.ColorType = 3)
                            && (header.BitDepth = 1 || header.BitDepth = 2 || header.BitDepth = 4)
                        )
                    then
                        Error $"PNG bit depth {header.BitDepth} is not supported for color type {header.ColorType}."
                    elif header.Interlace <> 0 then
                        Error "Interlaced PNG images are not supported."
                    elif chunks.Count = 0 then
                        Error "PNG contains no image data."
                    else
                        let channels, paletteIndexed =
                            match header.ColorType with
                            | 0 -> 1, false
                            | 2 -> 3, false
                            | 3 -> 1, true
                            | 4 -> 2, false
                            | 6 -> 4, false
                            | value -> -1, false

                        if channels < 0 then
                            Error $"PNG color type {header.ColorType} is not supported."
                        elif paletteIndexed && palette.IsNone then
                            Error "Indexed PNG is missing its palette."
                        else
                            use compressed = new MemoryStream()

                            for chunk in chunks do
                                compressed.Write(chunk, 0, chunk.Length)

                            compressed.Position <- 0L

                            use zlib = new ZLibStream(compressed, CompressionMode.Decompress)
                            use raw = new MemoryStream()
                            zlib.CopyTo raw
                            let pixels = raw.ToArray()
                            let bitsPerPixel = channels * header.BitDepth
                            let scanlineStride = (header.Width * bitsPerPixel + 7) / 8
                            let filterBytes = max 1 ((bitsPerPixel + 7) / 8)

                            match unfilter pixels scanlineStride header.Height filterBytes with
                            | Error message -> Error message
                            | Ok scanlines ->
                                let pixelCount = header.Width * header.Height
                                let output = Array.zeroCreate<byte> (pixelCount * 4)
                                let paletteData = palette |> Option.defaultValue (Array.empty<byte>)
                                let alphaData = transparency |> Option.defaultValue (Array.empty<byte>)

                                let mask = (1 <<< header.BitDepth) - 1

                                let sample (index: int) =
                                    if header.BitDepth = 8 then
                                        int scanlines[index]
                                    else
                                        let x = index % header.Width
                                        let y = index / header.Width
                                        let bit = x * header.BitDepth
                                        let value = int scanlines[y * scanlineStride + (bit / 8)]
                                        (value >>> (8 - header.BitDepth - (bit % 8))) &&& mask

                                let grayScale = if header.BitDepth = 8 then 1 else 255 / mask

                                for index in 0 .. pixelCount - 1 do
                                    let source = if header.BitDepth = 8 then index * channels else index

                                    let target = index * 4

                                    match header.ColorType with
                                    | 0 ->
                                        let gray = byte (sample source * grayScale)
                                        output[target] <- gray
                                        output[target + 1] <- gray
                                        output[target + 2] <- gray
                                        output[target + 3] <- 255uy
                                    | 2 ->
                                        output[target] <- scanlines[source]
                                        output[target + 1] <- scanlines[source + 1]
                                        output[target + 2] <- scanlines[source + 2]
                                        output[target + 3] <- 255uy
                                    | 3 ->
                                        let rawIndex = sample source
                                        let paletteIndex = rawIndex * 3

                                        if paletteIndex + 2 >= paletteData.Length then
                                            failure <-
                                                Some "Indexed PNG references a palette entry outside the palette."
                                        else
                                            output[target] <- paletteData[paletteIndex]
                                            output[target + 1] <- paletteData[paletteIndex + 1]
                                            output[target + 2] <- paletteData[paletteIndex + 2]

                                            output[target + 3] <-
                                                if rawIndex < alphaData.Length then
                                                    alphaData[rawIndex]
                                                else
                                                    255uy
                                    | 4 ->
                                        let gray = scanlines[source]
                                        output[target] <- gray
                                        output[target + 1] <- gray
                                        output[target + 2] <- gray
                                        output[target + 3] <- scanlines[source + 1]
                                    | _ ->
                                        output[target] <- scanlines[source]
                                        output[target + 1] <- scanlines[source + 1]
                                        output[target + 2] <- scanlines[source + 2]
                                        output[target + 3] <- scanlines[source + 3]

                                match failure with
                                | Some message -> Error message
                                | None ->
                                    Ok
                                        { Width = header.Width
                                          Height = header.Height
                                          Pixels = output }
        with
        | :? FormatException as error -> Error error.Message
        | :? IOException as error -> Error error.Message
        | :? InvalidOperationException as error -> Error error.Message

    let decodeFile (path: string) : Result<ImageData, string> =
        try
            if not (File.Exists path) then
                Error $"Image file '{path}' was not found."
            else
                decode (File.ReadAllBytes path)
        with error ->
            Error error.Message

    let private crcTable =
        Array.init 256 (fun n ->
            let mutable c = uint32 n

            for _ in 0..7 do
                c <-
                    if c &&& 1u <> 0u then
                        0xEDB88320u ^^^ (c >>> 1)
                    else
                        c >>> 1

            c)

    let private crc32 (data: byte[]) (offset: int) (count: int) =
        let mutable c = 0xFFFFFFFFu

        for i in offset .. offset + count - 1 do
            c <- crcTable.[int ((c ^^^ uint32 data.[i]) &&& 0xFFu)] ^^^ (c >>> 8)

        c ^^^ 0xFFFFFFFFu

    let private writeUInt32 (output: Stream) (value: uint32) =
        output.WriteByte(byte (value >>> 24))
        output.WriteByte(byte (value >>> 16))
        output.WriteByte(byte (value >>> 8))
        output.WriteByte(byte value)

    let private writeChunk (output: Stream) (kind: string) (data: byte[]) =
        writeUInt32 output (uint32 data.Length)
        let chunk = Array.append (Text.Encoding.ASCII.GetBytes kind) data
        output.Write(chunk, 0, chunk.Length)
        writeUInt32 output (crc32 chunk 0 chunk.Length)

    /// Encodes tightly packed RGBA8 pixels as a PNG. Each row uses the Up or
    /// None filter, whichever is cheaper, which compresses UI captures well.
    let encode (width: int) (height: int) (pixels: byte[]) : byte[] =
        if
            width <= 0
            || height <= 0
            || int64 pixels.Length <> int64 width * int64 height * 4L
        then
            invalidArg "pixels" "Expected a complete RGBA8 image."

        let stride = width * 4
        let filtered = Array.zeroCreate<byte> ((stride + 1) * height)

        for row in 0 .. height - 1 do
            let source = row * stride
            let target = row * (stride + 1)

            let upCost, noneCost =
                if row = 0 then
                    1, 0
                else
                    let mutable up = 0
                    let mutable none = 0

                    for column in 0 .. stride - 1 do
                        let value = int pixels.[source + column]
                        let delta = (value - int pixels.[source - stride + column]) &&& 0xFF
                        up <- up + min delta (256 - delta)
                        none <- none + min value (256 - value)

                    up, none

            if upCost < noneCost then
                filtered.[target] <- 2uy

                for column in 0 .. stride - 1 do
                    filtered.[target + 1 + column] <- pixels.[source + column] - pixels.[source - stride + column]
            else
                filtered.[target] <- 0uy
                Buffer.BlockCopy(pixels, source, filtered, target + 1, stride)

        use compressed = new MemoryStream()

        do
            use zlib = new ZLibStream(compressed, CompressionLevel.Optimal, true)
            zlib.Write(filtered, 0, filtered.Length)

        use output = new MemoryStream()
        output.Write(signature, 0, signature.Length)
        let header = Array.zeroCreate<byte> 13

        let put offset (value: int) =
            header.[offset] <- byte (value >>> 24)
            header.[offset + 1] <- byte (value >>> 16)
            header.[offset + 2] <- byte (value >>> 8)
            header.[offset + 3] <- byte value

        put 0 width
        put 4 height
        header.[8] <- 8uy
        header.[9] <- 6uy
        writeChunk output "IHDR" header
        writeChunk output "IDAT" (compressed.ToArray())
        writeChunk output "IEND" [||]
        output.ToArray()

    let encodeFile (path: string) (image: ImageData) =
        File.WriteAllBytes(path, encode image.Width image.Height image.Pixels)
