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
          }

          test "a file that a package holds packed reads the same under its own name" {
              let path = Path.Combine(Path.GetTempPath(), $"fenix-asset-{Guid.NewGuid():N}.bin")

              // Rows of twenty bytes: a count, and four numbers that change little.
              let bytes =
                  Array.init 12000 (fun row ->
                      [| BitConverter.GetBytes row
                         for column in 1..4 do
                             BitConverter.GetBytes(MathF.Sin(float32 (row * column) * 0.001f)) |]
                      |> Array.concat)
                  |> Array.concat

              Expect.equal (PackedBytes.guessStride (ReadOnlyMemory bytes) % 4) 0 "the numbers are four bytes long"

              try
                  match AssetFile.tryPack bytes with
                  | None -> failtest "a table packs well"
                  | Some packed ->
                      Expect.isLessThan packed.Length (bytes.Length * 9 / 10) "and takes less"
                      File.WriteAllBytes(path + AssetFile.packedExtension, packed)
                      Expect.isTrue (AssetFile.read path = Ok bytes) "the same bytes"

                      Expect.isOk
                          (AssetFile.readVerified path (AssetFile.sha256Hex (ReadOnlySpan bytes)))
                          "with the hash they always had"

                      packed[packed.Length / 2] <- packed[packed.Length / 2] ^^^ 1uy
                      File.WriteAllBytes(path + AssetFile.packedExtension, packed)
                      Expect.isError (AssetFile.read path) "damage is an error"
              finally
                  File.Delete(path + AssetFile.packedExtension)

              let noise = Array.zeroCreate<byte> 100000
              Random(3).NextBytes noise
              Expect.isNone (AssetFile.tryPack noise) "what does not shrink stays as it is"
          }

          test "packed chunks give back every byte, at any length and row size" {
              let random = Random 7

              for length, stride in [ 0, 1; 1, 16; 15, 16; 100_003, 20; 3_000_001, 16; 2_100_000, 1 ] do
                  let bytes =
                      Array.init length (fun index ->
                          if index / 1000 % 3 = 0 then
                              byte (random.Next 256)
                          else
                              byte (index % 20 * (index / 20)))

                  let packed = PackedBytes.write stride (ReadOnlyMemory bytes)

                  Expect.isTrue
                      (PackedBytes.read (ReadOnlyMemory packed) = Ok bytes)
                      $"{length} bytes in rows of {stride}"
          }

          test "a file with packed chunks is smaller and reads the same" {
              let values = Array.init 100_000 (fun index -> Vector3(float32 index, 1f, 0f))

              let chunks =
                  [ { Id = "VERT"
                      Data = ChunkFile.bytesOf values }
                    { Id = "TINY"
                      Data = ReadOnlyMemory [| 1uy; 2uy |] } ]

              let bytes =
                  ChunkFile.writePacked "FETEST01" 3u (fun id -> if id = "VERT" then 12 else 1) chunks

              Expect.isLessThan bytes.Length 400_000 "smaller"
              let file = readOk bytes
              Expect.equal (ChunkFile.array<Vector3> "sample" "VERT" file) (Ok values) "packed"
              Expect.equal (ChunkFile.array<byte> "sample" "TINY" file) (Ok [| 1uy; 2uy |]) "stored as it is"
          }

          test "damaged packed bytes are reported, not thrown" {
              let bytes = Array.init 50_000 (fun index -> byte (index / 7))
              let packed = PackedBytes.write 4 (ReadOnlyMemory bytes)
              let random = Random 3

              for _ in 1..300 do
                  let broken = Array.copy packed
                  let at = random.Next broken.Length
                  broken[at] <- broken[at] ^^^ byte (1 + random.Next 255)
                  PackedBytes.read (ReadOnlyMemory broken) |> ignore
                  let cut = random.Next packed.Length
                  Expect.isError (PackedBytes.read (ReadOnlyMemory(packed, 0, cut))) "cut short"
          }

          test "texture files keep their textures, and lighter ones skip the largest mips" {
              let texture format width height =
                  { Format = format
                    IsSrgb = (format = Bc7)
                    Width = width
                    Height = height
                    Data =
                      ReadOnlyMemory(
                          Array.init (TextureData.totalBytes format width height) (fun index -> byte (index * 7))
                      ) }

              let textures = [ "color", texture Bc7 64 32; "gloss", texture Bc4 5 5 ]

              match TextureFile.read "sample" (TextureFile.write textures) with
              | Error error -> failtest (AssetError.describe error)
              | Ok read ->
                  for name, expected in textures do
                      Expect.equal { read[name] with Data = expected.Data } expected name
                      Expect.isTrue (read[name].Data.Span.SequenceEqual expected.Data.Span) $"the bytes of {name}"

                  let light = TextureData.withoutLargest 1 read["color"]
                  Expect.equal (light.Width, light.Height) (32, 16) "half the size"
                  Expect.equal light.Data.Length (TextureData.totalBytes Bc7 32 16) "only its mips"

                  Expect.isTrue
                      ((TextureData.mip 0 light).Span.SequenceEqual (TextureData.mip 1 read["color"]).Span)
                      "the same second mip"
          } ]
