namespace Fenix.Controls.Editor

open System

type TextBuffer = { Lines: string array }

module TextBuffer =
    let empty = { Lines = [| "" |] }

    let ofString (text: string) =
        let lines = text.Split([| "\r\n"; "\n" |], StringSplitOptions.None)
        { Lines = if lines.Length = 0 then [| "" |] else lines }

    let toString (buf: TextBuffer) = buf.Lines |> String.concat "\n"

    let lineCount (buf: TextBuffer) = buf.Lines.Length

    let getLine (line: int) (buf: TextBuffer) =
        if line >= 0 && line < buf.Lines.Length then
            buf.Lines.[line]
        else
            ""

    let lineLength (line: int) (buf: TextBuffer) = getLine line buf |> String.length

    let insertText (pos: Position) (text: string) (buf: TextBuffer) : TextBuffer =
        let line = getLine pos.Line buf
        let before = line.Substring(0, min pos.Column line.Length)
        let after = line.Substring(min pos.Column line.Length)
        let newLines = text.Split([| "\r\n"; "\n" |], StringSplitOptions.None)

        if newLines.Length = 1 then
            let merged = before + newLines.[0] + after
            let lines = buf.Lines |> Array.mapi (fun i l -> if i = pos.Line then merged else l)
            { Lines = lines }
        else
            let firstLine = before + newLines.[0]
            let lastLine = newLines.[newLines.Length - 1] + after
            let middleLines = newLines.[1 .. newLines.Length - 2]
            let result = ResizeArray()

            for i = 0 to pos.Line - 1 do
                result.Add(buf.Lines.[i])

            result.Add(firstLine)

            for l in middleLines do
                result.Add(l)

            result.Add(lastLine)

            for i = pos.Line + 1 to buf.Lines.Length - 1 do
                result.Add(buf.Lines.[i])

            { Lines = result.ToArray() }

    let getText (start: Position) (endPos: Position) (buf: TextBuffer) : string =
        let n = Selection.normalize { Start = start; End = endPos }

        if n.Start = n.End then
            ""
        elif n.Start.Line = n.End.Line then
            let line = getLine n.Start.Line buf
            let startColumn = min n.Start.Column line.Length
            let endColumn = min n.End.Column line.Length
            line.Substring(startColumn, max 0 (endColumn - startColumn))
        else
            let parts = ResizeArray<string>()
            let firstLine = getLine n.Start.Line buf
            parts.Add(firstLine.Substring(min n.Start.Column firstLine.Length))

            for line = n.Start.Line + 1 to n.End.Line - 1 do
                parts.Add(getLine line buf)

            let lastLine = getLine n.End.Line buf
            parts.Add(lastLine.Substring(0, min n.End.Column lastLine.Length))
            String.Join("\n", parts)

    let deleteRange (start: Position) (endPos: Position) (buf: TextBuffer) : TextBuffer =
        let n = Selection.normalize { Start = start; End = endPos }

        if n.Start.Line = n.End.Line then
            let line = getLine n.Start.Line buf
            let before = line.Substring(0, min n.Start.Column line.Length)
            let after = line.Substring(min n.End.Column line.Length)

            let lines =
                buf.Lines
                |> Array.mapi (fun i l -> if i = n.Start.Line then before + after else l)

            { Lines = lines }
        else
            let firstLine =
                getLine n.Start.Line buf |> fun l -> l.Substring(0, min n.Start.Column l.Length)

            let lastLine =
                getLine n.End.Line buf |> fun l -> l.Substring(min n.End.Column l.Length)

            let merged = firstLine + lastLine
            let result = ResizeArray()

            for i = 0 to buf.Lines.Length - 1 do
                if i < n.Start.Line then
                    result.Add(buf.Lines.[i])
                elif i = n.Start.Line then
                    result.Add(merged)
                elif i > n.End.Line then
                    result.Add(buf.Lines.[i])

            { Lines = if result.Count = 0 then [| "" |] else result.ToArray() }
