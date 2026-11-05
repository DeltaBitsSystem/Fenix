namespace Sample.Football

open System
open System.Buffers.Binary
open System.IO
open System.IO.Compression
open System.Text

/// Minimal PNG writer for headless captures. Keeping it dependency-free means the
/// engine sample can verify itself without pulling an imaging library into the stack.
module Png =
    let private crcTable =
        Array.init 256 (fun index ->
            let mutable value = uint32 index

            for _ in 0..7 do
                value <-
                    if (value &&& 1u) <> 0u then
                        0xEDB88320u ^^^ (value >>> 1)
                    else
                        value >>> 1

            value)

    let private crc32 (data: byte[]) =
        let mutable crc = 0xFFFFFFFFu

        for value in data do
            crc <- crcTable[int ((crc ^^^ uint32 value) &&& 0xFFu)] ^^^ (crc >>> 8)

        crc ^^^ 0xFFFFFFFFu

    let private writeUInt32BigEndian (stream: Stream) (value: uint32) =
        let buffer = Array.zeroCreate<byte> 4
        BinaryPrimitives.WriteUInt32BigEndian(buffer.AsSpan(), value)
        stream.Write(buffer, 0, buffer.Length)

    let private writeChunk (stream: Stream) (kind: string) (data: byte[]) =
        writeUInt32BigEndian stream (uint32 data.Length)
        let kindBytes = Encoding.ASCII.GetBytes kind
        stream.Write(kindBytes, 0, kindBytes.Length)
        stream.Write(data, 0, data.Length)
        let crcInput = Array.append kindBytes data
        writeUInt32BigEndian stream (crc32 crcInput)

    /// Writes top-down RGBA pixels exactly as WebGPU readback returns them.
    let write (path: string) (width: int) (height: int) (pixels: byte[]) =
        if pixels.Length <> width * height * 4 then
            invalidArg
                "pixels"
                $"Expected {width * height * 4} bytes for a {width}x{height} RGBA image, got {pixels.Length}."

        let rowBytes = width * 4
        let raw = Array.zeroCreate<byte> ((rowBytes + 1) * height)

        for y in 0 .. height - 1 do
            raw[y * (rowBytes + 1)] <- 0uy
            Buffer.BlockCopy(pixels, y * rowBytes, raw, y * (rowBytes + 1) + 1, rowBytes)

        use compressed = new MemoryStream()

        do
            use deflate = new ZLibStream(compressed, CompressionLevel.Fastest, true)
            deflate.Write(raw, 0, raw.Length)

        let header = Array.zeroCreate<byte> 13
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(0, 4), uint32 width)
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(4, 4), uint32 height)
        header[8] <- 8uy // bit depth
        header[9] <- 6uy // truecolour with alpha
        header[10] <- 0uy // deflate
        header[11] <- 0uy // adaptive filtering
        header[12] <- 0uy // no interlace

        let directory = Path.GetDirectoryName path

        if not (String.IsNullOrEmpty directory) then
            Directory.CreateDirectory directory |> ignore

        use stream = File.Create path
        stream.Write([| 137uy; 80uy; 78uy; 71uy; 13uy; 10uy; 26uy; 10uy |], 0, 8)
        writeChunk stream "IHDR" header
        writeChunk stream "IDAT" (compressed.ToArray())
        writeChunk stream "IEND" [||]
