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

    type private ClickTracker =
        { mutable LastClickTicks: int64
          mutable LastClickPoint: Point }

    let private clickTrackers =
        System.Collections.Concurrent.ConcurrentDictionary<string, ClickTracker>()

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

    let getTokenColor (theme: Theme) (kind: FSharpTokenKind) =
        match kind with
        | Keyword -> theme.Syntax.Keyword
        | StringLiteral -> theme.Syntax.StringLiteral
        | Comment -> theme.Syntax.Comment
        | NumberLiteral -> theme.Syntax.NumberLiteral
        | TypeName -> theme.Syntax.TypeName
        | FunctionName -> theme.Syntax.FunctionName
        | Operator -> theme.Syntax.Operator
        | Punctuation -> theme.Syntax.Punctuation
        | PlainText -> theme.Text.Primary.Color
        | Attribute -> theme.Syntax.Attribute
        | MultiLineComment -> theme.Syntax.MultiLineComment
        | MultiLineString -> theme.Syntax.MultiLineString
        | QuotedIdentifier -> theme.Syntax.QuotedIdentifier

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
            if modifiers.Ctrl || modifiers.Meta then
                match key with
                | Key.KeyA ->
                    let selected = Editing.selectAll editState
                    fromEditState state selected, None
                | Key.KeyZ when not modifiers.Shift ->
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
                | Key.KeyY
                | Key.KeyZ ->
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

    let visibleWindow
        (lineCount: int)
        (scrollTopLine: int)
        (viewportHeight: float32)
        (lineHeight: float32)
        : int * int =
        if lineCount <= 0 then
            0, 0
        else
            let lineHeight = max 1f lineHeight
            let visibleCount = max 1 (int (floor (viewportHeight / lineHeight)))
            let maxTop = max 0 (lineCount - visibleCount)
            let top = max 0 (min scrollTopLine maxTop)
            top, min lineCount (top + visibleCount)

    let clickPosition
        (buffer: TextBuffer)
        (charWidth: float32)
        (lineHeight: float32)
        (scrollTopLine: int)
        (contentOrigin: Point)
        (point: Point)
        : Position =
        let charWidth = max 1f charWidth
        let lineHeight = max 1f lineHeight
        let lineCount = TextBuffer.lineCount buffer
        let row = scrollTopLine + int (floor ((point.Y - contentOrigin.Y) / lineHeight))
        let line = max 0 (min row (lineCount - 1))
        let column = int (MathF.Round((point.X - contentOrigin.X) / charWidth))

        { Line = line
          Column = max 0 (min column (TextBuffer.lineLength line buffer)) }

    let private isWordCharacter character =
        Char.IsLetterOrDigit character || character = '_' || character = '\''

    let wordSelection (buffer: TextBuffer) (position: Position) : Selection option =
        let line = max 0 (min position.Line (TextBuffer.lineCount buffer - 1))
        let text = TextBuffer.getLine line buffer

        if String.IsNullOrEmpty text then
            None
        else
            let column = max 0 (min position.Column text.Length)

            let anchor =
                if
                    column > 0
                    && (column >= text.Length || not (isWordCharacter text.[column]))
                    && isWordCharacter text.[column - 1]
                then
                    column - 1
                else
                    min column (text.Length - 1)

            if isWordCharacter text.[anchor] then
                let mutable start = anchor
                let mutable stop = anchor

                while start > 0 && isWordCharacter text.[start - 1] do
                    start <- start - 1

                while stop < text.Length && isWordCharacter text.[stop] do
                    stop <- stop + 1

                Some
                    { Start = { Line = line; Column = start }
                      End = { Line = line; Column = stop } }
            else
                Some
                    { Start = { Line = line; Column = anchor }
                      End =
                        { Line = line
                          Column = min text.Length (anchor + 1) } }

    let scrollbarThumb (track: Rect) (totalLines: int) (visibleLines: int) (scrollTopLine: int) : Rect option =
        if totalLines <= 0 || visibleLines <= 0 || totalLines <= visibleLines then
            None
        else
            let visible = min visibleLines totalLines

            let thumbHeight =
                min track.Height (max 24f (track.Height * float32 visible / float32 totalLines))

            let travel = max 0f (track.Height - thumbHeight)
            let maxTop = totalLines - visible
            let ratio = float32 (max 0 (min scrollTopLine maxTop)) / float32 maxTop

            Some
                { X = track.X
                  Y = track.Y + travel * ratio
                  Width = track.Width
                  Height = thumbHeight }

    let createConfigured
        fontSize
        (state: CodeEditorState)
        (onChanged: CodeEditorState -> unit)
        (props: Prop list)
        : Element =
        let lines = state.Buffer.Lines
        let lineTokens = FSharpTokenizer.tokenizeDocument (TextBuffer.toString state.Buffer)
        let fontSize = max 10f (min 24f fontSize)
        let lineH = fontSize + 8f
        let lineNumberWidth = 48f

        let monoStyleOf (theme: Theme) : TextStyle =
            { FontFamily = theme.Typography.MonoFamily
              Size = fontSize
              Color = theme.Text.Primary.Color
              Bold = false
              Italic = false }

        let lineNumberStyleOf (theme: Theme) : TextStyle =
            { FontFamily = theme.Typography.MonoFamily
              Size = 12f
              Color = theme.Editor.LineNumber
              Bold = false
              Italic = false }

        let runsOf (theme: Theme) : TextRun[] =
            let monoStyle = monoStyleOf theme
            let runs = ResizeArray<TextRun>()

            for idx = 0 to lines.Length - 1 do
                if idx > 0 then
                    runs.Add({ Text = "\n"; Style = monoStyle })

                let tokens = if idx < lineTokens.Length then lineTokens.[idx] else [||]

                if tokens.Length = 0 then
                    runs.Add(
                        { Text = " "
                          Style =
                            { monoStyle with
                                Color = theme.Text.Secondary.Color } }
                    )
                else
                    for token in tokens do
                        runs.Add(
                            { Text = token.Text
                              Style =
                                { monoStyle with
                                    Color = getTokenColor theme token.Kind
                                    Bold = (token.Kind = Keyword)
                                    Italic = (token.Kind = Comment) } }
                        )

            runs.ToArray()

        let runsProp (runs: TextRun[]) : Prop =
            fun (element: Element) ->
                { element with
                    TextBlockData =
                        Some
                            { (element.TextBlockData |> Option.defaultValue TextBlockData.Default) with
                                Runs = runs } }

        let mutable renderedRect: Rect option = None
        let mutable charWidth = 8f
        let mutable visibleCapacity = 1

        let renderCallback
            (canvas: ICanvas)
            (element: Element)
            (result: LayoutResult)
            (mt: string -> TextStyle -> TextMetrics)
            =
            let rect = result.Rect
            let theme = element.Theme |> Option.defaultValue Theme.Default
            let monoStyle = monoStyleOf theme
            let lineNumberStyle = lineNumberStyleOf theme
            let scrollbarWidth = theme.Scrollbar.Width
            let padding = element.Style.Padding
            let contentX = rect.X + padding.Left
            let contentY = rect.Y + padding.Top
            let contentWidth = max 0f (rect.Width - padding.Left - padding.Right)
            let contentHeight = max 0f (rect.Height - padding.Top - padding.Bottom)

            let measuredCharWidth =
                let metrics = mt "M" monoStyle
                if metrics.Width > 0f then metrics.Width else 8f

            charWidth <- measuredCharWidth

            let startLine, endLine =
                visibleWindow lines.Length state.ScrollTopLine contentHeight lineH

            visibleCapacity <- max 1 (endLine - startLine)
            renderedRect <- Some rect

            let background =
                element.Background |> Option.defaultValue { Color = theme.Editor.Background }

            canvas.DrawRoundedRect(
                rect,
                element.CornerRadius |> Option.defaultValue 4f,
                Some background,
                element.Border
            )

            canvas.PushClip(rect)

            let textX = contentX + lineNumberWidth
            let trackX = contentX + contentWidth - scrollbarWidth
            let textWidth = max 0f (trackX - textX - 4f)

            canvas.DrawRect(
                { X = contentX
                  Y = contentY
                  Width = lineNumberWidth
                  Height = contentHeight },
                Some { Color = theme.Editor.Gutter },
                None
            )

            canvas.DrawLine(
                { X = contentX + lineNumberWidth - 0.5f
                  Y = contentY },
                { X = contentX + lineNumberWidth - 0.5f
                  Y = contentY + contentHeight },
                { Width = 1f
                  Color = theme.Editor.GutterBorder }
            )

            let textArea =
                { X = textX
                  Y = contentY
                  Width = textWidth
                  Height = contentHeight }

            let selection = state.Selection |> Option.map Selection.normalize

            for index in startLine .. endLine - 1 do
                let top = contentY + float32 (index - startLine) * lineH
                let lineText = TextBuffer.getLine index state.Buffer

                if index = state.Cursor.Line then
                    canvas.DrawRect(
                        { X = contentX
                          Y = top
                          Width = contentWidth
                          Height = lineH },
                        Some { Color = theme.Editor.CurrentLine },
                        None
                    )

                match selection with
                | Some selected when index >= selected.Start.Line && index <= selected.End.Line ->
                    let startColumn =
                        if index = selected.Start.Line then
                            selected.Start.Column
                        else
                            0

                    let endColumn =
                        if index = selected.End.Line then
                            selected.End.Column
                        else
                            lineText.Length

                    let startColumn = max 0 (min startColumn lineText.Length)
                    let endColumn = max startColumn (min endColumn lineText.Length)

                    if endColumn > startColumn then
                        canvas.DrawRect(
                            { X = textX + float32 startColumn * measuredCharWidth
                              Y = top
                              Width = float32 (endColumn - startColumn) * measuredCharWidth
                              Height = lineH },
                            Some { Color = theme.Editor.Selection },
                            None
                        )
                | _ -> ()

                let leadingSpaces =
                    lineText |> Seq.takeWhile (fun character -> character = ' ') |> Seq.length

                for guide in 1 .. leadingSpaces / 4 do
                    let guideX = textX + float32 (guide * 4) * measuredCharWidth

                    canvas.DrawLine(
                        { X = guideX; Y = top + 2f },
                        { X = guideX; Y = top + lineH - 2f },
                        { Width = 1f
                          Color = theme.Editor.IndentGuide }
                    )

                let lineNumber = string (index + 1)

                let numberStyle =
                    if index = state.Cursor.Line then
                        { lineNumberStyle with
                            Color = theme.Editor.ActiveLineNumber }
                    else
                        lineNumberStyle

                let numberMetrics = mt lineNumber numberStyle

                canvas.DrawText(
                    lineNumber,
                    { X = contentX + lineNumberWidth - numberMetrics.Width - 8f
                      Y = TextLayout.lineBaseline top lineH numberMetrics },
                    numberStyle
                )

                let tokens =
                    if index < lineTokens.Length then
                        lineTokens.[index]
                    else
                        [||]

                canvas.PushClip(textArea)

                for token in tokens do
                    let style =
                        { monoStyle with
                            Color = getTokenColor theme token.Kind
                            Bold = (token.Kind = Keyword)
                            Italic = (token.Kind = Comment) }

                    let metrics = mt token.Text style

                    canvas.DrawText(
                        token.Text,
                        { X = textX + float32 token.StartCol * measuredCharWidth
                          Y = TextLayout.lineBaseline top lineH metrics },
                        style
                    )

                canvas.PopClip()

            if state.Cursor.Line >= startLine && state.Cursor.Line < endLine then
                let top = contentY + float32 (state.Cursor.Line - startLine) * lineH

                let column =
                    min state.Cursor.Column (TextBuffer.lineLength state.Cursor.Line state.Buffer)

                let caretX = textX + float32 column * measuredCharWidth

                canvas.PushClip(textArea)

                canvas.DrawLine(
                    { X = caretX; Y = top + 2f },
                    { X = caretX; Y = top + lineH - 2f },
                    { Width = 1.5f
                      Color = theme.Editor.Cursor }
                )

                canvas.PopClip()

            let track =
                { X = trackX
                  Y = contentY
                  Width = scrollbarWidth
                  Height = contentHeight }

            match scrollbarThumb track lines.Length (endLine - startLine) state.ScrollTopLine with
            | Some thumb ->
                canvas.DrawRoundedRect(track, 4f, Some { Color = theme.Scrollbar.Track }, None)

                canvas.DrawRoundedRect(thumb, 4f, Some { Color = theme.Scrollbar.Thumb }, None)
            | None -> ()

            canvas.PopClip()

        let baseElement =
            vstack
                ([ key "codeEditor"
                   themed (fun theme ->
                       [ background { Color = theme.Background }
                         border
                             { Width = theme.BorderWidth
                               Color = theme.Border.Default }
                         cornerRadius theme.CornerRadius ])
                   padding 4f
                   overflow Overflow.Scroll ]
                 @ props)
                [ textBlock
                      []
                      [ Props.lineHeight lineH
                        themed (fun theme ->
                            [ runsProp (runsOf theme)
                              withLineNumbers theme.Syntax.LineNumber lineNumberWidth
                              currentLine state.Cursor.Line theme.Syntax.CurrentLine ]) ] ]

        let padding = baseElement.Style.Padding
        let clickKey = baseElement.Key |> Option.defaultValue "codeEditor"

        let positionAt (point: Point) =
            let origin =
                match renderedRect with
                | Some rect ->
                    { X = rect.X + padding.Left + lineNumberWidth
                      Y = rect.Y + padding.Top }
                | None -> { X = 0f; Y = 0f }

            clickPosition state.Buffer charWidth lineH state.ScrollTopLine origin point

        let handlePointerDown (point: Point) =
            let position = positionAt point

            let tracker =
                clickTrackers.GetOrAdd(
                    clickKey,
                    fun _ ->
                        { LastClickTicks = 0L
                          LastClickPoint = { X = 0f; Y = 0f } }
                )

            let now = DateTime.UtcNow.Ticks

            let isDoubleClick =
                tracker.LastClickTicks > 0L
                && now - tracker.LastClickTicks <= TimeSpan.TicksPerMillisecond * 400L
                && abs (point.X - tracker.LastClickPoint.X) <= 4f
                && abs (point.Y - tracker.LastClickPoint.Y) <= 4f

            tracker.LastClickTicks <- (if isDoubleClick then 0L else now)
            tracker.LastClickPoint <- point

            let selection =
                if isDoubleClick then
                    wordSelection state.Buffer position
                else
                    None

            match selection with
            | Some selected ->
                onChanged
                    { state with
                        Cursor = selected.End
                        Selection = Some selected
                        IsFocused = true }
            | None ->
                onChanged
                    { state with
                        Cursor = position
                        Selection = None
                        IsFocused = true }

        let handlePointerMove (point: Point) =
            let position = positionAt point

            let anchor =
                state.Selection
                |> Option.map (fun selection -> selection.Start)
                |> Option.defaultValue state.Cursor

            let selection =
                if anchor = position then
                    None
                else
                    Some { Start = anchor; End = position }

            if state.Cursor <> position || state.Selection <> selection then
                onChanged
                    { state with
                        Cursor = position
                        Selection = selection }

        let handleScroll (delta: float32) =
            let steps =
                if abs delta >= lineH then int (MathF.Round(delta / lineH))
                elif abs delta >= 1f then int (MathF.Round delta)
                elif delta > 0f then 1
                elif delta < 0f then -1
                else 0

            let maxTop = max 0 (lines.Length - max 1 visibleCapacity)
            let top = max 0 (min (state.ScrollTopLine - steps) maxTop)

            if top <> state.ScrollTopLine then
                onChanged { state with ScrollTopLine = top }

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
            [ onClick (fun () -> ())
              onPointerDown handlePointerDown
              onPointerMove handlePointerMove
              onPointerUp (fun _ -> ())
              onScroll handleScroll
              onKeyDown handleKey
              onTextChanged (fun text -> onChanged (handleTextInput text state))
              onCopy copyText
              onCut cutText
              onPaste pasteText
              onFocus (fun () -> ())
              onBlur (fun () ->
                  if state.IsFocused then
                      onChanged { state with IsFocused = false }) ]

        let elem = List.fold (fun e p -> p e) baseElement editorProps

        { elem with
            RenderCallback = Some renderCallback }

    let create state onChanged props =
        createConfigured 14f state onChanged props
