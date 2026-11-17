namespace Fenix.Terminal

open System
open System.Globalization
open System.Text

type CsiState =
    { mutable Private: char option
      mutable Parameters: StringBuilder
      mutable Intermediate: char option
      mutable Overflow: bool }

type StringKind =
    | OscString
    | DcsString
    | ControlString

type ParserState =
    | Ground
    | Escape
    | Charset
    | Csi of CsiState
    | StringState of StringKind * StringBuilder * int * bool * bool

type Parser =
    { mutable State: ParserState
      mutable Decoder: Utf8Decoder
      mutable ProcessedBytes: int64
      Responses: ResizeArray<byte[]> }

module Parser =

    let private newCsi () =
        { Private = None
          Parameters = StringBuilder()
          Intermediate = None
          Overflow = false }

    let create () : Parser =
        { State = Ground
          Decoder = Utf8Decoder.empty
          ProcessedBytes = 0L
          Responses = ResizeArray<byte[]>() }

    let processed (parser: Parser) = parser.ProcessedBytes

    let private respond (parser: Parser) (text: string) =
        parser.Responses.Add(Encoding.UTF8.GetBytes text)

    let responses (parser: Parser) = parser.Responses |> Seq.toList

    let takeResponses (parser: Parser) =
        let values = parser.Responses |> Seq.toArray
        parser.Responses.Clear()
        values

    let private sanitize (maximum: int) (text: string) =
        let builder = StringBuilder()
        let mutable index = 0

        while index < text.Length && builder.Length < maximum do
            let character = text[index]

            if not (Char.IsControl character) then
                builder.Append(character) |> ignore

            index <- index + 1

        builder.ToString().Trim()

    let private parseCwd (value: string) =
        let value = value.Trim()

        let path =
            if value.StartsWith("file://", StringComparison.OrdinalIgnoreCase) then
                let rest = value.Substring(7)

                match rest.IndexOf('/') with
                | -1 -> "/"
                | index -> rest.Substring(index)
            else
                value

        try
            Uri.UnescapeDataString path
        with _ ->
            path

    let private setTitleText (screen: Screen) (value: string) =
        let title = sanitize 256 value

        if String.IsNullOrWhiteSpace title then
            Screen.setTitle None screen
        else
            Screen.setTitle (Some title) screen

    let private setCwdText (screen: Screen) (value: string) =
        let path = sanitize 1024 (parseCwd value)

        if String.IsNullOrWhiteSpace path then
            Screen.setWorkingDirectory None screen
        else
            Screen.setWorkingDirectory (Some path) screen

    let private setHyperlinkText (screen: Screen) (value: string) =
        match value.IndexOf(';') with
        | -1 -> ()
        | index ->
            let uri = sanitize 2048 (value.Substring(index + 1))

            if String.IsNullOrWhiteSpace uri then
                Screen.setHyperlink None screen
            else
                Screen.setHyperlink (Some uri) screen

    let private finishOsc (screen: Screen) (payload: string) =
        match payload.IndexOf(';') with
        | -1 -> ()
        | separator ->
            let command = payload.Substring(0, separator).Trim()
            let value = payload.Substring(separator + 1)

            match command with
            | "0"
            | "2" -> setTitleText screen value
            | "7" -> setCwdText screen value
            | "8" -> setHyperlinkText screen value
            | _ -> ()

    let private parseSegment (text: string) =
        if String.IsNullOrEmpty text then
            -1
        else
            match Int32.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture) with
            | true, value -> max -1 (min 1000000 value)
            | _ -> 0

    let private parseParameters (text: string) =
        if String.IsNullOrEmpty text then
            [ [ -1 ] ]
        else
            text.Split(';')
            |> Array.map (fun group -> group.Split(':') |> Array.map parseSegment |> Array.toList)
            |> Array.toList

    let private parameterAt (index: int) (parameters: int list list) =
        parameters
        |> List.tryItem index
        |> Option.bind List.tryHead
        |> Option.defaultValue -1

    let private positive (value: int) (fallback: int) = if value <= 0 then fallback else value

    let private clamp (value: int) (lower: int) (upper: int) =
        if upper < lower then lower else max lower (min upper value)

    let private applySgr (screen: Screen) (parameters: int list list) =
        let mutable index = 0

        while index < parameters.Length do
            let group = parameters[index]
            let first = if group.IsEmpty then -1 else group.Head
            let rest = if group.IsEmpty then [] else group.Tail

            match first with
            | 0
            | -1 -> Screen.resetAttributes screen
            | 1 -> Screen.addFlag TerminalFlags.Bold screen
            | 2 -> Screen.addFlag TerminalFlags.Dim screen
            | 3 -> Screen.addFlag TerminalFlags.Italic screen
            | 4 ->
                if rest = [ 0 ] then
                    Screen.clearFlag TerminalFlags.Underline screen
                else
                    Screen.addFlag TerminalFlags.Underline screen
            | 5
            | 6 -> Screen.addFlag TerminalFlags.Blink screen
            | 7 -> Screen.addFlag TerminalFlags.Inverse screen
            | 8 -> Screen.addFlag TerminalFlags.Hidden screen
            | 9 -> Screen.addFlag TerminalFlags.Strikethrough screen
            | 21 -> Screen.addFlag TerminalFlags.Underline screen
            | 22 ->
                Screen.clearFlag TerminalFlags.Bold screen
                Screen.clearFlag TerminalFlags.Dim screen
            | 23 -> Screen.clearFlag TerminalFlags.Italic screen
            | 24 -> Screen.clearFlag TerminalFlags.Underline screen
            | 25 -> Screen.clearFlag TerminalFlags.Blink screen
            | 27 -> Screen.clearFlag TerminalFlags.Inverse screen
            | 28 -> Screen.clearFlag TerminalFlags.Hidden screen
            | 29 -> Screen.clearFlag TerminalFlags.Strikethrough screen
            | 30
            | 31
            | 32
            | 33
            | 34
            | 35
            | 36
            | 37 -> Screen.setForeground (TerminalColor.Indexed(first - 30)) screen
            | 39 -> Screen.setForeground TerminalColor.Default screen
            | 40
            | 41
            | 42
            | 43
            | 44
            | 45
            | 46
            | 47 -> Screen.setBackground (TerminalColor.Indexed(first - 40)) screen
            | 49 -> Screen.setBackground TerminalColor.Default screen
            | 90
            | 91
            | 92
            | 93
            | 94
            | 95
            | 96
            | 97 -> Screen.setForeground (TerminalColor.Indexed(first - 90 + 8)) screen
            | 100
            | 101
            | 102
            | 103
            | 104
            | 105
            | 106
            | 107 -> Screen.setBackground (TerminalColor.Indexed(first - 100 + 8)) screen
            | 38
            | 48
            | 58 ->
                let values = ResizeArray<int>(rest)
                let mutable next = index + 1

                if values.Count = 0 && next < parameters.Length then
                    for value in parameters[next] do
                        values.Add value

                    next <- next + 1

                let mode = if values.Count > 0 then values[0] else -1

                let needed =
                    if mode = 5 then 2
                    elif mode = 2 then 4
                    else 0

                while values.Count < needed && next < parameters.Length do
                    for value in parameters[next] do
                        values.Add value

                    next <- next + 1

                if needed > 0 && values.Count >= needed then
                    match mode with
                    | 5 when values.Count >= 2 ->
                        let slot = clamp values[1] 0 255
                        let color = TerminalColor.Indexed slot

                        match first with
                        | 38 -> Screen.setForeground color screen
                        | 48 -> Screen.setBackground color screen
                        | _ -> ()
                    | 2 when values.Count >= 4 ->
                        let offset = if values.Count >= 5 && values[1] = -1 then 2 else 1
                        let red = byte (clamp values[offset] 0 255)
                        let green = byte (clamp values[offset + 1] 0 255)
                        let blue = byte (clamp values[offset + 2] 0 255)
                        let color = TerminalColor.Rgb(red, green, blue)

                        match first with
                        | 38 -> Screen.setForeground color screen
                        | 48 -> Screen.setBackground color screen
                        | _ -> ()
                    | _ -> ()

                    index <- next - 1
            | _ -> ()

            index <- index + 1

    let private applyModes (screen: Screen) (privateMode: bool) (enabled: bool) (parameters: int list list) =
        for group in parameters do
            for value in group do
                if value >= 0 then
                    if privateMode then
                        Screen.setPrivateMode value enabled screen
                    else
                        Screen.setMode value enabled screen

    let private softReset (screen: Screen) =
        Screen.resetAttributes screen
        Screen.resetScrollRegion screen
        Screen.setPrivateMode 1 false screen
        Screen.setPrivateMode 6 false screen
        Screen.setPrivateMode 7 true screen
        Screen.setPrivateMode 25 true screen
        Screen.setPrivateMode 2004 false screen
        Screen.setMode 4 false screen
        Screen.setMode 20 false screen

    let private dispatchCsi (screen: Screen) (parser: Parser) (csi: CsiState) (final: char) =
        let parameters = parseParameters (csi.Parameters.ToString())
        let first = parameterAt 0 parameters

        let rowCount () =
            parameters
            |> List.tryItem 1
            |> Option.bind List.tryHead
            |> Option.defaultValue -1
            |> positive screen.Size.Rows

        match csi.Private with
        | None ->
            match final with
            | 'A' -> Screen.moveUp (positive first 1) screen
            | 'B' -> Screen.moveDown (positive first 1) screen
            | 'C'
            | 'a' -> Screen.moveRight (positive first 1) screen
            | 'D' -> Screen.moveLeft (positive first 1) screen
            | 'E' ->
                Screen.moveDown (positive first 1) screen
                Screen.carriageReturn screen
            | 'F' ->
                Screen.moveUp (positive first 1) screen
                Screen.carriageReturn screen
            | 'G'
            | '`' -> Screen.setCursorColumn (positive first 1 - 1) screen
            | 'd' ->
                let row = positive first 1 - 1
                let row = if screen.Modes.Origin then screen.ScrollTop + row else row
                Screen.setCursorRow (clamp row 0 (screen.Size.Rows - 1)) screen
            | 'e' -> Screen.moveDown (positive first 1) screen
            | 'H'
            | 'f' ->
                let column = positive (parameterAt 1 parameters) 1 - 1
                let baseRow = if screen.Modes.Origin then screen.ScrollTop else 0
                let row = baseRow + positive first 1 - 1

                let row =
                    if screen.Modes.Origin then
                        clamp row screen.ScrollTop screen.ScrollBottom
                    else
                        clamp row 0 (screen.Size.Rows - 1)

                Screen.setCursorPosition column row screen
            | 'J' -> Screen.eraseDisplay (max 0 first) screen
            | 'K' -> Screen.eraseLine (max 0 first) screen
            | 'L' -> Screen.insertLines (positive first 1) screen
            | 'M' -> Screen.deleteLines (positive first 1) screen
            | 'P' -> Screen.deleteCharacters (positive first 1) screen
            | '@' -> Screen.insertCharacters (positive first 1) screen
            | 'S' -> Screen.scrollUp (positive first 1) screen
            | 'T' -> Screen.scrollDown (positive first 1) screen
            | 'X' -> Screen.eraseCharacters (positive first 1) screen
            | 'g' ->
                match max 0 first with
                | 0 -> Screen.clearTabStop screen
                | 3 -> Screen.clearAllTabStops screen
                | _ -> ()
            | 'h' -> applyModes screen false true parameters
            | 'l' -> applyModes screen false false parameters
            | 'm' -> applySgr screen parameters
            | 'n' ->
                match max 0 first with
                | 5 -> respond parser "\u001b[0n"
                | 6 ->
                    respond
                        parser
                        (String.Format(
                            CultureInfo.InvariantCulture,
                            "\u001b[{0};{1}R",
                            screen.Cursor.Row + 1,
                            screen.Cursor.Column + 1
                        ))
                | _ -> ()
            | 'r' ->
                let top = positive first 1 - 1

                let bottom =
                    if rowCount () = screen.Size.Rows then
                        screen.Size.Rows - 1
                    else
                        rowCount () - 1

                Screen.setScrollRegion top bottom screen
            | 's' -> Screen.saveCursor screen
            | 'u' -> Screen.restoreCursor screen
            | 'c' -> respond parser "\u001b[?1;2c"
            | 'p' when csi.Intermediate = Some '!' -> softReset screen
            | _ -> ()
        | Some '?' ->
            match final with
            | 'h' -> applyModes screen true true parameters
            | 'l' -> applyModes screen true false parameters
            | 'c' -> respond parser "\u001b[?1;2c"
            | 'n' when max 0 first = 6 ->
                respond
                    parser
                    (String.Format(
                        CultureInfo.InvariantCulture,
                        "\u001b[?{0};{1}R",
                        screen.Cursor.Row + 1,
                        screen.Cursor.Column + 1
                    ))
            | _ -> ()
        | Some '>' ->
            match final with
            | 'c' -> respond parser "\u001b[>0;276;0c"
            | _ -> ()
        | _ -> ()

    let private handleGround (screen: Screen) (parser: Parser) (rune: Rune) =
        match rune.Value with
        | 0x1B -> parser.State <- Escape
        | 0x9B -> parser.State <- Csi(newCsi ())
        | 0x9D -> parser.State <- StringState(OscString, StringBuilder(), TerminalLimits.MaxOscBytes, false, false)
        | 0x90 -> parser.State <- StringState(DcsString, StringBuilder(), TerminalLimits.MaxDcsBytes, false, false)
        | 0x98
        | 0x9E
        | 0x9F -> parser.State <- StringState(ControlString, StringBuilder(), TerminalLimits.MaxOscBytes, false, false)
        | 0x08 -> Screen.backspace screen
        | 0x09 -> Screen.tab screen
        | 0x0A
        | 0x0B
        | 0x0C -> Screen.lineFeed screen
        | 0x0D -> Screen.carriageReturn screen
        | 0x07 -> ()
        | value when value < 0x20 -> ()
        | 0x7F -> ()
        | value when value >= 0x80 && value <= 0x9F -> ()
        | _ -> Screen.writeRune rune screen

    let private handleEscape (screen: Screen) (parser: Parser) (rune: Rune) =
        let next () = parser.State <- Ground

        match rune.Value with
        | 0x5B -> parser.State <- Csi(newCsi ())
        | 0x5D -> parser.State <- StringState(OscString, StringBuilder(), TerminalLimits.MaxOscBytes, false, false)
        | 0x50 -> parser.State <- StringState(DcsString, StringBuilder(), TerminalLimits.MaxDcsBytes, false, false)
        | 0x58
        | 0x5E
        | 0x5F -> parser.State <- StringState(ControlString, StringBuilder(), TerminalLimits.MaxOscBytes, false, false)
        | 0x37 ->
            Screen.saveCursor screen
            next ()
        | 0x38 ->
            Screen.restoreCursor screen
            next ()
        | 0x44 ->
            Screen.lineFeed screen
            next ()
        | 0x45 ->
            Screen.nextLine screen
            next ()
        | 0x4D ->
            Screen.reverseIndex screen
            next ()
        | 0x48 ->
            Screen.setTabStop screen
            next ()
        | 0x63 ->
            Screen.reset screen
            next ()
        | 0x5A ->
            respond parser "\u001b[?1;2c"
            next ()
        | 0x28
        | 0x29
        | 0x2A
        | 0x2B
        | 0x2D
        | 0x2E
        | 0x2F
        | 0x23
        | 0x25 -> parser.State <- Charset
        | 0x3D
        | 0x3E -> next ()
        | 0x5C -> next ()
        | 0x1B -> parser.State <- Escape
        | 0x18
        | 0x1A -> next ()
        | _ -> next ()

    let private handleCsi (screen: Screen) (parser: Parser) (csi: CsiState) (rune: Rune) =
        let value = rune.Value

        if value = 0x1B then
            parser.State <- Escape
        elif value = 0x18 || value = 0x1A then
            parser.State <- Ground
        elif value >= 0x30 && value <= 0x3F then
            let character = char value

            if
                csi.Parameters.Length = 0
                && csi.Private.IsNone
                && (character = '?' || character = '>' || character = '<' || character = '=')
            then
                csi.Private <- Some character
            elif csi.Parameters.Length < TerminalLimits.MaxCsiBytes then
                csi.Parameters.Append(character) |> ignore
            else
                csi.Overflow <- true
        elif value >= 0x20 && value <= 0x2F then
            csi.Intermediate <- Some(char value)
        elif value >= 0x40 && value <= 0x7E then
            parser.State <- Ground

            if not csi.Overflow then
                dispatchCsi screen parser csi (char value)
        else
            parser.State <- Ground

    let private handleString
        (screen: Screen)
        (parser: Parser)
        (kind: StringKind)
        (builder: StringBuilder)
        (limit: int)
        (pendingEscape: bool)
        (overflow: bool)
        (rune: Rune)
        =
        let value = rune.Value

        if pendingEscape then
            parser.State <- Ground

            if value = 0x5C && kind = OscString && not overflow then
                finishOsc screen (builder.ToString())
        elif value = 0x1B then
            parser.State <- StringState(kind, builder, limit, true, overflow)
        elif value = 0x9C then
            parser.State <- Ground

            if kind = OscString && not overflow then
                finishOsc screen (builder.ToString())
        elif value = 0x18 || value = 0x1A then
            parser.State <- Ground
        elif kind = OscString && value = 0x07 then
            parser.State <- Ground

            if not overflow then
                finishOsc screen (builder.ToString())
        elif not overflow then
            let text = rune.ToString()

            if builder.Length + text.Length > limit then
                parser.State <- StringState(kind, builder, limit, false, true)
            else
                builder.Append(text) |> ignore

    let private processRune (screen: Screen) (parser: Parser) (rune: Rune) =
        match parser.State with
        | Ground -> handleGround screen parser rune
        | Escape -> handleEscape screen parser rune
        | Charset -> parser.State <- Ground
        | Csi csi -> handleCsi screen parser csi rune
        | StringState(kind, builder, limit, pendingEscape, overflow) ->
            handleString screen parser kind builder limit pendingEscape overflow rune

    let feed (screen: Screen) (parser: Parser) (bytes: byte[]) =
        if not (isNull bytes) && bytes.Length > 0 then
            parser.ProcessedBytes <- parser.ProcessedBytes + int64 bytes.Length
            let runes, decoder = Utf8Decoder.decode parser.Decoder bytes
            parser.Decoder <- decoder

            for rune in runes do
                processRune screen parser rune

    let flush (screen: Screen) (parser: Parser) =
        let runes, decoder = Utf8Decoder.flush parser.Decoder
        parser.Decoder <- decoder

        for rune in runes do
            processRune screen parser rune
