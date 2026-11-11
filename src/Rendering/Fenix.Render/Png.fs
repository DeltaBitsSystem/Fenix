namespace Fenix.Render

open System
open System.IO
open System.IO.Compression
open Fenix.Core

/// Minimal managed PNG decoder for the renderer asset path. It accepts 8-bit
/// non-interlaced grayscale, gray+alpha, RGB, RGBA and indexed images. The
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

    let private unfilter (compressed: byte[]) (width: int) (height: int) (channels: int) : Result<byte[], string> =
        let stride = width * channels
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
                        if column >= channels then
                            int result[rowOffset + column - channels]
                        else
                            0

                    let above = if row > 0 then int result[previousOffset + column] else 0

                    let aboveLeft =
                        if row > 0 && column >= channels then
                            int result[previousOffset + column - channels]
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
                    elif header.BitDepth <> 8 then
                        Error $"PNG bit depth {header.BitDepth} is not supported; only 8-bit images are accepted."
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

                            match unfilter pixels header.Width header.Height channels with
                            | Error message -> Error message
                            | Ok scanlines ->
                                let pixelCount = header.Width * header.Height
                                let output = Array.zeroCreate<byte> (pixelCount * 4)
                                let paletteData = palette |> Option.defaultValue Array.empty<byte>
                                let alphaData = transparency |> Option.defaultValue Array.empty<byte>

                                for index in 0 .. pixelCount - 1 do
                                    let source = index * channels
                                    let target = index * 4

                                    match header.ColorType with
                                    | 0 ->
                                        let gray = scanlines[source]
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
                                        let paletteIndex = int scanlines[source] * 3

                                        if paletteIndex + 2 >= paletteData.Length then
                                            failure <-
                                                Some "Indexed PNG references a palette entry outside the palette."
                                        else
                                            output[target] <- paletteData[paletteIndex]
                                            output[target + 1] <- paletteData[paletteIndex + 1]
                                            output[target + 2] <- paletteData[paletteIndex + 2]

                                            output[target + 3] <-
                                                if int scanlines[source] < alphaData.Length then
                                                    alphaData[int scanlines[source]]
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
