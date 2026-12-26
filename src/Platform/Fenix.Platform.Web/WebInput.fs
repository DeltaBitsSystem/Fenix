/// Turns the events of the page into Fenix's. It calls nothing of the browser, so it is tested anywhere.
module internal Fenix.Platform.Web.WebInput

open System
open System.Globalization
open Fenix.Core
open Fenix.Platform

let number (text: string) =
    Double.Parse(text, CultureInfo.InvariantCulture)

let private modifiers (text: string) : KeyModifiers =
    let flags = int text

    { Ctrl = flags &&& 1 <> 0
      Shift = flags &&& 2 <> 0
      Alt = flags &&& 4 <> 0
      Meta = flags &&& 8 <> 0 }

/// The page counts in milliseconds and Fenix in nanoseconds.
let timestamp (text: string) = int64 (number text * 1.0e6)

let private letters =
    [| KeyA
       KeyB
       KeyC
       KeyD
       KeyE
       KeyF
       KeyG
       KeyH
       KeyI
       KeyJ
       KeyK
       KeyL
       KeyM
       KeyN
       KeyO
       KeyP
       KeyQ
       KeyR
       KeyS
       KeyT
       KeyU
       KeyV
       KeyW
       KeyX
       KeyY
       KeyZ |]

let private digits =
    [| Digit0
       Digit1
       Digit2
       Digit3
       Digit4
       Digit5
       Digit6
       Digit7
       Digit8
       Digit9 |]

let private functions = [| F1; F2; F3; F4; F5; F6; F7; F8; F9; F10; F11; F12 |]

/// `key` is what the key writes in the person's layout and `code` its place on the keyboard. Letters and signs follow
/// the layout; digits follow the place, because with Shift they write something else.
let key (key: string) (code: string) : Key =
    let letter (value: string) =
        if value.Length = 1 && Char.IsAsciiLetter value[0] then
            Some letters[int (Char.ToUpperInvariant value[0]) - int 'A']
        else
            None

    let digit =
        if code.StartsWith "Digit" || code.StartsWith "Numpad" then
            match Int32.TryParse(code.AsSpan(if code.StartsWith "D" then 5 else 6)) with
            | true, value when value < 10 && (code.StartsWith "D" || key.Length = 1) -> Some digits[value]
            | _ -> None
        else
            None

    let named =
        match key with
        | "Escape" -> Some Escape
        | "Enter" -> Some Enter
        | "Backspace" -> Some Backspace
        | "Tab" -> Some Tab
        | " " -> Some Space
        | "ArrowUp" -> Some ArrowUp
        | "ArrowDown" -> Some ArrowDown
        | "ArrowLeft" -> Some ArrowLeft
        | "ArrowRight" -> Some ArrowRight
        | "Home" -> Some Home
        | "End" -> Some End
        | "PageUp" -> Some PageUp
        | "PageDown" -> Some PageDown
        | "Delete" -> Some Delete
        | "Insert" -> Some Insert
        | "="
        | "+" -> Some Equals
        | "-" -> Some Minus
        | "," -> Some Comma
        | "." -> Some Period
        | ";" -> Some Semicolon
        | "/" -> Some Slash
        | "[" -> Some LeftBracket
        | "]" -> Some RightBracket
        | "`" -> Some Backquote
        | _ when key.Length > 1 && key[0] = 'F' ->
            match Int32.TryParse(key.AsSpan 1) with
            | true, value when value >= 1 && value <= 12 -> Some functions[value - 1]
            | _ -> None
        | _ -> None

    // Where the layout has no Latin letters, or a modifier changes what the key writes, its place decides.
    let place () =
        if code.StartsWith "Key" then letter (code.Substring 3)
        elif code = "Backquote" then Some Backquote
        else None

    digit
    |> Option.orElse (letter key)
    |> Option.orElse named
    |> Option.orElseWith place
    |> Option.defaultValue (Unknown 0)

let private button value =
    match value with
    | 0 -> Primary
    | 1 -> Auxiliary
    | 2 -> Secondary
    | other -> UnknownButton other

let private buttons flags =
    set
        [ if flags &&& 1 <> 0 then
              Primary
          if flags &&& 2 <> 0 then
              Secondary
          if flags &&& 4 <> 0 then
              Auxiliary ]

/// The input event of a message, or nothing when the message is about something else.
let read (fields: string[]) : InputEvent option =
    match fields[0] with
    | "pointer" ->
        Some(
            Pointer
                { Id = int64 (number fields[1])
                  Kind =
                    match fields[2] with
                    | "touch" -> Touch
                    | "pen" -> Pen
                    | _ -> Mouse
                  Position =
                    { X = float32 (number fields[3])
                      Y = float32 (number fields[4]) }
                  ChangedButton =
                    match int fields[5] with
                    | -1 -> None
                    | value -> Some(button value)
                  Buttons = buttons (int fields[6])
                  Pressure = Some(float32 (number fields[7]))
                  WheelDelta =
                    { X = float32 (number fields[8])
                      Y = float32 (number fields[9]) }
                  Modifiers = modifiers fields[10]
                  Timestamp = timestamp fields[11] }
        )
    | "key" ->
        Some(
            Key
                { Key = key fields[1] fields[2]
                  NativeCode = 0
                  IsRepeat = fields[3] = "1"
                  Modifiers = modifiers fields[4]
                  Timestamp = timestamp fields[5] }
        )
    | "text" -> Some(TextCommitted fields[1])
    | "composing" ->
        Some(
            CompositionChanged
                { Text = fields[1]
                  SelectionStart = fields[1].Length
                  SelectionLength = 0
                  ReplacementStart = 0
                  ReplacementLength = 0 }
        )
    | _ -> None

let cursor (value: Cursor) =
    match value with
    | Default -> "default"
    | Text -> "text"
    | Hand -> "pointer"
    | ResizeHorizontal -> "ew-resize"
    | ResizeVertical -> "ns-resize"
    | ResizeNorthWestSouthEast -> "nwse-resize"
    | ResizeNorthEastSouthWest -> "nesw-resize"
    | Hidden -> "none"

/// The kinds of file of a dialog as the page asks for them.
let accept (filters: FileFilter list) =
    if filters |> List.exists _.Extensions.IsEmpty then
        ""
    else
        String.Join(',', filters |> List.collect _.Extensions |> List.distinct |> List.map ((+) "."))
