module Fenix.Terminal.Tests.PropertyTests

open System.Text
open Expecto
open FsCheck
open Fenix.Terminal

let private populate (bytes: byte[]) =
    let screen = Screen.create { Columns = 20; Rows = 6 } 10

    let parser = Parser.create ()
    Parser.feed screen parser bytes
    Parser.flush screen parser
    screen, parser

let private check (property: 'a -> bool) =
    Check.One(Config.QuickThrowOnFailure, property)

let tests =
    testList
        "Properties"
        [ test "arbitrary output never throws" {
              check (fun (bytes: byte[]) ->
                  try
                      let screen, _ = populate bytes
                      Screen.snapshot screen |> ignore
                      true
                  with _ ->
                      false)
          }

          test "cursor stays inside the grid" {
              check (fun (bytes: byte[]) ->
                  let screen, _ = populate bytes
                  let cursor = Screen.cursor screen

                  cursor.Column >= 0
                  && cursor.Column < screen.Size.Columns
                  && cursor.Row >= 0
                  && cursor.Row < screen.Size.Rows)
          }

          test "every visible line has the screen width" {
              check (fun (bytes: byte[]) ->
                  let screen, _ = populate bytes

                  Screen.lines screen
                  |> Array.forall (fun line -> line.Cells.Length = screen.Size.Columns))
          }

          test "scrollback stays within the cap" {
              check (fun (bytes: byte[]) ->
                  let screen, _ = populate bytes
                  (Screen.scrollback screen).Length <= Screen.scrollbackLimit screen)
          }

          test "parser progress is monotonic" {
              check (fun (bytes: byte[]) ->
                  let screen = Screen.create { Columns = 10; Rows = 4 } 20
                  let parser = Parser.create ()
                  let split = bytes.Length / 2

                  Parser.feed screen parser (Array.truncate split bytes)
                  let first = Parser.processed parser
                  Parser.feed screen parser (Array.skip split bytes)
                  let second = Parser.processed parser

                  second >= first && second = int64 bytes.Length)
          }

          test "UTF-8 roundtrips valid scalars" {
              check (fun (values: int list) ->
                  let text =
                      values
                      |> List.choose (fun value ->
                          if Rune.IsValid value && not (value >= 0xD800 && value <= 0xDFFF) then
                              Some(Rune(value).ToString())
                          else
                              None)
                      |> String.concat ""

                  Utf8Decoder.decodeString (Utf8Decoder.encode text) = text)
          }

          test "decoding arbitrary bytes never throws" {
              check (fun (bytes: byte[]) ->
                  try
                      Utf8Decoder.decodeAll bytes |> ignore
                      true
                  with _ ->
                      false)
          }

          test "snapshot offsets are clamped and safe" {
              check (fun (bytes: byte[], offset: int) ->
                  let screen, _ = populate bytes
                  let snapshot = Screen.snapshotAt offset screen

                  snapshot.Lines.Length = screen.Size.Rows
                  && snapshot.ScrollbackCount = (Screen.scrollback screen).Length
                  && snapshot.Cursor.Column >= 0
                  && snapshot.Cursor.Column < screen.Size.Columns)
          }

          test "copy of an arbitrary selection never throws" {
              check (fun (bytes: byte[], seed: int) ->
                  let screen, _ = populate bytes
                  let all = Array.append (Screen.scrollback screen) (Screen.lines screen)
                  let count = all.Length
                  let first = seed
                  let second = seed / 7
                  let firstColumn = seed / 3
                  let secondColumn = seed / 5
                  let firstIndex = ((first % count) + count) % count
                  let secondIndex = ((second % count) + count) % count
                  let firstLine = all[firstIndex]
                  let secondLine = all[secondIndex]

                  let firstColumn =
                      ((firstColumn % firstLine.Cells.Length) + firstLine.Cells.Length) % firstLine.Cells.Length

                  let secondColumn =
                      ((secondColumn % secondLine.Cells.Length) + secondLine.Cells.Length) % secondLine.Cells.Length

                  Screen.setSelection
                      (Some
                          { Start =
                              { LineId = firstLine.Id
                                Column = firstColumn }
                            End =
                              { LineId = secondLine.Id
                                Column = secondColumn } })
                      screen

                  try
                      Screen.copySelection screen |> ignore
                      true
                  with _ ->
                      false)
          }

          test "resize reflow keeps line widths consistent" {
              check (fun (bytes: byte[], columns: int, rows: int) ->
                  let screen, _ = populate bytes
                  let columns = (abs (columns % 20)) + 1
                  let rows = (abs (rows % 10)) + 1
                  Screen.resize { Columns = columns; Rows = rows } screen

                  let visible = Screen.lines screen

                  let visibleOk =
                      visible.Length = rows
                      && visible |> Array.forall (fun line -> line.Cells.Length = columns)

                  let scrollbackOk =
                      Screen.scrollback screen
                      |> Array.forall (fun line -> line.Cells.Length = columns)

                  visibleOk && scrollbackOk)
          }

          test "line ids are stable and increasingly ordered" {
              check (fun (bytes: byte[]) ->
                  let screen, _ = populate bytes
                  let all = Array.append (Screen.scrollback screen) (Screen.lines screen)
                  let mutable previous = 0L
                  let mutable ordered = true

                  for line in all do
                      if line.Id <= previous then
                          ordered <- false

                      previous <- line.Id

                  ordered)
          }

          test "ESC M reverse index preserves strictly increasing line ids" {
              let screen, _ = populate [| 27uy; 77uy |]
              let all = Array.append (Screen.scrollback screen) (Screen.lines screen)
              let mutable previous = 0L

              for line in all do
                  Expect.isGreaterThan line.Id previous "Line ids remain strictly increasing after ESC M"
                  previous <- line.Id
          }

          test "revision never moves backwards" {
              check (fun (bytes: byte[]) ->
                  let screen, _ = populate bytes
                  let before = Screen.revision screen
                  Screen.writeText "new output\r\n" screen
                  let after = Screen.revision screen
                  after >= before)
          } ]
