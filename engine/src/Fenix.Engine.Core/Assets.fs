namespace Fenix.Engine.Core

open System
open System.Buffers.Binary
open System.IO
open System.IO.Compression
open System.Runtime.InteropServices
open System.Security.Cryptography
open System.Text
open System.Threading.Tasks

type AssetError =
    | AssetMissing of path: string
    | AssetHashMismatch of path: string * expected: string * actual: string
    | AssetUnsupported of path: string * found: string * expected: string
    | AssetInvalid of path: string * message: string

module AssetError =
    let describe error =
        match error with
        | AssetMissing path -> $"The asset '{path}' is missing."
        | AssetHashMismatch(path, expected, actual) ->
            $"The asset '{path}' does not match its manifest: expected SHA-256 {expected}, found {actual}."
        | AssetUnsupported(path, found, expected) -> $"The asset '{path}' is {found}; this build reads {expected}."
        | AssetInvalid(path, message) -> $"The asset '{path}' is invalid: {message}"

/// Bytes made smaller without losing any. What repeats in tables of numbers does so every so many bytes, so each
/// block may first put together the bytes of every row that stand in the same place, and keep only how they change.
/// Blocks are independent, and are read on every core.
module PackedBytes =
    [<Literal>]
    let private HeaderBytes = 16

    let private blockTarget = 1 <<< 20

    /// Nothing, columns together, columns together as differences.
    let private arrangements = 3uy

    let private arrange arrangement stride (source: ReadOnlySpan<byte>) (target: Span<byte>) =
        if arrangement = 0uy then
            source.CopyTo target
        else
            let rows = source.Length / stride
            let mutable at = 0

            for column in 0 .. stride - 1 do
                let mutable last = 0uy

                for row in 0 .. rows - 1 do
                    let value = source[row * stride + column]
                    target[at] <- if arrangement = 2uy then value - last else value
                    last <- value
                    at <- at + 1

            source.Slice(at).CopyTo(target.Slice at)

    let private restore arrangement stride (source: ReadOnlySpan<byte>) (target: Span<byte>) =
        if arrangement = 0uy then
            source.CopyTo target
        else
            let rows = source.Length / stride
            let mutable at = 0

            for column in 0 .. stride - 1 do
                let mutable last = 0uy

                for row in 0 .. rows - 1 do
                    last <- if arrangement = 2uy then last + source[at] else source[at]
                    target[row * stride + column] <- last
                    at <- at + 1

            source.Slice(at).CopyTo(target.Slice at)

    let private compress quality (source: byte[]) =
        let target =
            Array.zeroCreate<byte> (BrotliEncoder.GetMaxCompressedLength source.Length)

        let mutable written = 0

        if not (BrotliEncoder.TryCompress(ReadOnlySpan source, Span target, &written, quality, 24)) then
            failwith "Brotli did not fit in its own bound."

        target.AsSpan(0, written).ToArray()

    /// `stride` is the size of a row of the table the bytes are, or 1.
    let write (stride: int) (bytes: ReadOnlyMemory<byte>) : byte[] =
        if stride < 1 || stride > 65535 then
            invalidArg (nameof stride) $"A row is from 1 to 65535 bytes long, not {stride}."

        let blockBytes = max stride (blockTarget / stride * stride)
        let count = (bytes.Length + blockBytes - 1) / blockBytes
        let blocks = Array.zeroCreate<byte[]> count

        Parallel.For(
            0,
            count,
            fun index ->
                let start = index * blockBytes
                let source = bytes.Slice(start, min blockBytes (bytes.Length - start))

                let arranged =
                    Array.init (if stride = 1 then 1 else int arrangements) (fun arrangement ->
                        let target = Array.zeroCreate<byte> source.Length
                        arrange (byte arrangement) stride source.Span (Span target)
                        target)

                // A quick try says which arrangement deserves the slow one.
                let best =
                    if arranged.Length = 1 then
                        0
                    else
                        arranged
                        |> Array.mapi (fun arrangement candidate -> (compress 5 candidate).Length, arrangement)
                        |> Array.min
                        |> snd

                blocks[index] <- Array.append [| byte best |] (compress 11 arranged[best])
        )
        |> ignore

        let table = HeaderBytes + 4 * count
        let result = Array.zeroCreate<byte> (table + Array.sumBy Array.length blocks)
        let span = Span result
        BinaryPrimitives.WriteInt64LittleEndian(span, int64 bytes.Length)
        BinaryPrimitives.WriteInt32LittleEndian(span.Slice 8, blockBytes)
        BinaryPrimitives.WriteInt32LittleEndian(span.Slice 12, stride)
        let mutable at = table

        for index in 0 .. count - 1 do
            BinaryPrimitives.WriteInt32LittleEndian(span.Slice(HeaderBytes + 4 * index), blocks[index].Length)
            blocks[index].CopyTo(result, at)
            at <- at + blocks[index].Length

        result

    /// The size of the rows of `bytes`, or 1 when they do not look like a table: the one that packs a sample best.
    let guessStride (bytes: ReadOnlyMemory<byte>) =
        let sampleBytes = 1 <<< 16
        let samples = min 8 (bytes.Length / sampleBytes)

        let size stride =
            let mutable total = 0

            for sample in 0 .. samples - 1 do
                // Rows are counted from the start of the file, and so is the sample.
                let start =
                    int (int64 (bytes.Length - sampleBytes) * int64 sample / int64 samples) / stride
                    * stride

                let source = bytes.Slice(start, sampleBytes)
                let arranged = Array.zeroCreate<byte> sampleBytes

                total <-
                    total
                    + ([ for arrangement in (if stride = 1 then [ 0uy ] else [ 1uy; 2uy ]) ->
                             arrange arrangement stride source.Span (Span arranged)
                             (compress 5 arranged).Length ]
                       |> List.min)

            total

        if samples = 0 then
            1
        else
            [| 1; 2; 4; 6; 8; 12; 16; 20; 24; 28; 32; 36; 40; 44; 48; 52; 56; 60; 64 |]
            |> Array.Parallel.map (fun stride -> size stride, stride)
            |> Array.min
            |> snd

    let read (packed: ReadOnlyMemory<byte>) : Result<byte[], string> =
        let span = packed.Span

        let length, blockBytes, stride =
            if span.Length < HeaderBytes then
                -1L, 0, 0
            else
                BinaryPrimitives.ReadInt64LittleEndian span,
                BinaryPrimitives.ReadInt32LittleEndian(span.Slice 8),
                BinaryPrimitives.ReadInt32LittleEndian(span.Slice 12)

        if length < 0L || length > int64 Array.MaxLength || blockBytes < 1 || stride < 1 then
            Error "its packed data has no valid header"
        else
            let count = int ((length + int64 blockBytes - 1L) / int64 blockBytes)

            if int64 HeaderBytes + 4L * int64 count > int64 span.Length then
                Error "its packed data is cut short"
            else
                let starts = Array.zeroCreate<int64> (count + 1)
                starts[0] <- int64 (HeaderBytes + 4 * count)
                let mutable isWhole = true

                for index in 0 .. count - 1 do
                    let size =
                        BinaryPrimitives.ReadInt32LittleEndian(span.Slice(HeaderBytes + 4 * index))

                    isWhole <- isWhole && size > 0
                    starts[index + 1] <- starts[index] + int64 size

                if not isWhole || starts[count] <> int64 span.Length then
                    Error "its packed data is cut short"
                else
                    let result = Array.zeroCreate<byte> (int length)
                    let failures = ref 0

                    let unpack index =
                        let source =
                            packed.Span.Slice(int starts[index], int (starts[index + 1] - starts[index]))

                        let start = index * blockBytes
                        let target = Span(result, start, min blockBytes (result.Length - start))
                        let arranged = Buffers.ArrayPool<byte>.Shared.Rent target.Length
                        let room = Span(arranged, 0, target.Length)
                        let mutable written = 0

                        let isRead =
                            source[0] < arrangements
                            && BrotliDecoder.TryDecompress(source.Slice 1, room, &written)
                            && written = target.Length

                        if isRead then
                            restore source[0] stride (Span.op_Implicit room) target

                        Buffers.ArrayPool<byte>.Shared.Return arranged
                        isRead

                    Parallel.For(
                        0,
                        count,
                        (fun index ->
                            if not (unpack index) then
                                failures.Value <- 1)
                    )
                    |> ignore

                    if failures.Value = 0 then
                        Ok result
                    else
                        Error "its packed data is damaged"

/// One named section of a chunk file. Ids are four ASCII characters, such as "VERT".
type Chunk =
    { Id: string
      Data: ReadOnlyMemory<byte> }

/// A versioned binary container: an 8-character magic naming the format, a content version the format owner bumps,
/// a table of chunks, the chunk payloads 16-byte aligned so they can be viewed as arrays of blittable structs, and a
/// SHA-256 of everything before it. Little-endian throughout. A chunk is stored as it is or as `PackedBytes`, and its
/// entry of the table says which; whoever reads it finds the same bytes.
type ChunkFile =
    { Magic: string
      ContentVersion: uint32
      Chunks: Chunk array }

module ChunkFile =
    let containerVersion = 1u
    let private headerBytes = 24
    let private entryBytes = 24
    let private hashBytes = 32
    let private align16 (value: int) = (value + 15) &&& ~~~15

    let private validId (id: string) =
        id.Length = 4 && id |> Seq.forall (fun c -> c >= ' ' && c <= '~')

    let private store (magic: string) (contentVersion: uint32) (chunks: struct (Chunk * bool) list) : byte[] =
        let packed = chunks |> List.map (fun struct (_, isPacked) -> isPacked)
        let chunks = chunks |> List.map (fun struct (chunk, _) -> chunk)

        if magic.Length <> 8 || magic |> Seq.exists (fun c -> c < ' ' || c > '~') then
            invalidArg (nameof magic) $"A chunk file magic is 8 printable ASCII characters, got '{magic}'."

        match chunks |> List.tryFind (fun chunk -> not (validId chunk.Id)) with
        | Some chunk -> invalidArg (nameof chunks) $"A chunk id is 4 printable ASCII characters, got '{chunk.Id}'."
        | None -> ()

        if (chunks |> List.distinctBy _.Id).Length <> chunks.Length then
            invalidArg (nameof chunks) "Chunk ids must be unique."

        let tableEnd = headerBytes + chunks.Length * entryBytes

        let offsets =
            chunks
            |> List.scan (fun offset chunk -> align16 (offset + chunk.Data.Length)) (align16 tableEnd)
            |> Array.ofList

        let payloadEnd = offsets[offsets.Length - 1]
        let buffer = Array.zeroCreate<byte> (payloadEnd + hashBytes)
        let span = Span buffer
        Encoding.ASCII.GetBytes(magic, span.Slice(0, 8)) |> ignore
        BinaryPrimitives.WriteUInt32LittleEndian(span.Slice 8, containerVersion)
        BinaryPrimitives.WriteUInt32LittleEndian(span.Slice 12, contentVersion)
        BinaryPrimitives.WriteUInt32LittleEndian(span.Slice 16, uint32 chunks.Length)

        List.zip chunks packed
        |> List.iteri (fun index (chunk, isPacked) ->
            let entry = Span(buffer, headerBytes + index * entryBytes, entryBytes)
            Encoding.ASCII.GetBytes(chunk.Id, entry.Slice(0, 4)) |> ignore
            BinaryPrimitives.WriteUInt32LittleEndian(entry.Slice 4, (if isPacked then 1u else 0u))
            BinaryPrimitives.WriteUInt64LittleEndian(entry.Slice 8, uint64 offsets[index])
            BinaryPrimitives.WriteUInt64LittleEndian(entry.Slice 16, uint64 chunk.Data.Length)
            chunk.Data.Span.CopyTo(Span(buffer, offsets[index], chunk.Data.Length)))

        SHA256.HashData(ReadOnlySpan(buffer, 0, payloadEnd), span.Slice payloadEnd)
        |> ignore

        buffer

    /// Stores every chunk as it is, which a program in any language can write and read.
    let write magic contentVersion (chunks: Chunk list) =
        chunks
        |> List.map (fun chunk -> struct (chunk, false))
        |> store magic contentVersion

    /// Packs the chunks that get smaller. `stride` tells the size of the rows of a chunk, or 1 when it has none.
    /// Slow to write, fast to read.
    let writePacked magic contentVersion (stride: string -> int) (chunks: Chunk list) =
        chunks
        |> List.map (fun chunk ->
            let packed = PackedBytes.write (stride chunk.Id) chunk.Data

            if packed.Length < chunk.Data.Length then
                struct ({ chunk with
                            Data = ReadOnlyMemory packed },
                        true)
            else
                struct (chunk, false))
        |> store magic contentVersion

    /// Parses `bytes` as a chunk file of format `magic` and content version `contentVersion`; `path` only names the
    /// asset in errors. Chunks that are not packed view `bytes` without copying.
    let read (path: string) (magic: string) (contentVersion: uint32) (bytes: byte[]) : Result<ChunkFile, AssetError> =
        let invalid message = Error(AssetInvalid(path, message))

        if bytes.Length < headerBytes + hashBytes then
            invalid "it is shorter than a chunk file header"
        else
            let span = ReadOnlySpan bytes
            let found = Encoding.ASCII.GetString(span.Slice(0, 8))
            let container = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice 8)
            let version = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice 12)
            let count = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice 16)
            let payloadEnd = bytes.Length - hashBytes

            if found <> magic then
                Error(AssetUnsupported(path, $"format '{found}'", $"format '{magic}'"))
            elif container <> containerVersion then
                Error(AssetUnsupported(path, $"container version {container}", $"container version {containerVersion}"))
            elif version <> contentVersion then
                Error(AssetUnsupported(path, $"{magic} version {version}", $"{magic} version {contentVersion}"))
            elif int64 headerBytes + int64 count * int64 entryBytes > int64 payloadEnd then
                invalid $"its table of {count} chunks overruns the file"
            elif not (SHA256.HashData(span.Slice(0, payloadEnd)).AsSpan().SequenceEqual(span.Slice payloadEnd)) then
                invalid "its checksum does not match its contents; the file is truncated or corrupt"
            else
                let chunks = Array.zeroCreate<Chunk> (int count)
                let mutable failure = None
                let mutable index = 0

                while failure.IsNone && index < chunks.Length do
                    let entry = span.Slice(headerBytes + index * entryBytes, entryBytes)
                    let id = Encoding.ASCII.GetString(entry.Slice(0, 4))
                    let form = BinaryPrimitives.ReadUInt32LittleEndian(entry.Slice 4)
                    let offset = BinaryPrimitives.ReadUInt64LittleEndian(entry.Slice 8)
                    let length = BinaryPrimitives.ReadUInt64LittleEndian(entry.Slice 16)

                    if
                        offset % 16UL <> 0UL
                        || offset + length > uint64 payloadEnd
                        || offset + length < offset
                    then
                        failure <- Some $"chunk '{id}' lies outside the payload"
                    else
                        let data = ReadOnlyMemory(bytes, int offset, int length)

                        match form with
                        | 0u -> chunks[index] <- { Id = id; Data = data }
                        | 1u ->
                            match PackedBytes.read data with
                            | Ok data -> chunks[index] <- { Id = id; Data = ReadOnlyMemory data }
                            | Error message -> failure <- Some $"chunk '{id}': {message}"
                        | form -> failure <- Some $"chunk '{id}' is stored in form {form}, which this build cannot read"

                    index <- index + 1

                match failure with
                | Some message -> invalid message
                | None ->
                    Ok
                        { Magic = magic
                          ContentVersion = version
                          Chunks = chunks }

    let tryChunk (id: string) (file: ChunkFile) =
        file.Chunks |> Array.tryFind (fun chunk -> chunk.Id = id)

    let private missing path id =
        Error(AssetInvalid(path, $"chunk '{id}' is missing"))

    /// Copies chunk `id` into an array of blittable structs; its length must be a whole number of elements.
    let array<'T when 'T: unmanaged and 'T: struct and 'T :> ValueType and 'T: (new: unit -> 'T)>
        (path: string)
        (id: string)
        (file: ChunkFile)
        : Result<'T[], AssetError> =
        match tryChunk id file with
        | None -> missing path id
        | Some chunk when chunk.Data.Length % sizeof<'T> <> 0 ->
            Error(
                AssetInvalid(
                    path,
                    $"chunk '{id}' of {chunk.Data.Length} bytes is not a whole number of {sizeof<'T>}-byte elements"
                )
            )
        | Some chunk -> Ok(MemoryMarshal.Cast<byte, 'T>(chunk.Data.Span).ToArray())

    let bytesOf<'T when 'T: unmanaged and 'T: struct and 'T :> ValueType and 'T: (new: unit -> 'T)> (values: 'T[]) =
        ReadOnlyMemory(MemoryMarshal.AsBytes(ReadOnlySpan values).ToArray())

/// The files of a game. A package may hold any of them packed, under its own name and one more extension; whoever reads
/// one asks for the name it always had and gets the bytes it always had.
module AssetFile =
    let packedExtension = ".packed"
    let private magic = "FXPACKED"
    let private version = 1u

    let sha256Hex (bytes: ReadOnlySpan<byte>) =
        Convert.ToHexString(SHA256.HashData bytes)

    /// The contents of a `.packed` file, or nothing when packing would not make these bytes at least a tenth smaller.
    let tryPack (bytes: byte[]) =
        let data = ReadOnlyMemory bytes
        let stride = PackedBytes.guessStride data

        let packed =
            ChunkFile.writePacked magic version (fun _ -> stride) [ { Id = "DATA"; Data = data } ]

        if int64 packed.Length * 10L <= int64 bytes.Length * 9L then
            Some packed
        else
            None

    let read (path: string) : Result<byte[], AssetError> =
        let packed = path + packedExtension

        if File.Exists path then
            Ok(File.ReadAllBytes path)
        elif File.Exists packed then
            ChunkFile.read packed magic version (File.ReadAllBytes packed)
            |> Result.bind (ChunkFile.array<byte> packed "DATA")
        else
            Error(AssetMissing path)

    /// Reads `path` and checks it against the SHA-256 a manifest recorded for it, case-insensitively.
    let readVerified (path: string) (expectedSha256: string) : Result<byte[], AssetError> =
        read path
        |> Result.bind (fun bytes ->
            let actual = sha256Hex (ReadOnlySpan bytes)

            if String.Equals(actual, expectedSha256, StringComparison.OrdinalIgnoreCase) then
                Ok bytes
            else
                Error(AssetHashMismatch(path, expectedSha256, actual)))

    let readChunks (path: string) (magic: string) (contentVersion: uint32) : Result<ChunkFile, AssetError> =
        read path |> Result.bind (ChunkFile.read path magic contentVersion)
