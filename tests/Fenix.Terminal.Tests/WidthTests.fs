module Fenix.Terminal.Tests.WidthTests

open System.Text
open Expecto
open Fenix.Terminal

let private decodeChunks (chunks: byte[][]) =
    let mutable decoder = Utf8Decoder.empty
    let runes = ResizeArray<Rune>()

    for chunk in chunks do
        let decoded, next = Utf8Decoder.decode decoder chunk
        decoder <- next
        runes.AddRange decoded

    let flushed, _ = Utf8Decoder.flush decoder
    runes.AddRange flushed
    runes.ToArray()

let private textOf (bytes: byte[]) =
    Utf8Decoder.decodeAll bytes
    |> Array.map (fun rune -> rune.ToString())
    |> String.concat ""

let private splitAt (position: int) (bytes: byte[]) =
    let first =
        if position = 0 then
            Array.empty
        else
            bytes[0 .. position - 1]

    let second =
        if position = bytes.Length then
            Array.empty
        else
            bytes[position..]

    [| first; second |]

let tests =
    testList
        "Width"
        [ test "ASCII decodes" {
              let runes = Utf8Decoder.decodeAll (Encoding.UTF8.GetBytes "hello")

              Expect.equal (runes |> Array.map string |> String.concat "") "hello" "ascii"
          }

          test "two byte sequence splits at every boundary" {
              let bytes = Utf8Decoder.encode "é"

              for position in 0 .. bytes.Length do
                  let runes = decodeChunks (splitAt position bytes)
                  Expect.equal (runes |> Array.map string |> String.concat "") "é" "split"
          }

          test "three byte sequence splits at every boundary" {
              let bytes = Utf8Decoder.encode "中"

              for position in 0 .. bytes.Length do
                  let runes = decodeChunks (splitAt position bytes)
                  Expect.equal (runes |> Array.map string |> String.concat "") "中" "split"
          }

          test "four byte sequence splits at every boundary" {
              let bytes = Utf8Decoder.encode "😀"

              for position in 0 .. bytes.Length do
                  let runes = decodeChunks (splitAt position bytes)
                  Expect.equal (runes |> Array.map string |> String.concat "") "😀" "split"
          }

          test "invalid leading byte becomes replacement" {
              let runes = Utf8Decoder.decodeAll [| 0xFFuy |]
              Expect.equal runes [| Rune(0xFFFD) |] "replacement"
          }

          test "lone continuation byte becomes replacement" {
              let runes = Utf8Decoder.decodeAll [| 0x80uy |]
              Expect.equal runes [| Rune(0xFFFD) |] "replacement"
          }

          test "overlong encoding is rejected" {
              let runes = Utf8Decoder.decodeAll [| 0xC0uy; 0xAFuy |]

              Expect.equal runes [| Rune(0xFFFD); Rune(0xFFFD) |] "overlong bytes are replaced individually"
          }

          test "truncated sequence is flushed as replacement" {
              let runes, decoder = Utf8Decoder.decode Utf8Decoder.empty [| 0xE4uy; 0xB8uy |]
              Expect.isEmpty runes "incomplete sequence is held"
              Expect.equal decoder.Count 2 "pending bytes"

              let flushed, after = Utf8Decoder.flush decoder
              Expect.equal flushed [| Rune(0xFFFD) |] "flush replacement"
              Expect.equal after.Count 0 "decoder cleared"
          }

          test "invalid continuation is replacement and parsing continues" {
              let runes = Utf8Decoder.decodeAll [| 0xC3uy; 0x28uy; 0x41uy |]

              Expect.equal runes [| Rune(0xFFFD); Rune(0x28); Rune(0x41) |] "invalid continuation"
          }

          test "valid text survives every byte boundary" {
              let bytes = Utf8Decoder.encode "aé中😀z"

              for position in 0 .. bytes.Length do
                  Expect.equal (textOf (Array.concat (splitAt position bytes))) "aé中😀z" "roundtrip"
          }

          test "encoding roundtrips text" {
              let text = "Fénix 终端 😀"
              Expect.equal (Utf8Decoder.decodeString (Utf8Decoder.encode text)) text "roundtrip"
          }

          test "ASCII has width one" { Expect.equal (Width.width (Rune('a'))) 1 "ascii width" }

          test "CJK has width two" { Expect.equal (Width.width (Rune('中'))) 2 "cjk width" }

          test "emoji has width two" { Expect.equal (Width.width (Rune(0x1F600))) 2 "emoji width" }

          test "combining mark has width zero" { Expect.equal (Width.width (Rune(0x0301))) 0 "combining width" }

          test "control has width zero" { Expect.equal (Width.width (Rune(0x1B))) 0 "control width" }

          test "zero width joiner has width zero" { Expect.equal (Width.width (Rune(0x200D))) 0 "zwj width" }

          test "NUL decodes as a rune" {
              let runes = Utf8Decoder.decodeAll [| 0uy |]
              Expect.equal runes [| Rune(0) |] "nul"
          } ]
