module Fenix.Engine.Core.Tests.AssetTests

open System
open System.IO
open System.Numerics
open Expecto
open Fenix.Engine.Core

let private sample () =
    ChunkFile.write
        "FETEST01"
        3u
        [ { Id = "VERT"
            Data = ChunkFile.bytesOf [| Vector3(1f, 2f, 3f); Vector3(4f, 5f, 6f) |] }
          { Id = "INDX"
            Data = ChunkFile.bytesOf [| 0u; 1u; 1u |] } ]

let private readOk bytes =
    match ChunkFile.read "sample" "FETEST01" 3u bytes with
    | Ok file -> file
    | Error error -> failtest (AssetError.describe error)

let tests =
    testList
        "Assets"
        [ test "chunks round-trip as typed arrays with 16-byte aligned payloads" {
              let file = readOk (sample ())

              Expect.equal
                  (ChunkFile.array<Vector3> "sample" "VERT" file)
                  (Ok [| Vector3(1f, 2f, 3f); Vector3(4f, 5f, 6f) |])
                  "vertices"

              Expect.equal (ChunkFile.array<uint32> "sample" "INDX" file) (Ok [| 0u; 1u; 1u |]) "indices"

              let offsets =
                  file.Chunks
                  |> Array.map (fun chunk ->
                      match Runtime.InteropServices.MemoryMarshal.TryGetArray chunk.Data with
                      | true, segment -> segment.Offset
                      | _ -> -1)

              Expect.isTrue (offsets |> Array.forall (fun offset -> offset > 0 && offset % 16 = 0)) "aligned"
          }

          test "a wrong format, version or element size is reported, not thrown" {
              let bytes = sample ()

              match ChunkFile.read "sample" "FEOTHER1" 3u bytes with
              | Error(AssetUnsupported _) -> ()
              | other -> failtest $"a different magic is unsupported, got {other}"

              match ChunkFile.read "sample" "FETEST01" 4u bytes with
              | Error(AssetUnsupported(_, found, _)) ->
                  Expect.stringContains found "version 3" "names the version found"
              | other -> failtest $"a different version is unsupported, got {other}"

              let file = readOk bytes
              Expect.isError (ChunkFile.array<Vector4> "sample" "INDX" file) "12 bytes are not whole Vector4s"
              Expect.isError (ChunkFile.array<uint32> "sample" "NONE" file) "a missing chunk"
          }

          test "any changed or truncated byte fails the checksum" {
              let bytes = sample ()

              for index in [ 30; 64; bytes.Length - 40 ] do
                  let corrupt = Array.copy bytes
                  corrupt[index] <- corrupt[index] ^^^ 0xFFuy

                  match ChunkFile.read "sample" "FETEST01" 3u corrupt with
                  | Error(AssetInvalid _) -> ()
                  | other -> failtest $"byte {index} flipped, got {other}"

              Expect.isError (ChunkFile.read "sample" "FETEST01" 3u bytes[.. bytes.Length - 2]) "truncated"
              Expect.isError (ChunkFile.read "sample" "FETEST01" 3u [| 1uy; 2uy |]) "too short"
          }

          test "invalid magic, ids and duplicates are rejected when writing" {
              Expect.throwsT<ArgumentException> (fun () -> ChunkFile.write "SHORT" 1u [] |> ignore) "magic"

              Expect.throwsT<ArgumentException>
                  (fun () ->
                      ChunkFile.write
                          "FETEST01"
                          1u
                          [ { Id = "TOOLONG"
                              Data = ReadOnlyMemory.Empty } ]
                      |> ignore)
                  "id"

              Expect.throwsT<ArgumentException>
                  (fun () ->
                      ChunkFile.write
                          "FETEST01"
                          1u
                          [ { Id = "SAME"
                              Data = ReadOnlyMemory.Empty }
                            { Id = "SAME"
                              Data = ReadOnlyMemory.Empty } ]
                      |> ignore)
                  "duplicate"
          }

          test "verified reads check the manifest hash" {
              let path = Path.Combine(Path.GetTempPath(), $"fenix-asset-{Guid.NewGuid():N}.bin")
              File.WriteAllBytes(path, [| 1uy; 2uy; 3uy |])

              try
                  let sha = AssetFile.sha256Hex (ReadOnlySpan [| 1uy; 2uy; 3uy |])
                  Expect.equal (AssetFile.readVerified path (sha.ToLowerInvariant())) (Ok [| 1uy; 2uy; 3uy |]) "match"

                  match AssetFile.readVerified path (String('0', 64)) with
                  | Error(AssetHashMismatch(_, _, actual)) -> Expect.equal actual sha "reports the actual hash"
                  | other -> failtest $"a mismatch, got {other}"

                  Expect.equal
                      (AssetFile.readVerified (path + ".none") sha)
                      (Error(AssetMissing(path + ".none")))
                      "missing"
              finally
                  File.Delete path
          } ]
