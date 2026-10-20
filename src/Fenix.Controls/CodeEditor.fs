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
    | Attribute
    | MultiLineComment
    | MultiLineString
    | QuotedIdentifier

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

    type private TokenizerState =
        { BlockCommentDepth: int
          InTripleString: bool
          InAttribute: bool }

    let private initialState =
        { BlockCommentDepth = 0
          InTripleString = false
          InAttribute = false }

    let private tokenizeLineWithState (state: TokenizerState) (line: string) =
        if String.IsNullOrEmpty line then
            [||], state
        else
            let tokens = ResizeArray<FSharpToken>()
            let len = line.Length
            let mutable i = 0
            let mutable blockDepth = state.BlockCommentDepth
            let mutable inTripleString = state.InTripleString
            let mutable inAttribute = state.InAttribute

            let add kind start stop =
                if stop > start then
                    tokens.Add(
                        { Kind = kind
                          Text = line.Substring(start, stop - start)
                          StartCol = start
                          Length = stop - start }
                    )

            let scanString start =
                let mutable j = start + 1
                let mutable closed = false

                while not closed && j < len do
                    if line.[j] = '\\' && j + 1 < len then
                        j <- j + 2
                    elif line.[j] = '"' then
                        j <- j + 1
                        closed <- true
                    else
                        j <- j + 1

                j

            let scanTripleString start =
                let mutable j = start
                let mutable closed = false

                while not closed && j + 2 < len do
                    if line.[j] = '"' && line.[j + 1] = '"' && line.[j + 2] = '"' then
                        j <- j + 3
                        closed <- true
                    else
                        j <- j + 1

                (if closed then j else len), closed

            let scanBlockComment start initialDepth =
                let mutable depth = initialDepth
                let mutable j = start

                while depth > 0 && j < len do
                    if j + 1 < len && line.[j] = '(' && line.[j + 1] = '*' then
                        depth <- depth + 1
                        j <- j + 2
                    elif j + 1 < len && line.[j] = '*' && line.[j + 1] = ')' then
                        depth <- depth - 1
                        j <- j + 2
                    else
                        j <- j + 1

                depth, j

            let tryCharLiteral start =
                if start + 2 < len && line.[start + 1] = '\\' then
                    if start + 3 < len && line.[start + 3] = '\'' then
                        Some(start + 4)
                    elif start + 7 < len && line.[start + 2] = 'u' && line.[start + 7] = '\'' then
                        Some(start + 8)
                    else
                        None
                elif start + 2 < len && line.[start + 2] = '\'' && line.[start + 1] <> '\'' then
                    Some(start + 3)
                else
                    None

            let scanQuotedIdentifier start =
                let mutable j = start + 2
                let mutable closed = false

                while not closed && j + 1 < len do
                    if line.[j] = '`' && line.[j + 1] = '`' then
                        j <- j + 2
                        closed <- true
                    else
                        j <- j + 1

                if closed then j else len

            let scanAttribute start =
                let mutable j = start
                let mutable closed = false

                while not closed && j < len do
                    if j + 1 < len && line.[j] = '>' && line.[j + 1] = ']' then
                        j <- j + 2
                        closed <- true
                    elif line.[j] = '"' then
                        j <- scanString j
                    elif line.[j] = '\'' then
                        match tryCharLiteral j with
                        | Some stop -> j <- stop
                        | None -> j <- j + 1
                    elif j + 1 < len && line.[j] = '(' && line.[j + 1] = '*' then
                        let _, stop = scanBlockComment (j + 2) 1
                        j <- stop
                    else
                        j <- j + 1

                j, closed

            while i < len do
                if inTripleString then
                    let stop, closed = scanTripleString i
                    add MultiLineString i stop
                    i <- stop
                    inTripleString <- not closed
                elif blockDepth > 0 then
                    let depth, stop = scanBlockComment i blockDepth
                    add MultiLineComment i stop
                    i <- stop
                    blockDepth <- depth
                elif inAttribute then
                    let stop, closed = scanAttribute i
                    add Attribute i stop
                    i <- stop
                    inAttribute <- not closed
                elif i + 1 < len && line.[i] = '/' && line.[i + 1] = '/' then
                    add Comment i len
                    i <- len
                elif i + 1 < len && line.[i] = '(' && line.[i + 1] = '*' then
                    let depth, stop = scanBlockComment (i + 2) 1
                    add MultiLineComment i stop
                    i <- stop
                    blockDepth <- depth
                elif i + 2 < len && line.[i] = '"' && line.[i + 1] = '"' && line.[i + 2] = '"' then
                    let stop, closed = scanTripleString (i + 3)
                    add MultiLineString i stop
                    i <- stop
                    inTripleString <- not closed
                elif i + 1 < len && line.[i] = '`' && line.[i + 1] = '`' then
                    let stop = scanQuotedIdentifier i
                    add QuotedIdentifier i stop
                    i <- stop
                elif i + 1 < len && line.[i] = '[' && line.[i + 1] = '<' then
                    let stop, closed = scanAttribute (i + 2)
                    add Attribute i stop
                    i <- stop
                    inAttribute <- not closed
                elif line.[i] = '\'' then
                    match tryCharLiteral i with
                    | Some stop ->
                        add StringLiteral i stop
                        i <- stop
                    | None ->
                        add Punctuation i (i + 1)
                        i <- i + 1
                elif line.[i] = '"' then
                    let stop = scanString i
                    add StringLiteral i stop
                    i <- stop
                elif Char.IsWhiteSpace line.[i] then
                    let start = i

                    while i < len && Char.IsWhiteSpace line.[i] do
                        i <- i + 1

                    add PlainText start i
                elif Char.IsDigit line.[i] then
                    let start = i

                    while i < len && (Char.IsLetterOrDigit line.[i] || line.[i] = '.' || line.[i] = 'f') do
                        i <- i + 1

                    add NumberLiteral start i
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

            tokens.ToArray(),
            { BlockCommentDepth = blockDepth
              InTripleString = inTripleString
              InAttribute = inAttribute }

    let tokenizeDocument (source: string) : FSharpToken[][] =
        let lines = source.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n')
        let result = ResizeArray<FSharpToken[]>(lines.Length)
        let mutable state = initialState

        for line in lines do
            let tokens, nextState = tokenizeLineWithState state line
            result.Add tokens
            state <- nextState

        result.ToArray()

    let tokenizeLine (line: string) : FSharpToken[] =
        let tokens, _ = tokenizeLineWithState initialState line
        tokens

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

    let private toEditState (state: CodeEditorState) =
        { Buffer = state.Buffer
          Caret = state.Cursor
          Anchor = state.Selection |> Option.map (fun selection -> selection.Start)
          UndoStack = []
          RedoStack = []
          LastEdit = None }

    let private fromEditState (state: CodeEditorState) (edited: EditState) =
        { state with
            Buffer = edited.Buffer
            Cursor = edited.Caret
            Selection =
                edited.Anchor
                |> Option.bind (fun anchor ->
                    if anchor = edited.Caret then
                        None
                    else
                        Some { Start = anchor; End = edited.Caret }) }

    let private applyEdit (state: CodeEditorState) (edited: EditState) =
        let currentText = TextBuffer.toString state.Buffer
        let updated = fromEditState state edited

        if TextBuffer.toString updated.Buffer = currentText then
            updated
        else
            { updated with
                UndoStack = currentText :: state.UndoStack
                RedoStack = [] }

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
        | Attribute -> Color.rgb 216uy 160uy 223uy
        | MultiLineComment -> Color.rgb 87uy 166uy 74uy
        | MultiLineString -> Color.rgb 214uy 157uy 133uy
        | QuotedIdentifier -> Color.rgb 220uy 220uy 170uy

    let handleKeyDown
        (key: Key)
        (modifiers: KeyModifiers)
        (state: CodeEditorState)
        : CodeEditorState * EditorAction option =
        let buf = state.Buffer
        let cur = state.Cursor
        let editState = toEditState state

        let pushUndo (newState: CodeEditorState) =
            let prevText = TextBuffer.toString buf

            { newState with
                UndoStack = prevText :: state.UndoStack
                RedoStack = [] }

        let move (movement: bool -> EditState -> EditState) =
            let edited = movement modifiers.Shift editState
            fromEditState state edited, Some(SelectMove edited.Caret)

        let edit (operation: EditState -> EditState) =
            applyEdit state (operation editState), None

        match key with
        | Key.ArrowLeft ->
            move (fun selecting current ->
                if modifiers.Ctrl then
                    Editing.moveWordLeft selecting current
                else
                    Editing.moveLeft selecting current)
        | Key.ArrowRight ->
            move (fun selecting current ->
                if modifiers.Ctrl then
                    Editing.moveWordRight selecting current
                else
                    Editing.moveRight selecting current)
        | Key.ArrowUp -> move Editing.moveUp
        | Key.ArrowDown -> move Editing.moveDown
        | Key.Home when modifiers.Ctrl -> move Editing.moveToDocumentStart
        | Key.Home -> move Editing.moveToLineStart
        | Key.End when modifiers.Ctrl -> move Editing.moveToDocumentEnd
        | Key.End -> move Editing.moveToLineEnd
        | Key.Backspace when modifiers.Ctrl -> edit Editing.deleteWordLeft
        | Key.Backspace -> edit Editing.deleteBackward
        | Key.Delete when modifiers.Ctrl -> edit Editing.deleteWordRight
        | Key.Delete -> edit Editing.deleteForward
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
                    let selected = Editing.selectAll editState
                    fromEditState state selected, None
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
        if String.IsNullOrEmpty text then
            state
        else
            let currentText = TextBuffer.toString state.Buffer
            let edited = Editing.insertText text (toEditState state)
            let updated = fromEditState state edited

            if TextBuffer.toString updated.Buffer = currentText then
                updated
            else
                { updated with
                    UndoStack = currentText :: state.UndoStack
                    RedoStack = [] }

    let create (state: CodeEditorState) (onChanged: CodeEditorState -> unit) (props: Prop list) : Element =
        let lines = state.Buffer.Lines
        let lineTokens = FSharpTokenizer.tokenizeDocument (TextBuffer.toString state.Buffer)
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

            let tokens = if idx < lineTokens.Length then lineTokens.[idx] else [||]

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

        let copyText () =
            match Editing.copy (toEditState state) with
            | Some payload, _ -> payload.Text
            | None, _ -> ""

        let cutText () =
            match Editing.cut (toEditState state) with
            | Some payload, edited ->
                onChanged (applyEdit state edited)
                payload.Text
            | None, _ -> ""

        let pasteText value = onChanged (handleTextInput value state)

        let editorProps =
            [ key "codeEditor"
              onClick (fun () -> ())
              onKeyDown handleKey
              onTextChanged (fun text -> onChanged (handleTextInput text state))
              onCopy copyText
              onCut cutText
              onPaste pasteText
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
