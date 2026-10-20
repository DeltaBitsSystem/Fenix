module Fenix.Controls.Tests.EditingTests

open Expecto
open Fenix.Controls.Editor

let private position line column = { Line = line; Column = column }

let private withCaret line column text =
    { Editing.ofText text with
        Caret = position line column }

let private withSelection startLine startColumn endLine endColumn text =
    { Editing.ofText text with
        Caret = position endLine endColumn
        Anchor = Some(position startLine startColumn) }

let tests =
    testList
        "Editing"
        [ test "insertText inserts at the caret and moves it" {
              let state = withCaret 0 1 "ac"
              let updated = Editing.insertText "b" state
              Expect.equal (Editing.text updated) "abc" "Text should contain the insertion"
              Expect.equal updated.Caret (position 0 2) "Caret should follow the inserted text"
          }

          test "insertText replaces the selection" {
              let state = withSelection 0 1 0 4 "hello"
              let updated = Editing.insertText "X" state
              Expect.equal (Editing.text updated) "hXo" "Selection should be replaced"
              Expect.equal updated.Caret (position 0 2) "Caret should follow the replacement"
              Expect.isNone updated.Anchor "Selection anchor should clear"
          }

          test "insertText handles multiline text" {
              let state = withCaret 0 1 "xy"
              let updated = Editing.insertText "a\nb" state
              Expect.equal (Editing.text updated) "xa\nby" "Multiline insertion should preserve the suffix"
              Expect.equal updated.Caret (position 1 1) "Caret should move to the inserted last line"
          }

          test "deleteBackward removes the previous character" {
              let state = withCaret 0 2 "abc"
              let updated = Editing.deleteBackward state
              Expect.equal (Editing.text updated) "ac" "Previous character should be removed"
              Expect.equal updated.Caret (position 0 1) "Caret should move back"
          }

          test "deleteForward removes the next character" {
              let state = withCaret 0 1 "abc"
              let updated = Editing.deleteForward state
              Expect.equal (Editing.text updated) "ac" "Next character should be removed"
              Expect.equal updated.Caret (position 0 1) "Caret should stay put"
          }

          test "deleteBackward removes a multiline selection" {
              let state = withSelection 0 1 1 1 "ab\ncd"
              let updated = Editing.deleteBackward state
              Expect.equal (Editing.text updated) "ad" "Selected range should be removed"
              Expect.equal updated.Caret (position 0 1) "Caret should move to the selection start"
          }

          test "deleteWordLeft removes the previous word" {
              let state = withCaret 0 9 "let value"
              let updated = Editing.deleteWordLeft state
              Expect.equal (Editing.text updated) "let " "Word before the caret should be removed"
          }

          test "deleteWordRight removes the next word" {
              let state = withCaret 0 4 "let value"
              let updated = Editing.deleteWordRight state
              Expect.equal (Editing.text updated) "let " "Word after the caret should be removed"
          }

          test "moveWordLeft skips whitespace and punctuation" {
              let state = withCaret 0 17 "let value = other"
              let once = Editing.moveWordLeft false state
              Expect.equal once.Caret (position 0 12) "Should land on the last word"
              let twice = Editing.moveWordLeft false once
              Expect.equal twice.Caret (position 0 4) "Should land on the middle word"
              let thrice = Editing.moveWordLeft false twice
              Expect.equal thrice.Caret (position 0 0) "Should land on the first word"
          }

          test "moveWordRight skips whitespace and punctuation" {
              let state = withCaret 0 0 "let value = other"
              let once = Editing.moveWordRight false state
              Expect.equal once.Caret (position 0 4) "Should land on the middle word"
              let twice = Editing.moveWordRight false once
              Expect.equal twice.Caret (position 0 12) "Should land on the last word"
          }

          test "word movement crosses line boundaries" {
              let state = withCaret 1 5 "let value\nother"
              let lineStart = Editing.moveWordLeft false state
              Expect.equal lineStart.Caret (position 1 0) "Should move to the start of the current word"
              let updated = Editing.moveWordLeft false lineStart
              Expect.equal updated.Caret (position 0 4) "Should move to the previous line word"
          }

          test "Home and End move within the current line" {
              let state = withCaret 1 3 "abc\ndef"
              let home = Editing.moveToLineStart false state
              Expect.equal home.Caret (position 1 0) "Home should move to the line start"
              let endPos = Editing.moveToLineEnd false home
              Expect.equal endPos.Caret (position 1 3) "End should move to the line end"
          }

          test "document start and end movement" {
              let state = withCaret 1 1 "abc\ndef"
              let start = Editing.moveToDocumentStart false state
              Expect.equal start.Caret (position 0 0) "Should move to the document start"
              let endPos = Editing.moveToDocumentEnd false start
              Expect.equal endPos.Caret (position 1 3) "Should move to the document end"
          }

          test "selectAll selects the whole document" {
              let state = withCaret 0 1 "abc\ndef"
              let selected = Editing.selectAll state
              Expect.equal selected.Caret (position 1 3) "Caret should be at the document end"
              Expect.equal selected.Anchor (Some(position 0 0)) "Anchor should be at the document start"
              Expect.equal (Editing.selectedText selected) (Some "abc\ndef") "Whole document should be selected"
          }

          test "shift movement extends the selection anchor" {
              let state = withCaret 0 0 "hello"
              let once = Editing.moveRight true state
              let twice = Editing.moveRight true once
              Expect.equal twice.Caret (position 0 2) "Caret should move twice"
              Expect.equal twice.Anchor (Some(position 0 0)) "Anchor should stay at the start"
              Expect.equal (Editing.selectedText twice) (Some "he") "Selected text should cover the movement"
          }

          test "copy returns the selection and ends the typing burst" {
              let state = withSelection 0 0 0 2 "hello"
              let payload, copied = Editing.copy state
              Expect.equal payload (Some { Text = "he" }) "Copy should return the selected text"
              Expect.isNone copied.LastEdit "Copy should end a typing burst"
              Expect.equal (Editing.text copied) "hello" "Copy should not change the text"
          }

          test "cut removes the selection and returns the payload" {
              let state = withSelection 0 0 0 2 "hello"
              let payload, cut = Editing.cut state
              Expect.equal payload (Some { Text = "he" }) "Cut should return the selected text"
              Expect.equal (Editing.text cut) "llo" "Cut should remove the selection"
              Expect.equal cut.Caret (position 0 0) "Caret should move to the selection start"
          }

          test "paste replaces the selection and returns the payload on undo" {
              let state = withSelection 0 0 0 2 "hello"
              let pasted = Editing.paste { Text = "XY" } state
              Expect.equal (Editing.text pasted) "XYllo" "Paste should replace the selection"
              let undone = Editing.undo pasted
              Expect.equal (Editing.text undone) "hello" "Undo should restore the replaced text"
              Expect.equal (Editing.selectedText undone) (Some "he") "Undo should restore the selection"
          }

          test "typing burst coalesces into one undo group" {
              let start = Editing.ofText ""

              let typed =
                  start
                  |> Editing.insertText "a"
                  |> Editing.insertText "b"
                  |> Editing.insertText "c"

              Expect.equal (Editing.text typed) "abc" "Text should be typed"
              let undone = Editing.undo typed
              Expect.equal (Editing.text undone) "" "One undo should remove the whole burst"
              Expect.isFalse (Editing.canUndo undone) "The burst should be a single undo group"
              let redone = Editing.redo undone
              Expect.equal (Editing.text redone) "abc" "Redo should restore the burst"
          }

          test "navigation ends the typing burst" {
              let start = Editing.ofText ""

              let typed =
                  start
                  |> Editing.insertText "a"
                  |> Editing.moveLeft false
                  |> Editing.insertText "b"

              Expect.equal (Editing.text typed) "ba" "Text should be inserted at the moved caret"
              let undone = Editing.undo typed
              Expect.equal (Editing.text undone) "a" "Only the second burst should be undone"
              let undoneAgain = Editing.undo undone
              Expect.equal (Editing.text undoneAgain) "" "The first burst should be the second undo group"
          }

          test "clipboard paste ends the typing burst" {
              let start = Editing.ofText ""
              let typed = start |> Editing.insertText "a" |> Editing.pasteText "bc"
              Expect.equal (Editing.text typed) "abc" "Paste should append at the caret"
              let undone = Editing.undo typed
              Expect.equal (Editing.text undone) "a" "Paste should be its own undo group"
              let undoneAgain = Editing.undo undone
              Expect.equal (Editing.text undoneAgain) "" "Typing should be the second undo group"
          }

          test "deletion is its own undo group" {
              let start = withCaret 0 3 "abc"
              let deleted = Editing.deleteBackward start
              let undone = Editing.undo deleted
              Expect.equal (Editing.text undone) "abc" "Undo should restore the deleted character"
              Expect.isFalse (Editing.canUndo undone) "Deletion should be a single undo group"
          }

          test "newline insertion ends the typing burst" {
              let start = Editing.ofText ""

              let typed =
                  start
                  |> Editing.insertText "a"
                  |> Editing.insertText "\n"
                  |> Editing.insertText "b"

              let undone = Editing.undo typed
              Expect.equal (Editing.text undone) "a\n" "Only the last insertion should be undone"
              let undoneAgain = Editing.undo undone
              Expect.equal (Editing.text undoneAgain) "a" "Newline should be a separate group"
              let undoneThrice = Editing.undo undoneAgain
              Expect.equal (Editing.text undoneThrice) "" "The first character should be the last group"
          } ]
