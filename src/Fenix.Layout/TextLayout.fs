module Fenix.Layout.TextLayout

open Fenix.Core

let private explicitLines (text: string) =
    text.Replace("\r\n", "\n").Split('\n') |> Array.toList

let private lineWidth (measureText: string -> TextStyle -> TextMetrics) (style: TextStyle) (line: string) =
    (measureText line style).Width

let private breakWord
    (measureText: string -> TextStyle -> TextMetrics)
    (style: TextStyle)
    (maxWidth: float32)
    (word: string)
    =
    let chunks = ResizeArray<string>()
    let mutable current = ""

    for ch in word do
        let candidate = current + string ch

        if current = "" || lineWidth measureText style candidate <= maxWidth then
            current <- candidate
        else
            chunks.Add current
            current <- string ch

    if current <> "" then
        chunks.Add current

    List.ofSeq chunks

let private wrapLine
    (measureText: string -> TextStyle -> TextMetrics)
    (style: TextStyle)
    (maxWidth: float32)
    (line: string)
    =
    if line = "" then
        [ "" ]
    elif lineWidth measureText style line <= maxWidth then
        [ line ]
    else
        let words = line.Split(' ')
        let result = ResizeArray<string>()
        let mutable current = ""

        let flush () =
            if current <> "" then
                result.Add current
                current <- ""

        for word in words do
            let candidate = if current = "" then word else current + " " + word

            if lineWidth measureText style candidate <= maxWidth then
                current <- candidate
            else
                flush ()

                if lineWidth measureText style word <= maxWidth then
                    current <- word
                else
                    match breakWord measureText style maxWidth word |> List.rev with
                    | [] -> ()
                    | last :: rest ->
                        for chunk in List.rev rest do
                            result.Add chunk

                        current <- last

        flush ()

        if result.Count = 0 then [ "" ] else List.ofSeq result

let breakLines
    (measureText: string -> TextStyle -> TextMetrics)
    (style: TextStyle)
    (wrap: bool)
    (maxWidth: float32)
    (text: string)
    : string list =
    let lines = explicitLines text

    if
        not wrap
        || maxWidth <= 0f
        || System.Single.IsInfinity maxWidth
        || System.Single.IsNaN maxWidth
    then
        lines
    else
        lines |> List.collect (wrapLine measureText style maxWidth)

let measure
    (measureText: string -> TextStyle -> TextMetrics)
    (style: TextStyle)
    (wrap: bool)
    (maxLines: int)
    (maxWidth: float32)
    (text: string)
    : Size =
    let lines = breakLines measureText style wrap maxWidth text
    let visible = if maxLines > 0 then List.truncate maxLines lines else lines
    let metrics = measureText (if visible.IsEmpty then "" else visible.Head) style

    let width =
        visible
        |> List.map (fun line -> lineWidth measureText style line)
        |> List.fold max 0f

    { Width = width
      Height = metrics.Height * float32 (max 1 visible.Length) }
