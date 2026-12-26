namespace Fenix.Platform.Sdl

open System
open System.Runtime.InteropServices
open Fenix.Core
open Fenix.Platform

module internal SdlInput =
    let mousePointerId = 1L
    let touchPointerIdOffset = 1L <<< 56
    let penPointerIdOffset = 2L <<< 56
    let syntheticTouchMouseId = 0xFFFFFFFFu
    let syntheticPenMouseId = 0xFFFFFFFEu
    let fingerWindowIdOffset = 52
    let defaultWindowIdOffset = 16
    let scancodeUnknown = 0
    let mouseWheelFlipped = 1
    let penAxisPressure = 0

    let private pointerIdMask = 0x00FF_FFFF_FFFF_FFFFL
    let private zeroPoint = { X = 0f; Y = 0f }

    let touchPointerId (fingerId: int64) =
        (fingerId &&& pointerIdMask) ||| touchPointerIdOffset

    let penPointerId (penId: int64) =
        (penId &&& pointerIdMask) ||| penPointerIdOffset

    let isSyntheticMouse (which: uint32) =
        which = syntheticTouchMouseId || which = syntheticPenMouseId

    let windowIdOffset (eventType: uint32) =
        match eventType with
        | SdlNative.EventFingerDown
        | SdlNative.EventFingerUp
        | SdlNative.EventFingerMotion
        | SdlNative.EventFingerCanceled -> fingerWindowIdOffset
        | _ -> defaultWindowIdOffset

    let mapScancode (scancode: int) : Key =
        match scancode with
        | 4 -> KeyA
        | 5 -> KeyB
        | 6 -> KeyC
        | 7 -> KeyD
        | 8 -> KeyE
        | 9 -> KeyF
        | 10 -> KeyG
        | 11 -> KeyH
        | 12 -> KeyI
        | 13 -> KeyJ
        | 14 -> KeyK
        | 15 -> KeyL
        | 16 -> KeyM
        | 17 -> KeyN
        | 18 -> KeyO
        | 19 -> KeyP
        | 20 -> KeyQ
        | 21 -> KeyR
        | 22 -> KeyS
        | 23 -> KeyT
        | 24 -> KeyU
        | 25 -> KeyV
        | 26 -> KeyW
        | 27 -> KeyX
        | 28 -> KeyY
        | 29 -> KeyZ
        | 30 -> Digit1
        | 31 -> Digit2
        | 32 -> Digit3
        | 33 -> Digit4
        | 34 -> Digit5
        | 35 -> Digit6
        | 36 -> Digit7
        | 37 -> Digit8
        | 38 -> Digit9
        | 39 -> Digit0
        | 40 -> Enter
        | 41 -> Escape
        | 42 -> Backspace
        | 43 -> Tab
        | 44 -> Space
        | 58 -> F1
        | 59 -> F2
        | 60 -> F3
        | 61 -> F4
        | 62 -> F5
        | 63 -> F6
        | 64 -> F7
        | 65 -> F8
        | 66 -> F9
        | 67 -> F10
        | 68 -> F11
        | 69 -> F12
        | 73 -> Insert
        | 74 -> Home
        | 75 -> PageUp
        | 76 -> Delete
        | 77 -> End
        | 78 -> PageDown
        | 79 -> ArrowRight
        | 80 -> ArrowLeft
        | 81 -> ArrowDown
        | 82 -> ArrowUp
        | 88 -> Enter
        | other -> Unknown other

    let mapModifiers (modifiers: int) : KeyModifiers =
        { Ctrl = modifiers &&& 0x00C0 <> 0
          Shift = modifiers &&& 0x0003 <> 0
          Alt = modifiers &&& 0x0300 <> 0
          Meta = modifiers &&& 0x0C00 <> 0 }

    /// Punctuation moves between layouts, so it is told by the character of the key and not by its place.
    let mapPunctuation (keycode: int) =
        match keycode with
        | 0x3D
        | 0x2B
        | 0x40000057 -> Some Equals
        | 0x2D
        | 0x40000056 -> Some Minus
        | 0x2C -> Some Comma
        | 0x2E -> Some Period
        | 0x3B -> Some Semicolon
        | 0x2F
        | 0x40000054 -> Some Slash
        | 0x5B -> Some LeftBracket
        | 0x5D -> Some RightBracket
        | 0x60 -> Some Backquote
        | _ -> None

    let publishesKeyEvent (eventType: uint32) = eventType = SdlNative.EventKeyDown

    let mapKeyEvent (scancode: int) (nativeCode: int) (modifiers: int) (isRepeat: bool) (timestamp: int64) : KeyEvent =
        let key =
            match mapScancode scancode with
            | Unknown _ as unknown -> mapPunctuation nativeCode |> Option.defaultValue unknown
            | known -> known

        { Key = key
          NativeCode = nativeCode
          IsRepeat = isRepeat
          Modifiers = mapModifiers modifiers
          Timestamp = timestamp }

    let mapMouseButton (button: int) : PointerButton =
        match button with
        | 1 -> Primary
        | 2 -> Auxiliary
        | 3 -> Secondary
        | other -> UnknownButton other

    let buttonsFromMask (mask: uint32) : Set<PointerButton> =
        let buttonForBit bit =
            match bit with
            | 0 -> Primary
            | 1 -> Auxiliary
            | 2 -> Secondary
            | other -> UnknownButton(other + 1)

        [ 0..31 ]
        |> List.choose (fun bit ->
            if mask &&& (1u <<< bit) <> 0u then
                Some(buttonForBit bit)
            else
                None)
        |> Set.ofList

    let mapWheelDelta (direction: int) (x: float32) (y: float32) : Point =
        let sign = if direction = mouseWheelFlipped then -1f else 1f
        { X = x * sign; Y = y * sign }

    let mapComposition (text: string) (start: int) (length: int) : InputEvent =
        if System.String.IsNullOrEmpty text then
            CompositionEnded
        else
            let selectionStart = max 0 start
            let selectionLength = max 0 length

            CompositionChanged
                { Text = text
                  SelectionStart = selectionStart
                  SelectionLength = selectionLength
                  ReplacementStart = selectionStart
                  ReplacementLength = selectionLength }

    let mapTouchPosition (logicalWidth: float32) (logicalHeight: float32) (x: float32) (y: float32) : Point =
        { X = x * logicalWidth
          Y = y * logicalHeight }

    let mouseMotion (x: float32) (y: float32) (buttonState: uint32) (modifiers: int) (timestamp: int64) : PointerEvent =
        { Id = mousePointerId
          Kind = Mouse
          Position = { X = x; Y = y }
          ChangedButton = None
          Buttons = buttonsFromMask buttonState
          Pressure = None
          WheelDelta = zeroPoint
          Modifiers = mapModifiers modifiers
          Timestamp = timestamp }

    let mouseButton
        (x: float32)
        (y: float32)
        (button: int)
        (isDown: bool)
        (buttons: Set<PointerButton>)
        (modifiers: int)
        (timestamp: int64)
        : PointerEvent =
        let changed = mapMouseButton button

        { Id = mousePointerId
          Kind = Mouse
          Position = { X = x; Y = y }
          ChangedButton = Some changed
          Buttons =
            if isDown then
                Set.add changed buttons
            else
                Set.remove changed buttons
          Pressure = None
          WheelDelta = zeroPoint
          Modifiers = mapModifiers modifiers
          Timestamp = timestamp }

    let mouseWheel
        (x: float32)
        (y: float32)
        (buttons: Set<PointerButton>)
        (delta: Point)
        (modifiers: int)
        (timestamp: int64)
        : PointerEvent =
        { Id = mousePointerId
          Kind = Mouse
          Position = { X = x; Y = y }
          ChangedButton = None
          Buttons = buttons
          Pressure = None
          WheelDelta = delta
          Modifiers = mapModifiers modifiers
          Timestamp = timestamp }

    let touchPointer
        (fingerId: int64)
        (logicalWidth: float32)
        (logicalHeight: float32)
        (x: float32)
        (y: float32)
        (changedButton: PointerButton option)
        (buttons: Set<PointerButton>)
        (pressure: float32)
        (modifiers: int)
        (timestamp: int64)
        : PointerEvent =
        { Id = touchPointerId fingerId
          Kind = Touch
          Position = mapTouchPosition logicalWidth logicalHeight x y
          ChangedButton = changedButton
          Buttons = buttons
          Pressure = Some pressure
          WheelDelta = zeroPoint
          Modifiers = mapModifiers modifiers
          Timestamp = timestamp }

    let penPointerButton (button: int) : PointerButton =
        match button with
        | 1 -> Secondary
        | 2 -> Auxiliary
        | other -> UnknownButton other

    let penButtonsFromState (state: uint32) : Set<PointerButton> =
        let buttonForBit bit =
            match bit with
            | 0 -> Primary
            | 1 -> Secondary
            | 2 -> Auxiliary
            | other -> UnknownButton other

        [ 0..5 ]
        |> List.choose (fun bit ->
            if state &&& (1u <<< bit) <> 0u then
                Some(buttonForBit bit)
            else
                None)
        |> Set.ofList

    let penPressure (axis: int) (value: float32) : float32 option =
        if axis = penAxisPressure then Some value else None

    let mapCursor (cursor: Cursor) : int option =
        match cursor with
        | Default -> Some 0
        | Text -> Some 1
        | Hand -> Some 11
        | ResizeHorizontal -> Some 7
        | ResizeVertical -> Some 8
        | ResizeNorthWestSouthEast -> Some 5
        | ResizeNorthEastSouthWest -> Some 6
        | Hidden -> None

    let penPointer
        (penId: int64)
        (x: float32)
        (y: float32)
        (buttons: Set<PointerButton>)
        (changedButton: PointerButton option)
        (pressure: float32 option)
        (modifiers: int)
        (timestamp: int64)
        : PointerEvent =
        { Id = penPointerId penId
          Kind = Pen
          Position = { X = x; Y = y }
          ChangedButton = changedButton
          Buttons = buttons
          Pressure = pressure
          WheelDelta = zeroPoint
          Modifiers = mapModifiers modifiers
          Timestamp = timestamp }

    /// Reads a keyboard or mouse event as a device transition. Key repeats and mouse events SDL
    /// synthesizes from touch or pen are not device transitions.
    let readDeviceInput (eventType: uint32) (buffer: nativeint) : DeviceInput voption =
        let readFloat offset =
            BitConverter.Int32BitsToSingle(Marshal.ReadInt32(buffer, offset))

        let timestamp = Marshal.ReadInt64(buffer, 8)

        let fromMouse () =
            not (isSyntheticMouse (uint32 (Marshal.ReadInt32(buffer, 20))))

        match eventType with
        | SdlNative.EventKeyDown when Marshal.ReadByte(buffer, 37) = 0uy ->
            ValueSome(DeviceInput.create DeviceInputKind.KeyDown (Marshal.ReadInt32(buffer, 24)) timestamp)
        | SdlNative.EventKeyUp ->
            ValueSome(DeviceInput.create DeviceInputKind.KeyUp (Marshal.ReadInt32(buffer, 24)) timestamp)
        | SdlNative.EventMouseMotion when fromMouse () ->
            ValueSome(DeviceInput.motion (readFloat 36) (readFloat 40) timestamp)
        | SdlNative.EventMouseButtonDown when fromMouse () ->
            ValueSome(DeviceInput.create DeviceInputKind.ButtonDown (int (Marshal.ReadByte(buffer, 24))) timestamp)
        | SdlNative.EventMouseButtonUp when fromMouse () ->
            ValueSome(DeviceInput.create DeviceInputKind.ButtonUp (int (Marshal.ReadByte(buffer, 24))) timestamp)
        | SdlNative.EventMouseWheel when fromMouse () ->
            let delta =
                mapWheelDelta (Marshal.ReadInt32(buffer, 32)) (readFloat 24) (readFloat 28)

            ValueSome
                { DeviceInput.create DeviceInputKind.Wheel 0 timestamp with
                    DeltaX = delta.X
                    DeltaY = delta.Y }
        | _ -> ValueNone

    /// Events that belong to the device queue while the pointer is captured, repeats included.
    let isDeviceEvent (eventType: uint32) =
        match eventType with
        | SdlNative.EventKeyDown
        | SdlNative.EventKeyUp
        | SdlNative.EventTextInput
        | SdlNative.EventTextEditing
        | SdlNative.EventMouseMotion
        | SdlNative.EventMouseButtonDown
        | SdlNative.EventMouseButtonUp
        | SdlNative.EventMouseWheel -> true
        | _ -> false
