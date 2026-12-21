namespace Fenix.Engine.Core

open System
open System.Buffers.Binary
open System.IO
open System.Runtime.InteropServices
open System.Security.Cryptography
open System.Text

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

module AssetFile =
    let sha256Hex (bytes: ReadOnlySpan<byte>) =
        Convert.ToHexString(SHA256.HashData bytes)

    /// Reads `path` and checks it against the SHA-256 a manifest recorded for it, case-insensitively.
    let readVerified (path: string) (expectedSha256: string) : Result<byte[], AssetError> =
        if not (File.Exists path) then
            Error(AssetMissing path)
        else
            let bytes = File.ReadAllBytes path
            let actual = sha256Hex (ReadOnlySpan bytes)

            if String.Equals(actual, expectedSha256, StringComparison.OrdinalIgnoreCase) then
                Ok bytes
            else
                Error(AssetHashMismatch(path, expectedSha256, actual))

/// One named section of a chunk file. Ids are four ASCII characters, such as "VERT".
type Chunk =
    { Id: string
      Data: ReadOnlyMemory<byte> }

/// A versioned binary container: an 8-character magic naming the format, a content version the format owner bumps,
/// a table of chunks, the chunk payloads 16-byte aligned so they can be viewed as arrays of blittable structs, and a
/// SHA-256 of everything before it. Little-endian throughout.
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

    let write (magic: string) (contentVersion: uint32) (chunks: Chunk list) : byte[] =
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

        chunks
        |> List.iteri (fun index chunk ->
            let entry = Span(buffer, headerBytes + index * entryBytes, entryBytes)
            Encoding.ASCII.GetBytes(chunk.Id, entry.Slice(0, 4)) |> ignore
            BinaryPrimitives.WriteUInt64LittleEndian(entry.Slice 8, uint64 offsets[index])
            BinaryPrimitives.WriteUInt64LittleEndian(entry.Slice 16, uint64 chunk.Data.Length)
            chunk.Data.Span.CopyTo(Span(buffer, offsets[index], chunk.Data.Length)))

        SHA256.HashData(ReadOnlySpan(buffer, 0, payloadEnd), span.Slice payloadEnd)
        |> ignore

        buffer

    /// Parses `bytes` as a chunk file of format `magic` and content version `contentVersion`; `path` only names the
    /// asset in errors. Chunks view `bytes` without copying.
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
                    let offset = BinaryPrimitives.ReadUInt64LittleEndian(entry.Slice 8)
                    let length = BinaryPrimitives.ReadUInt64LittleEndian(entry.Slice 16)

                    if
                        offset % 16UL <> 0UL
                        || offset + length > uint64 payloadEnd
                        || offset + length < offset
                    then
                        failure <- Some $"chunk '{id}' lies outside the payload"
                    else
                        chunks[index] <-
                            { Id = id
                              Data = ReadOnlyMemory(bytes, int offset, int length) }

                    index <- index + 1

                match failure with
                | Some message -> invalid message
                | None ->
                    Ok
                        { Magic = magic
                          ContentVersion = version
                          Chunks = chunks }

    let load (path: string) (magic: string) (contentVersion: uint32) : Result<ChunkFile, AssetError> =
        if File.Exists path then
            read path magic contentVersion (File.ReadAllBytes path)
        else
            Error(AssetMissing path)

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
