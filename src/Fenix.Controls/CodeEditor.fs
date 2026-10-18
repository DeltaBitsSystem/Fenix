namespace Fenix.Controls

open System
open Fenix.Core
open Fenix.Render
open Fenix.Layout
open Fenix.Dsl
open Fenix.Dsl.Leaves
open Fenix.Dsl.Props
open Fenix.Controls.Editor
open Fenix.Platform

type FSharpTokenKind =
    | Keyword
    | StringLiteral
    | Comment
    | NumberLiteral
    | TypeName
    | FunctionName
    | Operator
    | Punctuation
    | PlainText

type FSharpToken =
    { Kind: FSharpTokenKind
      Text: string
      StartCol: int
      Length: int }

module FSharpTokenizer =
    let keywords =
        set
            [ "let"
              "rec"
              "type"
              "module"
              "open"
              "match"
              "with"
              "if"
              "then"
              "else"
              "elif"
              "fun"
              "function"
              "try"
              "finally"
              "for"
              "to"
              "downto"
              "do"
              "while"
              "yield"
              "return"
              "use"
              "mutable"
              "member"
              "override"
              "static"
              "interface"
              "inherit"
              "abstract"
              "val"
              "and"
              "as"
              "global"
              "namespace"
              "private"
              "public"
              "internal"
              "true"
              "false"
              "null"
              "of"
              "in"
              "struct"
              "class"
              "begin"
              "end" ]

    let isPascalCase (s: string) =
        not (String.IsNullOrEmpty s) && Char.IsUpper s.[0]

    let tokenizeLine (line: string) : FSharpToken[] =
        if String.IsNullOrEmpty line then
            [||]
        else
            let tokens = ResizeArray<FSharpToken>()
            let len = line.Length
            let mutable i = 0

            while i < len do
                if i + 1 < len && line.[i] = '/' && line.[i + 1] = '/' then
                    let commentText = line.Substring(i)

                    tokens.Add(
                        { Kind = Comment
                          Text = commentText
                          StartCol = i
                          Length = len - i }
                    )

                    i <- len
                elif line.[i] = '"' then
                    let start = i
                    i <- i + 1

                    while i < len && line.[i] <> '"' do
                        if line.[i] = '\\' && i + 1 < len then
                            i <- i + 2
                        else
                            i <- i + 1

                    if i < len && line.[i] = '"' then
                        i <- i + 1

                    let strText = line.Substring(start, i - start)

                    tokens.Add(
                        { Kind = StringLiteral
                          Text = strText
                          StartCol = start
                          Length = strText.Length }
                    )
                elif Char.IsWhiteSpace line.[i] then
                    let start = i

                    while i < len && Char.IsWhiteSpace line.[i] do
                        i <- i + 1

                    let wsText = line.Substring(start, i - start)

                    tokens.Add(
                        { Kind = PlainText
                          Text = wsText
                          StartCol = start
                          Length = wsText.Length }
                    )
                elif Char.IsDigit line.[i] then
                    let start = i

                    while i < len && (Char.IsLetterOrDigit line.[i] || line.[i] = '.' || line.[i] = 'f') do
                        i <- i + 1

                    let numText = line.Substring(start, i - start)

                    tokens.Add(
                        { Kind = NumberLiteral
                          Text = numText
                          StartCol = start
                          Length = numText.Length }
                    )
                elif Char.IsLetter line.[i] || line.[i] = '_' then
                    let start = i

                    while i < len && (Char.IsLetterOrDigit line.[i] || line.[i] = '_') do
                        i <- i + 1

                    let ident = line.Substring(start, i - start)

                    let kind =
                        if keywords.Contains ident then Keyword
                        elif isPascalCase ident then TypeName
                        else PlainText

                    tokens.Add(
                        { Kind = kind
                          Text = ident
                          StartCol = start
                          Length = ident.Length }
                    )
                else
                    let ch = string line.[i]
                    let kind = if "=+-*/<>|&!%^".Contains ch then Operator else Punctuation

                    tokens.Add(
                        { Kind = kind
                          Text = ch
                          StartCol = i
                          Length = 1 }
                    )

                    i <- i + 1

            tokens.ToArray()

type EditorAction =
    | SelectMove of Position
    | OpenSearch

type CodeEditorState =
    { Buffer: TextBuffer
      SavedText: string option
      Cursor: Position
      Selection: Selection option
      ScrollTopLine: int
      UndoStack: string list
      RedoStack: string list
      IsFocused: bool
      TabSize: int }

module CodeEditorState =
    let empty =
        { Buffer = TextBuffer.empty
          SavedText = Some ""
          Cursor = { Line = 0; Column = 0 }
          Selection = None
          ScrollTopLine = 0
          UndoStack = []
          RedoStack = []
          IsFocused = false
          TabSize = 4 }

    let ofText (text: string) =
        { Buffer = TextBuffer.ofString text
          SavedText = Some text
          Cursor = { Line = 0; Column = 0 }
          Selection = None
          ScrollTopLine = 0
          UndoStack = []
          RedoStack = []
          IsFocused = false
          TabSize = 4 }

    let ofUnsavedText (text: string) = { ofText text with SavedText = None }

    let text (state: CodeEditorState) = TextBuffer.toString state.Buffer

    let isDirty state = state.SavedText <> Some(text state)

    let markSaved text state = { state with SavedText = Some text }

module CodeEditor =

    let getTokenColor (theme: ExtendedTheme) (kind: FSharpTokenKind) =
        match kind with
        | Keyword -> Color.rgb 86uy 156uy 214uy
        | StringLiteral -> Color.rgb 214uy 157uy 133uy
        | Comment -> Color.rgb 87uy 166uy 74uy
        | NumberLiteral -> Color.rgb 181uy 206uy 168uy
        | TypeName -> Color.rgb 78uy 201uy 176uy
        | FunctionName -> Color.rgb 220uy 220uy 170uy
        | Operator -> Color.rgb 212uy 212uy 212uy
        | Punctuation -> Color.rgb 160uy 160uy 160uy
        | PlainText -> theme.Text.Primary.Color

    let handleKeyDown
        (key: Key)
        (modifiers: KeyModifiers)
        (state: CodeEditorState)
        : CodeEditorState * EditorAction option =
        let buf = state.Buffer
        let cur = state.Cursor

        let select (newPos: Position) =
            if modifiers.Shift then
                let anchor =
                    state.Selection |> Option.map (fun s -> s.Start) |> Option.defaultValue cur

                { state with
                    Cursor = newPos
                    Selection = Some { Start = anchor; End = newPos } }
            else
                { state with
                    Cursor = newPos
                    Selection = None }

        let pushUndo (newState: CodeEditorState) =
            let prevText = TextBuffer.toString buf

            { newState with
                UndoStack = prevText :: state.UndoStack
                RedoStack = [] }

        match key with
        | Key.ArrowLeft ->
            let newPos = Cursor.moveLeft buf cur
            select newPos, Some(SelectMove newPos)
        | Key.ArrowRight ->
            let newPos = Cursor.moveRight buf cur
            select newPos, Some(SelectMove newPos)
        | Key.ArrowUp ->
            let newPos = Cursor.moveUp cur
            select newPos, Some(SelectMove newPos)
        | Key.ArrowDown ->
            let newPos = Cursor.moveDown buf cur
            select newPos, Some(SelectMove newPos)
        | Key.Home ->
            let newPos = Cursor.moveToLineStart cur
            select newPos, Some(SelectMove newPos)
        | Key.End ->
            let newPos = Cursor.moveToLineEnd buf cur
            select newPos, Some(SelectMove newPos)
        | Key.Backspace ->
            if Selection.isEmpty (state.Selection |> Option.defaultValue { Start = cur; End = cur }) then
                if cur.Column > 0 || cur.Line > 0 then
                    let delStart = Cursor.moveLeft buf cur
                    let newBuf = TextBuffer.deleteRange delStart cur buf

                    pushUndo
                        { state with
                            Buffer = newBuf
                            Cursor = delStart },
                    None
                else
                    state, None
            else
                let sel = state.Selection.Value
                let n = Selection.normalize sel
                let newBuf = TextBuffer.deleteRange n.Start n.End buf

                pushUndo
                    { state with
                        Buffer = newBuf
                        Cursor = n.Start
                        Selection = None },
                None
        | Key.Delete ->
            if Selection.isEmpty (state.Selection |> Option.defaultValue { Start = cur; End = cur }) then
                let lineLen = TextBuffer.lineLength cur.Line buf

                if cur.Column < lineLen || cur.Line < TextBuffer.lineCount buf - 1 then
                    let delEnd = Cursor.moveRight buf cur
                    let newBuf = TextBuffer.deleteRange cur delEnd buf
                    pushUndo { state with Buffer = newBuf }, None
                else
                    state, None
            else
                let sel = state.Selection.Value
                let n = Selection.normalize sel
                let newBuf = TextBuffer.deleteRange n.Start n.End buf

                pushUndo
                    { state with
                        Buffer = newBuf
                        Cursor = n.Start
                        Selection = None },
                None
        | Key.Enter ->
            let indent =
                TextBuffer.getLine cur.Line buf |> Seq.takeWhile Char.IsWhiteSpace |> Seq.length

            let newBuf =
                TextBuffer.insertText cur (System.Environment.NewLine + String(' ', indent)) buf

            let newPos = { Line = cur.Line + 1; Column = indent }

            pushUndo
                { state with
                    Buffer = newBuf
                    Cursor = newPos },
            None
        | Key.Tab ->
            let spaces = String(' ', state.TabSize)
            let newBuf = TextBuffer.insertText cur spaces buf

            let newPos =
                { cur with
                    Column = cur.Column + state.TabSize }

            pushUndo
                { state with
                    Buffer = newBuf
                    Cursor = newPos },
            None
        | _ ->
            if modifiers.Ctrl then
                match key with
                | Key.KeyA ->
                    let startPos = { Line = 0; Column = 0 }

                    let endPos =
                        { Line = TextBuffer.lineCount buf - 1
                          Column = TextBuffer.lineLength (TextBuffer.lineCount buf - 1) buf }

                    { state with
                        Selection = Some { Start = startPos; End = endPos }
                        Cursor = endPos },
                    None
                | Key.KeyZ ->
                    match state.UndoStack with
                    | prev :: rest ->
                        let currentText = TextBuffer.toString buf
                        let newBuf = TextBuffer.ofString prev
                        let newCursor = Cursor.clampToBuffer newBuf cur

                        { state with
                            Buffer = newBuf
                            Cursor = newCursor
                            UndoStack = rest
                            RedoStack = currentText :: state.RedoStack },
                        None
                    | [] -> state, None
                | Key.KeyY ->
                    match state.RedoStack with
                    | next :: rest ->
                        let currentText = TextBuffer.toString buf
                        let newBuf = TextBuffer.ofString next
                        let newCursor = Cursor.clampToBuffer newBuf cur

                        { state with
                            Buffer = newBuf
                            Cursor = newCursor
                            RedoStack = rest
                            UndoStack = currentText :: state.UndoStack },
                        None
                    | [] -> state, None
                | Key.KeyD ->
                    let lineText = TextBuffer.getLine cur.Line buf
                    let newLine = System.Environment.NewLine + lineText

                    let newBuf =
                        TextBuffer.insertText
                            { Line = cur.Line
                              Column = TextBuffer.lineLength cur.Line buf }
                            newLine
                            buf

                    let newPos =
                        { Line = cur.Line + 1
                          Column = cur.Column }

                    pushUndo
                        { state with
                            Buffer = newBuf
                            Cursor = newPos },
                    None
                | Key.KeyF -> state, Some OpenSearch
                | _ -> state, None
            else
                state, None

    let handleTextInput (text: string) (state: CodeEditorState) : CodeEditorState =
        let currentText = TextBuffer.toString state.Buffer

        let buffer, insertionPoint =
            match state.Selection with
            | Some selection when not (Selection.isEmpty selection) ->
                let normalized = Selection.normalize selection
                TextBuffer.deleteRange normalized.Start normalized.End state.Buffer, normalized.Start
            | _ -> state.Buffer, state.Cursor

        let newBuf = TextBuffer.insertText insertionPoint text buffer
        let insertedLines = text.Split([| "\r\n"; "\n" |], StringSplitOptions.None)

        let newPos =
            if insertedLines.Length = 1 then
                { insertionPoint with
                    Column = insertionPoint.Column + text.Length }
            else
                { Line = insertionPoint.Line + insertedLines.Length - 1
                  Column = insertedLines.[insertedLines.Length - 1].Length }

        { state with
            Buffer = newBuf
            Cursor = newPos
            Selection = None
            UndoStack = currentText :: state.UndoStack
            RedoStack = [] }

    let create (state: CodeEditorState) (onChanged: CodeEditorState -> unit) (props: Prop list) : Element =
        let lines = state.Buffer.Lines
        let theme = ExtendedTheme.Default
        let fontSize = 14f
        let lineH = 22f

        let runs = ResizeArray<TextRun>()

        for idx = 0 to lines.Length - 1 do
            if idx > 0 then
                runs.Add(
                    { Text = "\n"
                      Style =
                        { FontFamily = "Consolas, Courier New, monospace"
                          Size = fontSize
                          Color = theme.Text.Primary.Color
                          Bold = false
                          Italic = false } }
                )

            let lineText = lines.[idx]
            let tokens = FSharpTokenizer.tokenizeLine lineText

            if tokens.Length = 0 then
                runs.Add(
                    { Text = " "
                      Style =
                        { FontFamily = "Consolas, monospace"
                          Size = fontSize
                          Color = theme.Text.Secondary.Color
                          Bold = false
                          Italic = false } }
                )
            else
                for token in tokens do
                    runs.Add(
                        { Text = token.Text
                          Style =
                            { FontFamily = "Consolas, Courier New, monospace"
                              Size = fontSize
                              Color = getTokenColor theme token.Kind
                              Bold = (token.Kind = Keyword)
                              Italic = (token.Kind = Comment) } }
                    )

        let data =
            { Runs = runs.ToArray()
              LineHeight = lineH
              ShowLineNumbers = true
              LineNumberColor = Color.rgb 110uy 110uy 110uy
              LineNumberWidth = 48f
              CurrentLine = state.Cursor.Line
              CurrentLineHighlight = Color.rgba 255uy 255uy 255uy 15uy
              Wrap = false }

        let handleKey key modifiers =
            let newState, action = handleKeyDown key modifiers state

            match action with
            | Some(SelectMove pos) -> onChanged { newState with Cursor = pos }
            | Some OpenSearch -> ()
            | None when newState <> state -> onChanged newState
            | None -> ()

        let editorProps =
            [ key "codeEditor"
              onClick (fun () -> ())
              onKeyDown handleKey
              onTextChanged (fun text -> onChanged (handleTextInput text state))
              onFocus (fun () ->
                  if not state.IsFocused then
                      onChanged { state with IsFocused = true })
              onBlur (fun () ->
                  if state.IsFocused then
                      onChanged { state with IsFocused = false }) ]

        vstack
            ([ background { Color = Color.rgb 30uy 30uy 30uy }
               border
                   { Width = 1f
                     Color = Color.rgb 50uy 50uy 50uy }
               cornerRadius 4f
               padding 4f
               overflow Overflow.Scroll ]
             @ editorProps
             @ props)
            [ textBlock
                  (Array.toList data.Runs)
                  [ Props.lineHeight lineH
                    withLineNumbers (Color.rgb 110uy 110uy 110uy) 48f
                    currentLine state.Cursor.Line (Color.rgba 255uy 255uy 255uy 15uy) ] ]
