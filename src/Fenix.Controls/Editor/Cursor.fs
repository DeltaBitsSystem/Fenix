namespace Fenix.Controls.Editor

module Cursor =
    let moveLeft (buf: TextBuffer) (pos: Position) =
        if pos.Column > 0 then
            { pos with Column = pos.Column - 1 }
        elif pos.Line > 0 then
            let prevLineLen = TextBuffer.lineLength (pos.Line - 1) buf

            { Line = pos.Line - 1
              Column = prevLineLen }
        else
            pos

    let moveRight (buf: TextBuffer) (pos: Position) =
        let lineLen = TextBuffer.lineLength pos.Line buf

        if pos.Column < lineLen then
            { pos with Column = pos.Column + 1 }
        elif pos.Line < TextBuffer.lineCount buf - 1 then
            { Line = pos.Line + 1; Column = 0 }
        else
            pos

    let moveUp (pos: Position) =
        if pos.Line > 0 then
            { pos with Line = pos.Line - 1 }
        else
            pos

    let moveDown (buf: TextBuffer) (pos: Position) =
        if pos.Line < TextBuffer.lineCount buf - 1 then
            { pos with Line = pos.Line + 1 }
        else
            pos

    let moveToLineStart (pos: Position) = { pos with Column = 0 }

    let moveToLineEnd (buf: TextBuffer) (pos: Position) =
        { pos with
            Column = TextBuffer.lineLength pos.Line buf }

    let clampToBuffer (buf: TextBuffer) (pos: Position) =
        let maxLine = max 0 (TextBuffer.lineCount buf - 1)
        let line = min pos.Line maxLine
        let col = min pos.Column (TextBuffer.lineLength line buf)
        { Line = line; Column = col }
