module Fenix.Controls.Tests.CodeEditorTests

open Expecto
open Fenix.Core
open Fenix.Render
open Fenix.Layout
open Fenix.Dsl
open Fenix.Controls
open Fenix.Controls.Editor
open Fenix.Platform

let tests =
    testList
        "CodeEditor"
        [ test "CodeEditorState.empty has default values" {
              let state = CodeEditorState.empty
              Expect.equal state.Cursor.Line 0 "Cursor line should be 0"
              Expect.equal state.Cursor.Column 0 "Cursor column should be 0"
              Expect.isNone state.Selection "Selection should be None"
              Expect.equal state.ScrollTopLine 0 "ScrollTopLine should be 0"
              Expect.hasLength state.UndoStack 0 "UndoStack should be empty"
              Expect.hasLength state.RedoStack 0 "RedoStack should be empty"
              Expect.isFalse state.IsFocused "IsFocused should be false"
              Expect.equal state.TabSize 4 "TabSize should be 4"
          }

          test "CodeEditorState.ofText sets buffer correctly" {
              let state = CodeEditorState.ofText "hello"
              let text = CodeEditorState.text state
              Expect.equal text "hello" "Text should be 'hello'"
          }

          test "CodeEditorState.text roundtrips" {
              let original = "let x = 42"
              let state = CodeEditorState.ofText original
              let result = CodeEditorState.text state
              Expect.equal result original "Text should roundtrip"
          }

          test "CodeEditor.create returns an Element" {
              let state = CodeEditorState.empty
              let elem = CodeEditor.create state (fun _ -> ()) []
              Expect.isTrue (elem.Children.Length > 0) "Should have children"
          }

          test "CodeEditor.create with text content" {
              let state = CodeEditorState.ofText "let x = 1"
              let elem = CodeEditor.create state (fun _ -> ()) []
              Expect.isTrue (elem.Children.Length > 0) "Should have children"
          }

          test "CodeEditor.create forwards text input through onChanged" {
              let state =
                  { CodeEditorState.ofText "hello" with
                      Cursor = { Line = 0; Column = 5 } }

              let mutable changed = None
              let elem = CodeEditor.create state (fun newState -> changed <- Some newState) []
              elem.OnTextChanged.Value "!"

              Expect.equal
                  (changed |> Option.map CodeEditorState.text)
                  (Some "hello!")
                  "Text input should update the buffer"
          }

          test "CodeEditor text input replaces the active selection" {
              let state =
                  { CodeEditorState.ofText "hello" with
                      Cursor = { Line = 0; Column = 4 }
                      Selection =
                          Some
                              { Start = { Line = 0; Column = 1 }
                                End = { Line = 0; Column = 4 } } }

              let changed = CodeEditor.handleTextInput "X" state

              Expect.equal (CodeEditorState.text changed) "hXo" "Typing should replace selected text"
              Expect.equal changed.Cursor { Line = 0; Column = 2 } "The cursor should follow inserted text"
              Expect.isNone changed.Selection "The replaced selection should clear"
          }

          test "CodeEditor text input inserts multiline text without duplicating lines" {
              let state =
                  { CodeEditorState.ofText "xy" with
                      Cursor = { Line = 0; Column = 1 } }

              let changed = CodeEditor.handleTextInput "a\nb" state

              Expect.equal (CodeEditorState.text changed) "xa\nby" "Multiline insertion should preserve the suffix once"
              Expect.equal changed.Cursor { Line = 1; Column = 1 } "The cursor should move to the inserted final line"
          }

          test "CodeEditor receives keyboard modifiers from the element" {
              let original =
                  { CodeEditorState.ofText "hello" with
                      Cursor = { Line = 0; Column = 5 } }

              let edited = CodeEditor.handleTextInput "!" original
              let mutable changed = None
              let elem = CodeEditor.create edited (fun newState -> changed <- Some newState) []

              elem.OnKeyDown.Value
                  Key.KeyZ
                  { Ctrl = true
                    Shift = false
                    Alt = false
                    Meta = false }

              Expect.equal
                  (changed |> Option.map CodeEditorState.text)
                  (Some "hello")
                  "Ctrl+Z should reach the focused editor"
          }

          test "CodeEditor.handleKeyDown arrow left" {
              let noMod =
                  { Ctrl = false
                    Shift = false
                    Alt = false
                    Meta = false }

              let state =
                  { CodeEditorState.empty with
                      Cursor = { Line = 0; Column = 3 } }

              let _, action = CodeEditor.handleKeyDown Key.ArrowLeft noMod state
              Expect.isSome action "Should produce an action"
          }

          test "CodeEditor.handleKeyDown arrow right" {
              let noMod =
                  { Ctrl = false
                    Shift = false
                    Alt = false
                    Meta = false }

              let state =
                  { CodeEditorState.empty with
                      Cursor = { Line = 0; Column = 0 } }

              let _, action = CodeEditor.handleKeyDown Key.ArrowRight noMod state
              Expect.isSome action "Should produce an action"
          }

          test "FSharpTokenizer.tokenizeLine handles empty line" {
              let tokens = FSharpTokenizer.tokenizeLine ""
              Expect.hasLength tokens 0 "Empty line should produce no tokens"
          }

          test "FSharpTokenizer.tokenizeLine handles keyword" {
              let tokens = FSharpTokenizer.tokenizeLine "let"
              Expect.hasLength tokens 1 "Should have 1 token"
              Expect.equal tokens.[0].Kind Keyword "Token should be Keyword"
          }

          test "FSharpTokenizer.tokenizeLine handles string literal" {
              let tokens = FSharpTokenizer.tokenizeLine "\"hello\""
              Expect.hasLength tokens 1 "Should have 1 token"
              Expect.equal tokens.[0].Kind StringLiteral "Token should be StringLiteral"
          }

          test "FSharpTokenizer.tokenizeLine handles comment" {
              let tokens = FSharpTokenizer.tokenizeLine "// this is a comment"
              Expect.hasLength tokens 1 "Should have 1 token"
              Expect.equal tokens.[0].Kind Comment "Token should be Comment"
          } ]
