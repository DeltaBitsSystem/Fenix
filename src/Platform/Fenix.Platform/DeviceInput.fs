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
    let q = 20
    let r = 21
    let s = 22
    let v = 25
    let w = 26
    let x = 27
    let z = 29
    let digit1 = 30
    let digit2 = 31
    let digit3 = 32
    let digit4 = 33
    let digit5 = 34
    let enter = 40
    let escape = 41
    let tab = 43
    let space = 44
    let f11 = 68
    let f12 = 69
    let leftControl = 224
    let leftShift = 225
    let leftAlt = 226

module MouseButton =
    let left = 1
    let middle = 2
    let right = 3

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
    /// The time the frame after one started at `now` is due, given that one was due at `due`.
    /// Keeps the average rate, but does not try to recover time lost to a stall.
    let next (interval: int64) (due: int64) (now: int64) =
        if interval <= 0L then now
        elif now - due > interval then now + interval
        else due + interval
