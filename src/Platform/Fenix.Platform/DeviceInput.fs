namespace Fenix.Platform

[<RequireQualifiedAccess; Struct>]
type DeviceInputKind =
    | KeyDown
    | KeyUp
    | ButtonDown
    | ButtonUp
    | Motion
    | Wheel
    /// The window lost the pointer or the focus: every held key and button counts as released.
    | Released

/// One device transition, before any UI interpretation.
[<Struct>]
type DeviceInput =
    {
        Kind: DeviceInputKind
        /// USB HID usage of a key (see `Scancode`), or the number of a mouse button (see `MouseButton`).
        Code: int
        /// Unaccelerated counts for `Motion`, notches for `Wheel`.
        DeltaX: float32
        DeltaY: float32
        /// Nanoseconds, on the clock of `IDeviceInput.Now`.
        Timestamp: int64
    }

module DeviceInput =
    let create kind code timestamp =
        { Kind = kind
          Code = code
          DeltaX = 0f
          DeltaY = 0f
          Timestamp = timestamp }

    let motion deltaX deltaY timestamp =
        { Kind = DeviceInputKind.Motion
          Code = 0
          DeltaX = deltaX
          DeltaY = deltaY
          Timestamp = timestamp }

/// Physical key positions, named after the US layout, so WASD stays in place on every keyboard.
module Scancode =
    let a = 4
    let b = 5
    let c = 6
    let d = 7
    let e = 8
    let f = 9
    let g = 10
    let h = 11
    let i = 12
    let j = 13
    let k = 14
    let l = 15
    let m = 16
    let n = 17
    let o = 18
    let p = 19
    let q = 20
    let r = 21
    let s = 22
    let t = 23
    let u = 24
    let v = 25
    let w = 26
    let x = 27
    let y = 28
    let z = 29
    let digit1 = 30
    let digit2 = 31
    let digit3 = 32
    let digit4 = 33
    let digit5 = 34
    let digit6 = 35
    let digit7 = 36
    let digit8 = 37
    let digit9 = 38
    let digit0 = 39
    let enter = 40
    let escape = 41
    let backspace = 42
    let tab = 43
    let space = 44
    let minus = 45
    let equal = 46
    let leftBracket = 47
    let rightBracket = 48
    let backslash = 49
    let nonUsHash = 50
    let semicolon = 51
    let apostrophe = 52
    let grave = 53
    let comma = 54
    let period = 55
    let slash = 56
    let capsLock = 57
    let f1 = 58
    let f2 = 59
    let f3 = 60
    let f4 = 61
    let f5 = 62
    let f6 = 63
    let f7 = 64
    let f8 = 65
    let f9 = 66
    let f10 = 67
    let f11 = 68
    let f12 = 69
    let printScreen = 70
    let scrollLock = 71
    let pause = 72
    let insert = 73
    let home = 74
    let pageUp = 75
    let delete = 76
    let ``end`` = 77
    let pageDown = 78
    let right = 79
    let left = 80
    let down = 81
    let up = 82
    let numLock = 83
    let numpadDivide = 84
    let numpadMultiply = 85
    let numpadSubtract = 86
    let numpadAdd = 87
    let numpadEnter = 88
    let numpad1 = 89
    let numpad2 = 90
    let numpad3 = 91
    let numpad4 = 92
    let numpad5 = 93
    let numpad6 = 94
    let numpad7 = 95
    let numpad8 = 96
    let numpad9 = 97
    let numpad0 = 98
    let numpadDecimal = 99
    let nonUsBackslash = 100
    let menu = 101
    let f13 = 104
    let f14 = 105
    let f15 = 106
    let f16 = 107
    let f17 = 108
    let f18 = 109
    let f19 = 110
    let f20 = 111
    let f21 = 112
    let f22 = 113
    let f23 = 114
    let f24 = 115
    let leftControl = 224
    let leftShift = 225
    let leftAlt = 226
    let leftMeta = 227
    let rightControl = 228
    let rightShift = 229
    let rightAlt = 230
    let rightMeta = 231

    let private names =
        let table = Array.create<string | null> 256 null

        for code, name in
            [ a, "A"
              b, "B"
              c, "C"
              d, "D"
              e, "E"
              f, "F"
              g, "G"
              h, "H"
              i, "I"
              j, "J"
              k, "K"
              l, "L"
              m, "M"
              n, "N"
              o, "O"
              p, "P"
              q, "Q"
              r, "R"
              s, "S"
              t, "T"
              u, "U"
              v, "V"
              w, "W"
              x, "X"
              y, "Y"
              z, "Z"
              digit1, "1"
              digit2, "2"
              digit3, "3"
              digit4, "4"
              digit5, "5"
              digit6, "6"
              digit7, "7"
              digit8, "8"
              digit9, "9"
              digit0, "0"
              enter, "Enter"
              escape, "Escape"
              backspace, "Backspace"
              tab, "Tab"
              space, "Space"
              minus, "-"
              equal, "="
              leftBracket, "["
              rightBracket, "]"
              backslash, "\\"
              nonUsHash, "#"
              semicolon, ";"
              apostrophe, "'"
              grave, "`"
              comma, ","
              period, "."
              slash, "/"
              capsLock, "Caps Lock"
              f1, "F1"
              f2, "F2"
              f3, "F3"
              f4, "F4"
              f5, "F5"
              f6, "F6"
              f7, "F7"
              f8, "F8"
              f9, "F9"
              f10, "F10"
              f11, "F11"
              f12, "F12"
              printScreen, "Print Screen"
              scrollLock, "Scroll Lock"
              pause, "Pause"
              insert, "Insert"
              home, "Home"
              pageUp, "Page Up"
              delete, "Delete"
              ``end``, "End"
              pageDown, "Page Down"
              right, "Right"
              left, "Left"
              down, "Down"
              up, "Up"
              numLock, "Num Lock"
              numpadDivide, "Num /"
              numpadMultiply, "Num *"
              numpadSubtract, "Num -"
              numpadAdd, "Num +"
              numpadEnter, "Num Enter"
              numpad1, "Num 1"
              numpad2, "Num 2"
              numpad3, "Num 3"
              numpad4, "Num 4"
              numpad5, "Num 5"
              numpad6, "Num 6"
              numpad7, "Num 7"
              numpad8, "Num 8"
              numpad9, "Num 9"
              numpad0, "Num 0"
              numpadDecimal, "Num ."
              nonUsBackslash, "<"
              menu, "Menu"
              f13, "F13"
              f14, "F14"
              f15, "F15"
              f16, "F16"
              f17, "F17"
              f18, "F18"
              f19, "F19"
              f20, "F20"
              f21, "F21"
              f22, "F22"
              f23, "F23"
              f24, "F24"
              leftControl, "Left Ctrl"
              leftShift, "Left Shift"
              leftAlt, "Left Alt"
              leftMeta, "Left Meta"
              rightControl, "Right Ctrl"
              rightShift, "Right Shift"
              rightAlt, "Right Alt"
              rightMeta, "Right Meta" ] do
            table[code] <- name

        table

    /// The short name a settings screen shows for a key, after its position on the US layout.
    let displayName code =
        if code < 0 || code >= names.Length then
            $"Key {code}"
        else
            match names[code] with
            | null -> $"Key {code}"
            | name -> name

module MouseButton =
    let left = 1
    let middle = 2
    let right = 3
    let back = 4
    let forward = 5

    let displayName button =
        if button = left then "Left Mouse"
        elif button = middle then "Middle Mouse"
        elif button = right then "Right Mouse"
        else $"Mouse {button}"

/// What an action answers to: a physical key, a mouse button or a notch of the wheel.
[<RequireQualifiedAccess; Struct>]
type DeviceBinding =
    | Key of scancode: int
    | Button of button: int
    | WheelUp
    | WheelDown

/// The answer of a screen that waits for the next key.
[<RequireQualifiedAccess; Struct>]
type BindingCapture =
    | Waiting
    | Cancelled
    | Captured of DeviceBinding

module DeviceBinding =
    let displayName binding =
        match binding with
        | DeviceBinding.Key code -> Scancode.displayName code
        | DeviceBinding.Button button -> MouseButton.displayName button
        | DeviceBinding.WheelUp -> "Wheel Up"
        | DeviceBinding.WheelDown -> "Wheel Down"

    /// A stable text for a settings file: it does not change when the display names do.
    let format binding =
        match binding with
        | DeviceBinding.Key code -> $"key:{code}"
        | DeviceBinding.Button button -> $"button:{button}"
        | DeviceBinding.WheelUp -> "wheel:up"
        | DeviceBinding.WheelDown -> "wheel:down"

    let tryParse (text: string) =
        let number (digits: string) highest =
            match System.Int32.TryParse digits with
            | true, value when value > 0 && value <= highest -> ValueSome value
            | _ -> ValueNone

        match text with
        | null -> ValueNone
        | "wheel:up" -> ValueSome DeviceBinding.WheelUp
        | "wheel:down" -> ValueSome DeviceBinding.WheelDown
        | text when text.StartsWith("key:", System.StringComparison.Ordinal) ->
            number (text.Substring 4) 511 |> ValueOption.map DeviceBinding.Key
        | text when text.StartsWith("button:", System.StringComparison.Ordinal) ->
            number (text.Substring 7) 32 |> ValueOption.map DeviceBinding.Button
        | _ -> ValueNone

    /// The binding a transition presses, if it presses one. Allocates nothing.
    let pressedBy (input: DeviceInput) =
        match input.Kind with
        | DeviceInputKind.KeyDown -> ValueSome(DeviceBinding.Key input.Code)
        | DeviceInputKind.ButtonDown -> ValueSome(DeviceBinding.Button input.Code)
        | DeviceInputKind.Wheel when input.DeltaY > 0f -> ValueSome DeviceBinding.WheelUp
        | DeviceInputKind.Wheel when input.DeltaY < 0f -> ValueSome DeviceBinding.WheelDown
        | _ -> ValueNone

    /// Feeds one transition to a screen that waits for a new binding. Escape and losing the
    /// window cancel it; releases, such as that of the click that opened it, are ignored.
    let capture (input: DeviceInput) =
        match input.Kind with
        | DeviceInputKind.Released -> BindingCapture.Cancelled
        | DeviceInputKind.KeyDown when input.Code = Scancode.escape -> BindingCapture.Cancelled
        | _ ->
            match pressedBy input with
            | ValueSome binding -> BindingCapture.Captured binding
            | ValueNone -> BindingCapture.Waiting

/// Raw keyboard and mouse for games: relative motion without acceleration, key releases and the
/// time of every transition. A window that supports it implements this next to `IWindow`. Use it
/// on the window thread.
type IDeviceInput =
    /// While true the pointer is hidden and confined, and keyboard and mouse reach only this
    /// queue, not `IWindow.InputEvents`. Losing the focus turns it off and queues `Released`.
    abstract member Captured: bool with get, set
    /// Takes the oldest transition that was not read yet.
    abstract member TryRead: unit -> DeviceInput voption
    /// Queues a transition as if the device had produced it, for scripted runs.
    abstract member Post: DeviceInput -> unit
    abstract member Now: int64

/// A growable ring that allocates only when more input is waiting than ever before, because
/// dropping a key release would leave the key held.
type DeviceInputQueue(capacity: int) =
    let mutable items = Array.zeroCreate<DeviceInput> (max 2 capacity)
    let mutable head = 0
    let mutable count = 0

    member _.Count = count

    member _.Enqueue(input: DeviceInput) =
        if count = items.Length then
            let larger = Array.zeroCreate (items.Length * 2)

            for index in 0 .. count - 1 do
                larger[index] <- items[(head + index) % items.Length]

            items <- larger
            head <- 0

        items[(head + count) % items.Length] <- input
        count <- count + 1

    member _.TryDequeue() =
        if count = 0 then
            ValueNone
        else
            let input = items[head]
            head <- (head + 1) % items.Length
            count <- count - 1
            ValueSome input

/// Implemented by a window whose scene drives its own frames. It lets the host tell a frame only
/// the scene asked for, where the UI has not changed, from one that must paint the UI.
type ISceneFrames =
    /// Asks for the next frame on behalf of the scene. Only from the window thread.
    abstract member RequestSceneFrame: unit -> unit
    /// During a frame: true when nothing but the scene asked for it.
    abstract member FrameIsSceneOnly: bool
    /// Highest rate of scene frames, or 0 for no limit.
    abstract member MaxSceneFramesPerSecond: int with get, set

/// Decides when the next scene frame is due under a frame rate limit, in clock ticks.
module FramePace =
    /// Ticks until the next frame may start. A UI that changes over a paced scene waits for the scene's turn:
    /// a frame of its own would leave the next one late. Without a scene it does not wait.
    let remaining scenePending maxFramesPerSecond (due: int64) (now: int64) =
        if scenePending && maxFramesPerSecond > 0 then
            max 0L (due - now)
        else
            0L

    /// The time the frame after one started at `now` is due, given that one was due at `due`.
    /// Keeps the average rate, but does not try to recover time lost to a stall.
    let next (interval: int64) (due: int64) (now: int64) =
        if interval <= 0L then now
        elif now - due > interval then now + interval
        else due + interval
