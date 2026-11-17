namespace Fenix.Terminal

open System
open System.Text
open Fenix.Platform

type KeyEncodeContext =
    { ApplicationCursorKeys: bool
      BracketedPaste: bool }

module Keys =

    let defaultContext =
        { ApplicationCursorKeys = false
          BracketedPaste = false }

    let private utf8 = Encoding.UTF8

    let private bytes (values: int list) = values |> List.map byte |> Array.ofList

    let private single (value: int) = [| byte value |]

    let private applyAlt (modifiers: KeyModifiers) (payload: byte[]) =
        if modifiers.Alt && payload.Length > 0 then
            Array.append (single 0x1B) payload
        else
            payload

    let private letter (key: Key) =
        match key with
        | KeyA -> Some 'a'
        | KeyB -> Some 'b'
        | KeyC -> Some 'c'
        | KeyD -> Some 'd'
        | KeyE -> Some 'e'
        | KeyF -> Some 'f'
        | KeyG -> Some 'g'
        | KeyH -> Some 'h'
        | KeyI -> Some 'i'
        | KeyJ -> Some 'j'
        | KeyK -> Some 'k'
        | KeyL -> Some 'l'
        | KeyM -> Some 'm'
        | KeyN -> Some 'n'
        | KeyO -> Some 'o'
        | KeyP -> Some 'p'
        | KeyQ -> Some 'q'
        | KeyR -> Some 'r'
        | KeyS -> Some 's'
        | KeyT -> Some 't'
        | KeyU -> Some 'u'
        | KeyV -> Some 'v'
        | KeyW -> Some 'w'
        | KeyX -> Some 'x'
        | KeyY -> Some 'y'
        | KeyZ -> Some 'z'
        | _ -> None

    let private letterControl (key: Key) =
        match key with
        | KeyA -> Some 0x01
        | KeyB -> Some 0x02
        | KeyC -> Some 0x03
        | KeyD -> Some 0x04
        | KeyE -> Some 0x05
        | KeyF -> Some 0x06
        | KeyG -> Some 0x07
        | KeyH -> Some 0x08
        | KeyI -> Some 0x09
        | KeyJ -> Some 0x0A
        | KeyK -> Some 0x0B
        | KeyL -> Some 0x0C
        | KeyM -> Some 0x0D
        | KeyN -> Some 0x0E
        | KeyO -> Some 0x0F
        | KeyP -> Some 0x10
        | KeyQ -> Some 0x11
        | KeyR -> Some 0x12
        | KeyS -> Some 0x13
        | KeyT -> Some 0x14
        | KeyU -> Some 0x15
        | KeyV -> Some 0x16
        | KeyW -> Some 0x17
        | KeyX -> Some 0x18
        | KeyY -> Some 0x19
        | KeyZ -> Some 0x1A
        | _ -> None

    let private digitIndex (key: Key) =
        match key with
        | Digit0 -> Some 0
        | Digit1 -> Some 1
        | Digit2 -> Some 2
        | Digit3 -> Some 3
        | Digit4 -> Some 4
        | Digit5 -> Some 5
        | Digit6 -> Some 6
        | Digit7 -> Some 7
        | Digit8 -> Some 8
        | Digit9 -> Some 9
        | _ -> None

    let private shiftedDigit (index: int) = ")!@#$%^&*(".[index]

    let private digitControl (index: int) =
        match index with
        | 2 -> Some 0x00
        | 3 -> Some 0x1B
        | 4 -> Some 0x1C
        | 5 -> Some 0x1D
        | 6 -> Some 0x1E
        | 7 -> Some 0x1F
        | 8 -> Some 0x7F
        | _ -> None

    let private punctuation (scancode: int) =
        match scancode with
        | 45 -> Some '-'
        | 46 -> Some '='
        | 47 -> Some '['
        | 48 -> Some ']'
        | 49 -> Some '\\'
        | 50 -> Some '#'
        | 51 -> Some ';'
        | 52 -> Some '\''
        | 53 -> Some '`'
        | 54 -> Some ','
        | 55 -> Some '.'
        | 56 -> Some '/'
        | _ -> None

    let private shiftedPunctuation (character: char) =
        match character with
        | '-' -> '_'
        | '=' -> '+'
        | '[' -> '{'
        | ']' -> '}'
        | '\\' -> '|'
        | ';' -> ':'
        | '\'' -> '"'
        | '`' -> '~'
        | ',' -> '<'
        | '.' -> '>'
        | '/' -> '?'
        | _ -> character

    let private punctuationControl (character: char) =
        match character with
        | '[' -> Some 0x1B
        | '\\' -> Some 0x1C
        | ']' -> Some 0x1D
        | '_'
        | '-'
        | '/' -> Some 0x1F
        | _ -> None

    let private arrow (context: KeyEncodeContext) (key: Key) =
        let suffix =
            match key with
            | Key.ArrowUp -> "A"
            | Key.ArrowDown -> "B"
            | Key.ArrowRight -> "C"
            | Key.ArrowLeft -> "D"
            | _ -> ""

        let prefix =
            if context.ApplicationCursorKeys then
                "\u001bO"
            else
                "\u001b["

        utf8.GetBytes(prefix + suffix)

    let private homeOrEnd (context: KeyEncodeContext) (key: Key) =
        let suffix =
            match key with
            | Key.Home -> "H"
            | Key.End -> "F"
            | _ -> ""

        let prefix =
            if context.ApplicationCursorKeys then
                "\u001bO"
            else
                "\u001b["

        utf8.GetBytes(prefix + suffix)

    let private functionKey (key: Key) =
        match key with
        | Key.F1 -> Some "\u001bOP"
        | Key.F2 -> Some "\u001bOQ"
        | Key.F3 -> Some "\u001bOR"
        | Key.F4 -> Some "\u001bOS"
        | Key.F5 -> Some "\u001b[15~"
        | Key.F6 -> Some "\u001b[17~"
        | Key.F7 -> Some "\u001b[18~"
        | Key.F8 -> Some "\u001b[19~"
        | Key.F9 -> Some "\u001b[20~"
        | Key.F10 -> Some "\u001b[21~"
        | Key.F11 -> Some "\u001b[23~"
        | Key.F12 -> Some "\u001b[24~"
        | _ -> None

    let private pageUp (context: KeyEncodeContext) =
        ignore context
        utf8.GetBytes "\u001b[5~"

    let private pageDown (context: KeyEncodeContext) =
        ignore context
        utf8.GetBytes "\u001b[6~"

    let encodeKey (context: KeyEncodeContext) (modifiers: KeyModifiers) (key: Key) : byte[] =
        let payload =
            match letter key with
            | Some character ->
                match letterControl key with
                | Some code when modifiers.Ctrl -> single code
                | _ ->
                    let character =
                        if modifiers.Shift then
                            Char.ToUpperInvariant character
                        else
                            character

                    utf8.GetBytes(string character)
            | None ->
                match digitIndex key with
                | Some index ->
                    match digitControl index with
                    | Some code when modifiers.Ctrl -> single code
                    | _ ->
                        let character =
                            if modifiers.Shift then
                                shiftedDigit index
                            else
                                char (int '0' + index)

                        utf8.GetBytes(string character)
                | None ->
                    match key with
                    | Key.Space -> if modifiers.Ctrl then single 0x00 else single 0x20
                    | Key.Escape -> single 0x1B
                    | Key.Enter -> single 0x0D
                    | Key.Backspace -> if modifiers.Ctrl then single 0x08 else single 0x7F
                    | Key.Tab ->
                        if modifiers.Shift then
                            utf8.GetBytes "\u001b[Z"
                        else
                            single 0x09
                    | Key.ArrowUp
                    | Key.ArrowDown
                    | Key.ArrowLeft
                    | Key.ArrowRight -> arrow context key
                    | Key.Home
                    | Key.End -> homeOrEnd context key
                    | Key.Insert -> utf8.GetBytes "\u001b[2~"
                    | Key.Delete -> utf8.GetBytes "\u001b[3~"
                    | Key.Unknown 75 -> pageUp context
                    | Key.Unknown 78 -> pageDown context
                    | Key.Unknown code ->
                        match punctuation code with
                        | Some character ->
                            let effective =
                                if modifiers.Shift then
                                    shiftedPunctuation character
                                else
                                    character

                            let control =
                                match punctuationControl character with
                                | Some value -> Some value
                                | None -> punctuationControl effective

                            match control with
                            | Some value when modifiers.Ctrl -> single value
                            | _ -> utf8.GetBytes(string effective)
                        | None -> Array.empty
                    | _ ->
                        match functionKey key with
                        | Some sequence -> utf8.GetBytes sequence
                        | None -> Array.empty

        applyAlt modifiers payload

    let encodeText (text: string) : byte[] =
        if isNull text || text.Length = 0 then
            Array.empty
        else
            utf8.GetBytes text

    let encodeTextWith (modifiers: KeyModifiers) (text: string) : byte[] = applyAlt modifiers (encodeText text)

    let private truncateUtf8 (maximum: int) (text: string) =
        if isNull text then
            ""
        elif utf8.GetByteCount text <= maximum then
            text
        else
            let builder = StringBuilder()
            let mutable count = 0
            let mutable stopped = false

            for rune in text.EnumerateRunes() do
                if not stopped then
                    let size = rune.Utf8SequenceLength

                    if count + size <= maximum then
                        builder.Append(rune.ToString()) |> ignore
                        count <- count + size
                    else
                        stopped <- true

            builder.ToString()

    let encodePaste (bracketed: bool) (text: string) : byte[] =
        let body = encodeText (truncateUtf8 TerminalLimits.MaxPasteBytes text)

        if bracketed then
            Array.concat [| utf8.GetBytes "\u001b[200~"; body; utf8.GetBytes "\u001b[201~" |]
        else
            body
