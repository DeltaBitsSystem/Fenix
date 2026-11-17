module Fenix.Terminal.Tests.ParserTests

open System.Text
open Expecto
open Fenix.Terminal

let private size columns rows : TerminalSize = { Columns = columns; Rows = rows }

let private lineText (line: TerminalLine) =
    line.Cells
    |> Array.map (fun cell ->
        if cell.Width = 0uy && cell.Text.Length = 0 then
            ""
        else
            cell.Text)
    |> String.concat ""
    |> fun value -> value.TrimEnd(' ')

let private parseWith columns rows scrollback (text: string) =
    let screen = Screen.create (size columns rows) scrollback
    let parser = Parser.create ()
    Parser.feed screen parser (Encoding.UTF8.GetBytes text)
    screen, parser

let private parse text =
    let screen, parser = parseWith 10 3 100 text
    screen, parser

let private lineAt (screen: Screen) row = lineText (Screen.lines screen).[row]

let private responseText (parser: Parser) =
    Parser.takeResponses parser
    |> Array.map Encoding.UTF8.GetString
    |> String.concat ""

let tests =
    testList
        "Parser"
        [ test "plain text is printed" {
              let screen, _ = parse "hello"

              Expect.equal (lineAt screen 0) "hello" "text"
              Expect.equal (Screen.cursor screen).Column 5 "cursor"
          }

          test "carriage return and line feed control the cursor" {
              let screen, _ = parse "a\r\nb"

              Expect.equal (lineAt screen 0) "a" "first line"
              Expect.equal (lineAt screen 1) "b" "second line"
              Expect.equal (Screen.cursor screen).Row 1 "row"
              Expect.equal (Screen.cursor screen).Column 1 "column"
          }

          test "CUP positions the cursor" {
              let screen, _ = parse "\u001b[2;3Hx"

              Expect.equal (Screen.cursor screen).Row 1 "row"
              Expect.equal (Screen.cursor screen).Column 3 "column"
              Expect.equal (lineAt screen 1) "  x" "text"
          }

          test "cursor movement CSI sequences clamp" {
              let screen, _ = parse "\u001b[2;3H\u001b[10A\u001b[10D"

              Expect.equal (Screen.cursor screen).Row 0 "up clamps"
              Expect.equal (Screen.cursor screen).Column 0 "left clamps"
          }

          test "origin mode makes CUP relative to the scroll region" {
              let screen, _ = parse "\u001b[2;4r\u001b[?6h\u001b[2;2H"

              Expect.equal (Screen.cursor screen).Row 2 "row relative to top margin"
              Expect.equal (Screen.cursor screen).Column 1 "column"
          }

          test "erase display clears the screen" {
              let screen, _ = parse "abc\u001b[2J"

              Expect.equal (Screen.lines screen |> Array.map lineText) [| ""; ""; "" |] "cleared"
          }

          test "SGR sets indexed foreground colors" {
              let screen, _ = parse "\u001b[31mX"

              Expect.equal (Screen.lines screen).[0].Cells[0].Foreground (TerminalColor.Indexed 1) "red"
          }

          test "SGR bright colors map to the upper palette" {
              let screen, _ = parse "\u001b[91;104mX"

              let cell = (Screen.lines screen).[0].Cells[0]
              Expect.equal cell.Foreground (TerminalColor.Indexed 9) "bright red"
              Expect.equal cell.Background (TerminalColor.Indexed 12) "bright blue"
          }

          test "SGR 256 color uses the indexed palette" {
              let screen, _ = parse "\u001b[38;5;196mX"

              Expect.equal (Screen.lines screen).[0].Cells[0].Foreground (TerminalColor.Indexed 196) "indexed"
          }

          test "SGR truecolor uses rgb" {
              let screen, _ = parse "\u001b[38;2;10;20;30mX"

              Expect.equal (Screen.lines screen).[0].Cells[0].Foreground (TerminalColor.Rgb(10uy, 20uy, 30uy)) "rgb"
          }

          test "SGR truecolor accepts colon subparameters" {
              let screen, _ = parse "\u001b[38:2::10:20:30mX"

              Expect.equal (Screen.lines screen).[0].Cells[0].Foreground (TerminalColor.Rgb(10uy, 20uy, 30uy)) "rgb"
          }

          test "SGR attributes can be added and reset" {
              let screen, _ = parse "\u001b[1;4mX\u001b[0mY"

              let first = (Screen.lines screen).[0].Cells[0]
              let second = (Screen.lines screen).[0].Cells[1]
              Expect.equal first.Flags (TerminalFlags.Bold ||| TerminalFlags.Underline) "flags"
              Expect.equal second.Flags 0uy "reset"
          }

          test "alternate screen 1049 restores the primary buffer" {
              let screen, _ = parseWith 10 3 100 "P\u001b[?1049h\u001b[1;1HA"

              Expect.isTrue (Screen.modes screen).AlternateScreen "alternate"
              Expect.equal (lineAt screen 0) "A" "alternate text"

              let parser = Parser.create ()
              Parser.feed screen parser (Encoding.UTF8.GetBytes "\u001b[?1049l")
              Expect.isFalse (Screen.modes screen).AlternateScreen "primary"
              Expect.equal (lineAt screen 0) "P" "primary text"
          }

          test "private modes toggle input and display flags" {
              let screen, _ = parse "\u001b[?2004h\u001b[?1h\u001b[?25l"

              let modes = Screen.modes screen
              Expect.isTrue modes.BracketedPaste "bracketed paste"
              Expect.isTrue modes.ApplicationCursorKeys "application cursor"
              Expect.isFalse modes.CursorVisible "cursor hidden"
              Expect.isFalse (Screen.cursor screen).Visible "cursor flag"
          }

          test "OSC title terminated by BEL" {
              let screen, _ = parse "\u001b]0;My Title\u0007"

              Expect.equal (Screen.title screen) (Some "My Title") "title"
          }

          test "OSC title terminated by ST" {
              let screen, _ = parse "\u001b]2;Other\u001b\\"

              Expect.equal (Screen.title screen) (Some "Other") "title"
          }

          test "OSC 7 stores the working directory" {
              let screen, _ = parse "\u001b]7;file://host/home/user\u0007"

              Expect.equal (Screen.workingDirectory screen) (Some "/home/user") "cwd"
          }

          test "OSC 8 stores a hyperlink" {
              let screen, _ = parse "\u001b]8;;https://example.com\u0007"

              Expect.equal (Screen.hyperlink screen) (Some "https://example.com") "hyperlink"
          }

          test "DCS payload is discarded" {
              let screen, _ = parse "\u001bPq#0;2;0;0;0\u001b\\ok"

              Expect.equal (lineAt screen 0) "ok" "dcs discarded"
          }

          test "malformed CSI parameters do not throw" {
              let screen, _ = parse "\u001b[999999999999999999999mX"

              Expect.equal (lineAt screen 0) "X" "text after sequence"
          }

          test "escape sequence split across feeds still applies" {
              let screen = Screen.create (size 10 3) 100
              let parser = Parser.create ()
              Parser.feed screen parser (Encoding.UTF8.GetBytes "\u001b")
              Parser.feed screen parser (Encoding.UTF8.GetBytes "[2;2H")

              Expect.equal (Screen.cursor screen).Row 1 "row"
              Expect.equal (Screen.cursor screen).Column 1 "column"
          }

          test "UTF-8 split across feeds still prints one glyph" {
              let screen = Screen.create (size 10 3) 100
              let parser = Parser.create ()
              let bytes = Utf8Decoder.encode "中"
              Parser.feed screen parser bytes[0..1]
              Parser.feed screen parser bytes[2..]

              Expect.equal (Screen.lines screen).[0].Cells[0].Text "中" "glyph"
          }

          test "device attributes request produces a response" {
              let _, parser = parse "\u001b[c"

              Expect.equal (responseText parser) "\u001b[?1;2c" "DA response"
          }

          test "cursor position report matches the cursor" {
              let _, parser = parse "\u001b[2;3H\u001b[6n"

              Expect.equal (responseText parser) "\u001b[2;3R" "DSR response"
          }

          test "HTS and TBC control tab stops" {
              let screen, _ = parse "\u001b[4G\u001bH\u001b[1G\t"

              Expect.equal (Screen.cursor screen).Column 3 "custom stop"

              let cleared, _ = parse "\u001b[3g\t"
              Expect.equal (Screen.cursor cleared).Column 9 "cleared stops go to the last column"
          }

          test "insert line shifts rows inside the screen" {
              let screen, _ = parseWith 10 3 100 "A\r\nB\r\nC\u001b[2;1H\u001b[L"

              Expect.equal (Screen.lines screen |> Array.map lineText) [| "A"; ""; "B" |] "inserted"
          }

          test "delete line shifts rows up" {
              let screen, _ = parseWith 10 3 100 "A\r\nB\r\nC\u001b[2;1H\u001b[M"

              Expect.equal (Screen.lines screen |> Array.map lineText) [| "A"; "C"; "" |] "deleted"
          }

          test "DECSTBM sets the scroll region" {
              let screen, _ = parse "\u001b[2;3r"

              Expect.equal screen.ScrollTop 1 "top"
              Expect.equal screen.ScrollBottom 2 "bottom"
          }

          test "unknown private modes are ignored" {
              let screen, _ = parse "\u001b[?9999hX"

              Expect.equal (lineAt screen 0) "X" "text"
          }

          test "oversized OSC is discarded" {
              let payload = "\u001b]0;" + String.replicate 5000 "a" + "\u0007"
              let screen, _ = parseWith 10 3 100 payload

              Expect.isNone (Screen.title screen) "discarded"
          }

          test "invalid UTF-8 becomes replacement text" {
              let screen = Screen.create (size 10 3) 100
              let parser = Parser.create ()
              Parser.feed screen parser [| 0xFFuy |]

              Expect.equal (Screen.lines screen).[0].Cells[0].Text "�" "replacement"
          }

          test "NUL is ignored" {
              let screen, _ = parse "a\u0000b"

              Expect.equal (lineAt screen 0) "ab" "nul ignored"
          }

          test "C1 CSI introducer is handled" {
              let screen = Screen.create (size 10 3) 100
              let parser = Parser.create ()
              Parser.feed screen parser (Utf8Decoder.encode "\u009b2;2H")

              Expect.equal (Screen.cursor screen).Row 1 "row"
              Expect.equal (Screen.cursor screen).Column 1 "column"
          }

          test "DECSC and DECRC restore the cursor" {
              let screen, _ = parse "\u001b[3;2H\u001b7\u001b[1;1H\u001b8"

              Expect.equal (Screen.cursor screen).Row 2 "row"
              Expect.equal (Screen.cursor screen).Column 1 "column"
          }

          test "reverse index scrolls down at the top margin" {
              let screen, _ = parseWith 5 3 100 "x\u001bM"

              Expect.equal (lineAt screen 0) "" "blank top"
              Expect.equal (lineAt screen 1) "x" "shifted down"
          }

          test "erase display mode three clears scrollback" {
              let screen = Screen.create (size 5 2) 100
              Screen.writeText "a" screen
              Screen.carriageReturn screen
              Screen.lineFeed screen
              Screen.writeText "b" screen
              Screen.carriageReturn screen
              Screen.lineFeed screen

              Expect.isNonEmpty (Screen.scrollback screen) "has scrollback"

              let parser = Parser.create ()
              Parser.feed screen parser (Encoding.UTF8.GetBytes "\u001b[3J")
              Expect.isEmpty (Screen.scrollback screen) "cleared"
          } ]
