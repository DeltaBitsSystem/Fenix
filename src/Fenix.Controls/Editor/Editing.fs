namespace Fenix.Controls.Editor

open System

type EditSnapshot =
    { Buffer: TextBuffer
      Caret: Position
      Anchor: Position option }

type EditKind =
    | Insertion
    | Other

type EditState =
    { Buffer: TextBuffer
      Caret: Position
      Anchor: Position option
      UndoStack: EditSnapshot list
      RedoStack: EditSnapshot list
      LastEdit: EditKind option }

type ClipboardPayload = { Text: string }

module Editing =
    let documentStart = { Line = 0; Column = 0 }

    let documentEnd (buffer: TextBuffer) =
        let line = max 0 (TextBuffer.lineCount buffer - 1)

        { Line = line
          Column = TextBuffer.lineLength line buffer }

    let empty =
        { Buffer = TextBuffer.empty
          Caret = documentStart
          Anchor = None
          UndoStack = []
          RedoStack = []
          LastEdit = None }

    let ofText (text: string) =
        let buffer = TextBuffer.ofString text

        { empty with
            Buffer = buffer
            Caret = documentEnd buffer }

    let ofBuffer (buffer: TextBuffer) (caret: Position) =
        let caret = Cursor.clampToBuffer buffer caret

        { empty with
            Buffer = buffer
            Caret = caret }

    let text (state: EditState) = TextBuffer.toString state.Buffer

    let selection (state: EditState) =
        state.Anchor
        |> Option.map (fun anchor -> Selection.ofTwo anchor state.Caret)
        |> Option.filter (fun selection -> not (Selection.isEmpty selection))

    let selectedText (state: EditState) =
        selection state
        |> Option.map (fun selection ->
            let normalized = Selection.normalize selection
            TextBuffer.getText normalized.Start normalized.End state.Buffer)

    let canUndo (state: EditState) = not state.UndoStack.IsEmpty

    let canRedo (state: EditState) = not state.RedoStack.IsEmpty

    let private snapshot (state: EditState) =
        { Buffer = state.Buffer
          Caret = state.Caret
          Anchor = state.Anchor }

    let private pushUndo (kind: EditKind) (state: EditState) =
        let continuesBurst = kind = Insertion && state.LastEdit = Some Insertion

        { state with
            UndoStack =
                if continuesBurst then
                    state.UndoStack
                else
                    snapshot state :: state.UndoStack
            RedoStack = []
            LastEdit = Some kind }

    let private isWordChar character =
        Char.IsLetterOrDigit character || character = '_' || character = '\''

    let private wordLeft (text: string) (offset: int) =
        let mutable index = max 0 (min offset text.Length)

        while index > 0 && not (isWordChar text.[index - 1]) do
            index <- index - 1

        while index > 0 && isWordChar text.[index - 1] do
            index <- index - 1

        index

    let private wordRight (text: string) (offset: int) =
        let mutable index = max 0 (min offset text.Length)

        while index < text.Length && isWordChar text.[index] do
            index <- index + 1

        while index < text.Length && not (isWordChar text.[index]) do
            index <- index + 1

        index

    let private lineStartOffset (buffer: TextBuffer) (line: int) =
        let line = max 0 (min line (TextBuffer.lineCount buffer - 1))
        let mutable offset = 0

        for index = 0 to line - 1 do
            offset <- offset + TextBuffer.lineLength index buffer + 1

        offset

    let private toOffset (buffer: TextBuffer) (position: Position) =
        let line = max 0 (min position.Line (TextBuffer.lineCount buffer - 1))

        lineStartOffset buffer line
        + min position.Column (TextBuffer.lineLength line buffer)

    let private toPosition (buffer: TextBuffer) (offset: int) =
        let mutable remaining = max 0 offset
        let mutable line = 0
        let lastLine = TextBuffer.lineCount buffer - 1

        while line < lastLine && remaining > TextBuffer.lineLength line buffer do
            remaining <- remaining - TextBuffer.lineLength line buffer - 1
            line <- line + 1

        { Line = line
          Column = min remaining (TextBuffer.lineLength line buffer) }

    let private verticalPosition (buffer: TextBuffer) (line: int) (column: int) =
        let line = max 0 (min line (TextBuffer.lineCount buffer - 1))

        { Line = line
          Column = min column (TextBuffer.lineLength line buffer) }

    let moveCaret (selecting: bool) (position: Position) (state: EditState) =
        if selecting then
            { state with
                Caret = position
                Anchor = state.Anchor |> Option.orElse (Some state.Caret)
                LastEdit = None }
        else
            { state with
                Caret = position
                Anchor = None
                LastEdit = None }

    let moveLeft selecting state =
        moveCaret selecting (Cursor.moveLeft state.Buffer state.Caret) state

    let moveRight selecting state =
        moveCaret selecting (Cursor.moveRight state.Buffer state.Caret) state

    let moveUp selecting state =
        moveCaret selecting (verticalPosition state.Buffer (state.Caret.Line - 1) state.Caret.Column) state

    let moveDown selecting state =
        moveCaret selecting (verticalPosition state.Buffer (state.Caret.Line + 1) state.Caret.Column) state

    let moveWordLeft selecting state =
        let offset = toOffset state.Buffer state.Caret
        let target = wordLeft (TextBuffer.toString state.Buffer) offset
        moveCaret selecting (toPosition state.Buffer target) state

    let moveWordRight selecting state =
        let offset = toOffset state.Buffer state.Caret
        let target = wordRight (TextBuffer.toString state.Buffer) offset
        moveCaret selecting (toPosition state.Buffer target) state

    let moveToLineStart selecting state =
        moveCaret selecting { state.Caret with Column = 0 } state

    let moveToLineEnd selecting state =
        let column = TextBuffer.lineLength state.Caret.Line state.Buffer
        moveCaret selecting { state.Caret with Column = column } state

    let moveToDocumentStart selecting state = moveCaret selecting documentStart state

    let moveToDocumentEnd selecting state =
        moveCaret selecting (documentEnd state.Buffer) state

    let selectAll (state: EditState) =
        { state with
            Caret = documentEnd state.Buffer
            Anchor = Some documentStart
            LastEdit = None }

    let private caretAfterInsert (start: Position) (text: string) =
        let lines = text.Split([| "\r\n"; "\n" |], StringSplitOptions.None)

        if lines.Length = 1 then
            { start with
                Column = start.Column + text.Length }
        else
            { Line = start.Line + lines.Length - 1
              Column = lines.[lines.Length - 1].Length }

    let private insert (kind: EditKind) (text: string) (state: EditState) =
        if String.IsNullOrEmpty text then
            state
        else
            let prepared =
                match selection state with
                | Some selection ->
                    let normalized = Selection.normalize selection

                    { state with
                        Buffer = TextBuffer.deleteRange normalized.Start normalized.End state.Buffer
                        Caret = normalized.Start
                        Anchor = None }
                | None -> state

            let buffer = TextBuffer.insertText prepared.Caret text prepared.Buffer
            let caret = caretAfterInsert prepared.Caret text
            let updated = pushUndo kind state

            { updated with
                Buffer = buffer
                Caret = caret
                Anchor = None }

    let insertText (text: string) (state: EditState) =
        let kind =
            if text.IndexOfAny([| '\n'; '\r' |]) >= 0 then
                Other
            else
                Insertion

        insert kind text state

    let private deleteRange (start: Position) (endPos: Position) (kind: EditKind) (state: EditState) =
        if start = endPos then
            state
        else
            let updated = pushUndo kind state

            { updated with
                Buffer = TextBuffer.deleteRange start endPos state.Buffer
                Caret = start
                Anchor = None }

    let private deleteSelection (kind: EditKind) (state: EditState) =
        match selection state with
        | Some selection ->
            let normalized = Selection.normalize selection
            deleteRange normalized.Start normalized.End kind state
        | None -> state

    let deleteBackward (state: EditState) =
        match selection state with
        | Some _ -> deleteSelection Other state
        | None ->
            let start = Cursor.moveLeft state.Buffer state.Caret
            deleteRange start state.Caret Other state

    let deleteForward (state: EditState) =
        match selection state with
        | Some _ -> deleteSelection Other state
        | None ->
            let endPos = Cursor.moveRight state.Buffer state.Caret
            deleteRange state.Caret endPos Other state

    let deleteWordLeft (state: EditState) =
        match selection state with
        | Some _ -> deleteSelection Other state
        | None ->
            let offset = toOffset state.Buffer state.Caret
            let target = wordLeft (TextBuffer.toString state.Buffer) offset
            deleteRange (toPosition state.Buffer target) state.Caret Other state

    let deleteWordRight (state: EditState) =
        match selection state with
        | Some _ -> deleteSelection Other state
        | None ->
            let offset = toOffset state.Buffer state.Caret
            let target = wordRight (TextBuffer.toString state.Buffer) offset
            deleteRange state.Caret (toPosition state.Buffer target) Other state

    let copy (state: EditState) =
        match selectedText state with
        | Some text -> Some { Text = text }, { state with LastEdit = None }
        | None -> None, state

    let cut (state: EditState) =
        match selection state with
        | Some selection ->
            let normalized = Selection.normalize selection
            let text = TextBuffer.getText normalized.Start normalized.End state.Buffer

            let updated = deleteRange normalized.Start normalized.End Other state

            Some { Text = text }, updated
        | None -> None, { state with LastEdit = None }

    let pasteText (text: string) (state: EditState) = insert Other text state

    let paste (payload: ClipboardPayload) (state: EditState) = pasteText payload.Text state

    let undo (state: EditState) =
        match state.UndoStack with
        | previous :: rest ->
            { state with
                Buffer = previous.Buffer
                Caret = previous.Caret
                Anchor = previous.Anchor
                UndoStack = rest
                RedoStack = snapshot state :: state.RedoStack
                LastEdit = None }
        | [] -> state

    let redo (state: EditState) =
        match state.RedoStack with
        | next :: rest ->
            { state with
                Buffer = next.Buffer
                Caret = next.Caret
                Anchor = next.Anchor
                UndoStack = snapshot state :: state.UndoStack
                RedoStack = rest
                LastEdit = None }
        | [] -> state
