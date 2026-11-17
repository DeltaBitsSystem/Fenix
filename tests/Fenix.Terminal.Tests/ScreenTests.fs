module Fenix.Terminal.Tests.ScreenTests

open System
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

let private linesText (screen: Screen) =
    Screen.lines screen |> Array.map lineText

let private write text (screen: Screen) = Screen.writeText text screen

let tests =
    testList
        "Screen"
        [ test "new screen has blank cells and cursor at origin" {
              let screen = Screen.create (size 10 3) 100

              Expect.equal (Screen.lines screen).Length 3 "rows"
              Expect.isTrue ((Screen.lines screen) |> Array.forall (fun line -> line.Cells.Length = 10)) "columns"
              Expect.equal (Screen.cursor screen).Column 0 "cursor column"
              Expect.equal (Screen.cursor screen).Row 0 "cursor row"
              Expect.equal (Screen.revision screen) 0L "revision"
          }

          test "writing advances the cursor" {
              let screen = Screen.create (size 10 3) 100
              write "abc" screen

              Expect.equal (Screen.cursor screen).Column 3 "cursor column"
              Expect.equal ((linesText screen)[0]) "abc" "line text"
          }

          test "carriage return and line feed move the cursor" {
              let screen = Screen.create (size 10 3) 100
              write "abc" screen
              Screen.carriageReturn screen
              Screen.lineFeed screen
              write "x" screen

              Expect.equal (linesText screen) [| "abc"; "x"; "" |] "lines"
              Expect.equal (Screen.cursor screen).Row 1 "row"
              Expect.equal (Screen.cursor screen).Column 1 "column"
          }

          test "autowrap marks a soft wrapped line" {
              let screen = Screen.create (size 5 2) 100
              write "abcde" screen
              write "f" screen

              let lines = Screen.lines screen
              Expect.isTrue lines[0].Wrapped "soft wrap flag"
              Expect.equal (lineText lines[1]) "f" "next line"
              Expect.equal (Screen.cursor screen).Row 1 "cursor row"
          }

          test "wide character occupies two cells with a continuation" {
              let screen = Screen.create (size 10 2) 100
              write "中" screen

              let line = (Screen.lines screen).[0]
              Expect.equal line.Cells[0].Text "中" "base cell"
              Expect.equal line.Cells[0].Width 2uy "base width"
              Expect.equal line.Cells[1].Text "" "continuation text"
              Expect.equal line.Cells[1].Width 0uy "continuation width"
              Expect.equal (Screen.cursor screen).Column 2 "cursor column"
          }

          test "wide character at the last column wraps before writing" {
              let screen = Screen.create (size 3 2) 100
              write "ab" screen
              write "中" screen

              let lines = Screen.lines screen
              Expect.isTrue lines[0].Wrapped "first line wrapped"
              Expect.equal (lineText lines[1]) "中" "wide character on next line"
              Expect.equal lines[1].Cells[0].Width 2uy "wide width"
          }

          test "combining mark attaches to the previous cell" {
              let screen = Screen.create (size 10 2) 100
              write "e\u0301" screen

              let cell = (Screen.lines screen).[0].Cells[0]
              Expect.equal cell.Text "e\u0301" "grapheme text"
              Expect.equal cell.Width 1uy "grapheme width"
              Expect.equal (Screen.cursor screen).Column 1 "cursor column"
          }

          test "insert mode shifts cells right" {
              let screen = Screen.create (size 5 2) 100
              write "abc" screen
              Screen.setMode 4 true screen
              Screen.setCursorPosition 1 0 screen
              write "X" screen

              Expect.equal ((linesText screen)[0]) "aXbc" "inserted text"
          }

          test "erase line modes clear the expected range" {
              let screen = Screen.create (size 10 2) 100
              write "abcdef" screen
              Screen.setCursorPosition 2 0 screen
              Screen.eraseLine 0 screen

              Expect.equal ((linesText screen)[0]) "ab" "erase to end"

              Screen.eraseLine 2 screen
              Expect.equal ((linesText screen)[0]) "" "erase whole line"
          }

          test "erase display mode two clears every row" {
              let screen = Screen.create (size 5 3) 100
              write "one" screen
              Screen.lineFeed screen
              write "two" screen
              Screen.eraseDisplay 2 screen

              Expect.equal (linesText screen) [| ""; ""; "" |] "cleared"
          }

          test "erase display mode zero clears from the cursor" {
              let screen = Screen.create (size 5 3) 100
              write "abc" screen
              Screen.setCursorPosition 1 0 screen
              Screen.eraseDisplay 0 screen

              Expect.equal (linesText screen) [| "a"; ""; "" |] "cleared tail"
          }

          test "insert and delete characters shift the line" {
              let screen = Screen.create (size 6 2) 100
              write "abcdef" screen
              Screen.setCursorPosition 1 0 screen
              Screen.insertCharacters 2 screen

              Expect.equal ((linesText screen)[0]) "a  bcd" "insert characters"

              let deleting = Screen.create (size 6 2) 100
              write "abcdef" deleting
              Screen.setCursorPosition 1 0 deleting
              Screen.deleteCharacters 2 deleting
              Expect.equal ((linesText deleting)[0]) "adef" "delete characters"
          }

          test "scroll region scrolls only inside the margins" {
              let screen = Screen.create (size 5 5) 100
              Screen.setScrollRegion 1 3 screen
              Screen.setCursorPosition 0 1 screen
              write "A" screen
              Screen.setCursorPosition 0 2 screen
              write "B" screen
              Screen.setCursorPosition 0 3 screen
              write "C" screen

              Screen.scrollUp 1 screen

              Expect.equal (linesText screen) [| ""; "B"; "C"; ""; "" |] "region scrolled"
          }

          test "scrollback evicts old lines at the cap" {
              let screen = Screen.create (size 5 2) 2
              write "a" screen
              Screen.carriageReturn screen
              Screen.lineFeed screen
              write "b" screen
              Screen.carriageReturn screen
              Screen.lineFeed screen
              write "c" screen
              Screen.carriageReturn screen
              Screen.lineFeed screen
              write "d" screen
              Screen.carriageReturn screen
              Screen.lineFeed screen

              let scrollback = Screen.scrollback screen |> Array.map lineText
              Expect.equal scrollback [| "b"; "c" |] "capped scrollback"
              Expect.equal ((linesText screen)[0]) "d" "live line"
          }

          test "scrollback limit zero keeps no history" {
              let screen = Screen.create (size 5 2) 0
              write "a" screen
              Screen.lineFeed screen
              write "b" screen
              Screen.lineFeed screen

              Expect.isEmpty (Screen.scrollback screen) "no scrollback"
          }

          test "alternate screen is isolated and restores the primary screen" {
              let screen = Screen.create (size 10 3) 100
              write "P" screen
              Screen.setPrivateMode 1049 true screen
              Screen.setCursorPosition 0 0 screen
              write "A" screen

              Expect.isTrue (Screen.modes screen).AlternateScreen "alternate active"
              Expect.equal ((linesText screen)[0]) "A" "alternate text"

              Screen.setPrivateMode 1049 false screen

              Expect.isFalse (Screen.modes screen).AlternateScreen "primary active"
              Expect.equal ((linesText screen)[0]) "P" "primary text"
              Expect.equal (Screen.cursor screen).Column 1 "cursor restored"
          }

          test "resize reflows soft wrapped lines" {
              let screen = Screen.create (size 5 3) 100
              write "abcdefgh" screen
              Expect.isTrue ((Screen.lines screen).[0].Wrapped) "wrapped before resize"

              Screen.resize (size 10 3) screen

              Expect.equal ((linesText screen)[0]) "abcdefgh" "reflowed text"
              Expect.isFalse ((Screen.lines screen).[0].Wrapped) "single line"
              Expect.equal (Screen.cursor screen).Row 0 "cursor row"
              Expect.equal (Screen.cursor screen).Column 8 "cursor column"
          }

          test "width shrink rewraps and maps the cursor" {
              let screen = Screen.create (size 10 3) 100
              write "abcdefgh" screen
              Screen.resize (size 5 3) screen

              Expect.equal (linesText screen) [| "abcde"; "fgh"; "" |] "shrunk lines"
              Expect.isTrue ((Screen.lines screen).[0].Wrapped) "soft wrap set"
              Expect.equal (Screen.cursor screen).Row 1 "cursor row"
              Expect.equal (Screen.cursor screen).Column 3 "cursor column"
          }

          test "reflow joins a soft wrapped line across the scrollback boundary" {
              let screen = Screen.create (size 5 2) 100
              write "abcdefgh" screen
              Screen.lineFeed screen

              Expect.equal ((linesText screen)[0]) "fgh" "visible continuation"
              Expect.equal (Screen.scrollback screen |> Array.map lineText) [| "abcde" |] "scrollback prefix"

              Screen.resize (size 10 2) screen

              Expect.equal ((linesText screen)[0]) "abcdefgh" "joined line"
              Expect.isEmpty (Screen.scrollback screen) "no split scrollback"
              Expect.equal (Screen.cursor screen).Row 1 "cursor row"
              Expect.equal (Screen.cursor screen).Column 3 "cursor column"
          }

          test "resize keeps hard line breaks hard" {
              let screen = Screen.create (size 5 4) 100
              write "ab" screen
              Screen.carriageReturn screen
              Screen.lineFeed screen
              write "cd" screen

              Screen.resize (size 10 4) screen

              Expect.equal ((linesText screen)[0]) "ab" "first hard line"
              Expect.equal ((linesText screen)[1]) "cd" "second hard line"
          }

          test "resize rows only keeps the top content" {
              let screen = Screen.create (size 5 4) 100
              write "top" screen
              Screen.resize (size 5 2) screen

              Expect.equal ((linesText screen)[0]) "top" "top kept"
              Expect.equal (Screen.lines screen).Length 2 "rows"
          }

          test "selection copy joins soft wrapped lines and trims blanks" {
              let screen = Screen.create (size 6 3) 100
              write "hello " screen
              write "world" screen

              let lines = Screen.lines screen

              Screen.setSelection
                  (Some
                      { Start = { LineId = lines[0].Id; Column = 0 }
                        End = { LineId = lines[1].Id; Column = 4 } })
                  screen

              Expect.equal (Screen.copySelection screen) "helloworld" "copied text"
          }

          test "selection copy keeps hard line breaks" {
              let screen = Screen.create (size 6 2) 100
              write "ab" screen
              Screen.carriageReturn screen
              Screen.lineFeed screen
              write "cd" screen

              let lines = Screen.lines screen

              Screen.setSelection
                  (Some
                      { Start = { LineId = lines[0].Id; Column = 0 }
                        End = { LineId = lines[1].Id; Column = 1 } })
                  screen

              Expect.equal (Screen.copySelection screen) "ab\ncd" "copied text"
          }

          test "selection copy returns empty without a selection" {
              let screen = Screen.create (size 6 2) 100
              write "abc" screen

              Expect.equal (Screen.copySelection screen) "" "empty copy"
          }

          test "snapshot at offset exposes scrollback with stable ids" {
              let screen = Screen.create (size 5 2) 100
              write "one" screen
              Screen.nextLine screen
              write "two" screen
              Screen.nextLine screen
              write "three" screen
              Screen.nextLine screen

              let live = Screen.snapshotAt 0 screen
              let oneUp = Screen.snapshotAt 1 screen
              let top = Screen.snapshotAt 99 screen

              Expect.equal (live.Lines |> Array.map lineText) [| "three"; "" |] "live view"
              Expect.equal (oneUp.Lines |> Array.map lineText) [| "two"; "three" |] "one line up"
              Expect.equal (top.Lines |> Array.map lineText) [| "one"; "two" |] "clamped top"
              Expect.equal oneUp.Lines[1].Id live.Lines[0].Id "stable live id"
              Expect.isFalse oneUp.Cursor.Visible "cursor hidden while scrolled"
              Expect.isTrue live.Cursor.Visible "cursor visible live"
          }

          test "tabs use eight column stops" {
              let screen = Screen.create (size 20 1) 100
              Screen.tab screen
              Expect.equal (Screen.cursor screen).Column 8 "first stop"
              Screen.tab screen
              Expect.equal (Screen.cursor screen).Column 16 "second stop"
              Screen.tab screen
              Expect.equal (Screen.cursor screen).Column 19 "last column"
          }

          test "custom tab stops and clearing all stops" {
              let screen = Screen.create (size 20 1) 100
              Screen.setCursorPosition 3 0 screen
              Screen.setTabStop screen
              Screen.setCursorPosition 0 0 screen
              Screen.tab screen
              Expect.equal (Screen.cursor screen).Column 3 "custom stop"

              Screen.clearAllTabStops screen
              Screen.setCursorPosition 0 0 screen
              Screen.tab screen
              Expect.equal (Screen.cursor screen).Column 19 "last column"
          }

          test "save and restore cursor keeps pen and position" {
              let screen = Screen.create (size 10 3) 100
              Screen.setCursorPosition 3 1 screen
              Screen.setForeground (TerminalColor.Indexed 1) screen
              Screen.saveCursor screen
              Screen.setCursorPosition 0 0 screen
              Screen.setForeground TerminalColor.Default screen
              Screen.restoreCursor screen

              Expect.equal (Screen.cursor screen).Column 3 "column"
              Expect.equal (Screen.cursor screen).Row 1 "row"
              Expect.equal (Screen.pen screen).Foreground (TerminalColor.Indexed 1) "pen"
          }

          test "cursor movement stays inside the grid" {
              let screen = Screen.create (size 8 4) 100
              Screen.moveLeft 100 screen
              Screen.moveUp 100 screen
              Expect.equal (Screen.cursor screen).Column 0 "left bound"
              Expect.equal (Screen.cursor screen).Row 0 "top bound"

              Screen.moveRight 100 screen
              Screen.moveDown 100 screen
              Expect.equal (Screen.cursor screen).Column 7 "right bound"
              Expect.equal (Screen.cursor screen).Row 3 "bottom bound"
          }

          test "title and working directory are stored" {
              let screen = Screen.create (size 8 2) 100
              Screen.setTitle (Some "shell") screen
              Screen.setWorkingDirectory (Some "/tmp/project") screen

              Expect.equal (Screen.title screen) (Some "shell") "title"
              Expect.equal (Screen.workingDirectory screen) (Some "/tmp/project") "cwd"
          }

          test "snapshot copies line cells" {
              let screen = Screen.create (size 5 2) 100
              write "abc" screen
              let snapshot = Screen.snapshot screen

              snapshot.Lines[0].Cells[ 0 ] <-
                  { snapshot.Lines[0].Cells[0] with
                      Text = "z" }

              Expect.equal (Screen.lines screen).[0].Cells[0].Text "a" "snapshot detached"
          } ]
