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

          test "CodeEditor.visibleWindow culls lines from ScrollTopLine" {
              let startLine, endLine = CodeEditor.visibleWindow 100 10 110f 22f
              Expect.equal startLine 10 "The window should start at ScrollTopLine"
              Expect.equal endLine 15 "The window should cover five lines of 22 pixels"
          }

          test "CodeEditor.visibleWindow clamps past the last screen" {
              let startLine, endLine = CodeEditor.visibleWindow 20 18 110f 22f
              Expect.equal startLine 15 "ScrollTopLine should clamp so the window stays full"
              Expect.equal endLine 20 "The window should end at the document end"
          }

          test "CodeEditor.visibleWindow keeps short documents at the top" {
              let startLine, endLine = CodeEditor.visibleWindow 3 5 110f 22f
              Expect.equal startLine 0 "A short document should not scroll"
              Expect.equal endLine 3 "All lines of a short document should be visible"
          }

          test "CodeEditor.clickPosition maps pointer coordinates to a line and column" {
              let buffer = TextBuffer.ofString "let x = 1\nlet y = 2\nlet z = 3"

              let position =
                  CodeEditor.clickPosition buffer 8f 22f 0 { X = 0f; Y = 0f } { X = 42f; Y = 32f }

              Expect.equal position { Line = 1; Column = 5 } "The point should land after 'let y'"
          }

          test "CodeEditor.clickPosition respects ScrollTopLine" {
              let buffer = TextBuffer.ofString "one\ntwo\nthree\nfour"

              let position =
                  CodeEditor.clickPosition buffer 8f 22f 2 { X = 0f; Y = 0f } { X = 16f; Y = 10f }

              Expect.equal position { Line = 2; Column = 2 } "The point should map into the scrolled window"
          }

          test "CodeEditor.clickPosition clamps coordinates to the buffer" {
              let buffer = TextBuffer.ofString "let x = 1\nlet y = 2"

              let before =
                  CodeEditor.clickPosition buffer 8f 22f 0 { X = 0f; Y = 0f } { X = -40f; Y = -40f }

              let after =
                  CodeEditor.clickPosition buffer 8f 22f 0 { X = 0f; Y = 0f } { X = 400f; Y = 400f }

              Expect.equal before { Line = 0; Column = 0 } "Points before the text clamp to the document start"

              Expect.equal after { Line = 1; Column = 9 } "Points after the text clamp to the last line end"
          }

          test "CodeEditor.wordSelection selects the word under the pointer" {
              let buffer = TextBuffer.ofString "let value = 42"

              let selection = CodeEditor.wordSelection buffer { Line = 0; Column = 6 }

              Expect.equal
                  selection
                  (Some
                      { Start = { Line = 0; Column = 4 }
                        End = { Line = 0; Column = 9 } })
                  "The double-click should select 'value'"
          }

          test "CodeEditor.wordSelection prefers the word before a trailing caret" {
              let buffer = TextBuffer.ofString "let value = 42"

              let selection = CodeEditor.wordSelection buffer { Line = 0; Column = 9 }

              Expect.equal
                  selection
                  (Some
                      { Start = { Line = 0; Column = 4 }
                        End = { Line = 0; Column = 9 } })
                  "A caret just after a word should still select that word"
          }

          test "CodeEditor.wordSelection selects punctuation as one character" {
              let buffer = TextBuffer.ofString "let value = 42"

              let selection = CodeEditor.wordSelection buffer { Line = 0; Column = 10 }

              Expect.equal
                  selection
                  (Some
                      { Start = { Line = 0; Column = 10 }
                        End = { Line = 0; Column = 11 } })
                  "Punctuation should select a single character"
          }

          test "CodeEditor.wordSelection returns None on an empty line" {
              let buffer = TextBuffer.ofString "let x = 1\n\nlet y = 2"
              Expect.isNone (CodeEditor.wordSelection buffer { Line = 1; Column = 0 }) "An empty line has no word"
          }

          test "CodeEditor.scrollbarThumb reflects the visible fraction" {
              let track =
                  { X = 100f
                    Y = 10f
                    Width = 8f
                    Height = 400f }

              match CodeEditor.scrollbarThumb track 100 10 0 with
              | Some thumb ->
                  Expect.equal thumb.X 100f "The thumb should sit on the track"
                  Expect.equal thumb.Y 10f "The thumb should start at the top"
                  Expect.equal thumb.Width 8f "The thumb should fill the track width"
                  Expect.equal thumb.Height 40f "Ten visible lines of one hundred should occupy a fifth"
              | None -> failtest "A long document should have a scrollbar"
          }

          test "CodeEditor.scrollbarThumb reaches the bottom at the last line" {
              let track =
                  { X = 100f
                    Y = 10f
                    Width = 8f
                    Height = 100f }

              match CodeEditor.scrollbarThumb track 100 10 90 with
              | Some thumb -> Expect.equal thumb.Y 86f "The thumb should reach the track bottom"
              | None -> failtest "A long document should have a scrollbar"
          }

          test "CodeEditor.scrollbarThumb is absent when the content fits" {
              let track =
                  { X = 100f
                    Y = 10f
                    Width = 8f
                    Height = 100f }

              Expect.isNone (CodeEditor.scrollbarThumb track 10 10 0) "A document that fits should not show a scrollbar"
          }

          test "CodeEditor.create wires pointer interaction" {
              let state = CodeEditorState.ofText "let value = 42"
              let mutable changed = None
              let elem = CodeEditor.create state (fun newState -> changed <- Some newState) []

              Expect.isSome elem.OnPointerDown "The editor should handle pointer presses"
              Expect.isSome elem.OnPointerMove "The editor should handle pointer drags"
              Expect.isSome elem.OnPointerUp "The editor should handle pointer releases"
              Expect.isSome elem.OnScroll "The editor should handle wheel scrolling"

              elem.OnPointerDown.Value { X = 48f; Y = 4f }

              Expect.equal
                  (changed |> Option.map (fun newState -> newState.Cursor))
                  (Some { Line = 0; Column = 6 })
                  "A press should place the caret at the clicked column"

              changed <- None
              elem.OnPointerDown.Value { X = 48f; Y = 4f }

              Expect.equal
                  (changed |> Option.bind (fun newState -> newState.Selection))
                  (Some
                      { Start = { Line = 0; Column = 4 }
                        End = { Line = 0; Column = 9 } })
                  "A second press should select the word under the pointer"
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
          }

          test "FSharpTokenizer.tokenizeLine handles a same-line block comment" {
              let tokens = FSharpTokenizer.tokenizeLine "(* block *)"
              Expect.hasLength tokens 1 "Should have 1 token"
              Expect.equal tokens.[0].Kind MultiLineComment "Token should be MultiLineComment"
              Expect.equal tokens.[0].Text "(* block *)" "Token should cover the comment"
          }

          test "FSharpTokenizer.tokenizeLine handles char literals" {
              let tokens = FSharpTokenizer.tokenizeLine "let c = 'a'"
              let charToken = tokens |> Array.find (fun token -> token.Kind = StringLiteral)
              Expect.equal charToken.Text "'a'" "Char literal should be a string literal token"
          }

          test "FSharpTokenizer.tokenizeDocument handles nested block comments across lines" {
              let fixture =
                  String.concat
                      "\n"
                      [ "(* outer (* nested *) still *) let x = 1"
                        "(* opens"
                        "closes *) let y = 2" ]

              let lines = FSharpTokenizer.tokenizeDocument fixture
              Expect.hasLength lines 3 "Fixture should produce three lines"
              Expect.equal lines.[0].[0].Kind MultiLineComment "First token should be a block comment"
              Expect.equal lines.[0].[0].Text "(* outer (* nested *) still *)" "Nested comment should stay one token"
              Expect.equal lines.[1].[0].Kind MultiLineComment "Unclosed comment should continue to the next line"
              Expect.equal lines.[1].[0].Text "(* opens" "Comment should cover the opening line"
              Expect.equal lines.[2].[0].Kind MultiLineComment "Comment should close on the next line"
              Expect.equal lines.[2].[0].Text "closes *)" "Comment should stop at the closing delimiter"

              Expect.equal
                  (lines.[2] |> Array.find (fun token -> token.Text = "let")).Kind
                  Keyword
                  "Tokenization should resume after the comment"
          }

          test "FSharpTokenizer.tokenizeDocument tracks nested block comments across lines" {
              let fixture =
                  String.concat "\n" [ "(* outer (* inner"; "still inner *) outer *)"; "let x = 1" ]

              let lines = FSharpTokenizer.tokenizeDocument fixture
              Expect.equal lines.[0].[0].Kind MultiLineComment "Outer comment should open"
              Expect.equal lines.[0].[0].Text "(* outer (* inner" "Opening line should include the nested start"
              Expect.equal lines.[1].[0].Kind MultiLineComment "Both comment levels should continue"
              Expect.equal lines.[1].[0].Text "still inner *) outer *)" "Closing line should include both delimiters"

              Expect.equal
                  (lines.[2] |> Array.find (fun token -> token.Text = "let")).Kind
                  Keyword
                  "Code should resume after both levels close"
          }

          test "FSharpTokenizer.tokenizeLine keeps type parameters out of char literals" {
              let tokens = FSharpTokenizer.tokenizeLine "let f (x: 'T) = x"

              Expect.isFalse
                  (tokens |> Array.exists (fun token -> token.Kind = StringLiteral))
                  "Type parameter should not be a char literal"
          }

          test "FSharpTokenizer.tokenizeDocument handles triple-quoted strings" {
              let fixture =
                  String.concat "\n" [ "let triple = \"\"\"first line"; "second line\"\"\" + 1" ]

              let lines = FSharpTokenizer.tokenizeDocument fixture
              Expect.hasLength lines 2 "Fixture should produce two lines"

              Expect.equal lines.[0].[lines.[0].Length - 1].Kind MultiLineString "String should stay open"
              Expect.equal lines.[0].[lines.[0].Length - 1].Text "\"\"\"first line" "Opening segment should be a string"
              Expect.equal lines.[1].[0].Kind MultiLineString "String should continue on the next line"
              Expect.equal lines.[1].[0].Text "second line\"\"\"" "Closing segment should be a string"

              Expect.equal
                  (lines.[1] |> Array.find (fun token -> token.Text = "1")).Kind
                  NumberLiteral
                  "Tokenization should resume after the string"
          }

          test "FSharpTokenizer.tokenizeDocument handles backtick identifiers" {
              let lines = FSharpTokenizer.tokenizeDocument "let ``my identifier`` = 'a'"
              let quoted = lines.[0] |> Array.find (fun token -> token.Kind = QuotedIdentifier)
              Expect.equal quoted.Text "``my identifier``" "Backtick identifier should be one token"

              let charToken = lines.[0] |> Array.find (fun token -> token.Kind = StringLiteral)
              Expect.equal charToken.Text "'a'" "Char literal should be a string literal token"
          }

          test "FSharpTokenizer.tokenizeDocument handles escaped char literals" {
              let fixture = String.concat "\n" [ "let newline = '\\n'"; "let escaped = '\\''" ]
              let lines = FSharpTokenizer.tokenizeDocument fixture
              Expect.equal lines.[0].[lines.[0].Length - 1].Text "'\\n'" "Escaped newline char should tokenize"
              Expect.equal lines.[1].[lines.[1].Length - 1].Text "'\\''" "Escaped quote char should tokenize"
          }

          test "FSharpTokenizer.tokenizeDocument handles attributes with strings" {
              let fixture =
                  String.concat "\n" [ "[<Obsolete(\"old >] value\")>]"; "[<Obsolete("; "    \"message\")>]" ]

              let lines = FSharpTokenizer.tokenizeDocument fixture
              Expect.equal lines.[0].[0].Kind Attribute "Attribute should be one token"

              Expect.equal
                  lines.[0].[0].Text
                  "[<Obsolete(\"old >] value\")>]"
                  "String contents should not close the attribute"

              Expect.equal lines.[1].[0].Kind Attribute "Multiline attribute should continue"
              Expect.equal lines.[2].[0].Kind Attribute "Multiline attribute should close"
              Expect.isTrue (lines.[2].[0].Text.EndsWith(">]")) "Closing delimiter should end the attribute"
          }

          test "FSharpTokenizer.tokenizeDocument handles the combined fixture" {
              let fixture =
                  String.concat
                      "\n"
                      [ "(* outer (* nested *) still *) let x = 1"
                        "let triple = \"\"\"first line"
                        "second line\"\"\" + 1"
                        "let ``my identifier`` = 'a'"
                        "let newline = '\\n'"
                        "let escaped = '\\''"
                        "[<Obsolete(\"old >] value\")>]"
                        "[<Obsolete("
                        "    \"message\")>]"
                        "(* opens"
                        "closes *) let y = 2" ]

              let lines = FSharpTokenizer.tokenizeDocument fixture
              Expect.hasLength lines 11 "Fixture should cover all constructs"
              Expect.equal lines.[0].[0].Kind MultiLineComment "Nested block comment should be first"
              Expect.equal lines.[1].[lines.[1].Length - 1].Kind MultiLineString "Triple string should open"
              Expect.equal lines.[2].[0].Kind MultiLineString "Triple string should close"

              Expect.equal
                  (lines.[3] |> Array.exists (fun token -> token.Kind = QuotedIdentifier))
                  true
                  "Quoted identifier should be present"

              Expect.equal
                  (lines.[4] |> Array.exists (fun token -> token.Kind = StringLiteral))
                  true
                  "Char literal should be present"

              Expect.equal lines.[6].[0].Kind Attribute "Single-line attribute should be present"
              Expect.equal lines.[8].[0].Kind Attribute "Multiline attribute should close"
              Expect.equal lines.[9].[0].Kind MultiLineComment "Block comment should span lines"

              Expect.equal
                  (lines.[10] |> Array.exists (fun token -> token.Kind = Keyword))
                  true
                  "Keywords should resume after the comment"
          } ]
