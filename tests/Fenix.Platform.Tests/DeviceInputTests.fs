module Fenix.Platform.Tests.DeviceInputTests

open System
open System.Runtime.InteropServices
open Expecto
open Fenix.Platform
open Fenix.Platform.Sdl

let private read eventType (fill: nativeint -> unit) =
    let buffer = Marshal.AllocHGlobal SdlNative.eventSize

    try
        Marshal.Copy(Array.zeroCreate<byte> SdlNative.eventSize, 0, buffer, SdlNative.eventSize)
        Marshal.WriteInt64(buffer, 8, 1234L)
        fill buffer
        SdlInput.readDeviceInput eventType buffer
    finally
        Marshal.FreeHGlobal buffer

let private writeFloat (buffer: nativeint) offset (value: float32) =
    Marshal.WriteInt32(buffer, offset, BitConverter.SingleToInt32Bits value)

let private transition kind code = DeviceInput.create kind code 1234L

let tests =
    testList
        "Fenix.Platform.DeviceInput"
        [ test "a key press and its release are two transitions" {
              let key eventType =
                  read eventType (fun buffer -> Marshal.WriteInt32(buffer, 24, Scancode.w))

              Expect.equal
                  (key SdlNative.EventKeyDown)
                  (ValueSome(transition DeviceInputKind.KeyDown Scancode.w))
                  "down"

              Expect.equal (key SdlNative.EventKeyUp) (ValueSome(transition DeviceInputKind.KeyUp Scancode.w)) "up"
          }

          test "a held key does not repeat" {
              let repeated =
                  read SdlNative.EventKeyDown (fun buffer -> Marshal.WriteByte(buffer, 37, 1uy))

              Expect.equal repeated ValueNone "a repeat is not a transition"
          }

          test "motion reads the relative counts, not the position" {
              let motion =
                  read SdlNative.EventMouseMotion (fun buffer ->
                      writeFloat buffer 28 400f
                      writeFloat buffer 32 300f
                      writeFloat buffer 36 -3f
                      writeFloat buffer 40 7f)

              Expect.equal motion (ValueSome(DeviceInput.motion -3f 7f 1234L)) "relative counts"
          }

          test "mouse events synthesized from touch are ignored" {
              let synthetic =
                  read SdlNative.EventMouseMotion (fun buffer -> Marshal.WriteInt32(buffer, 20, -1))

              Expect.equal synthetic ValueNone "touch is not a mouse"
          }

          test "the queue keeps the order when it grows after wrapping" {
              let queue = DeviceInputQueue 4
              let input code = transition DeviceInputKind.KeyDown code

              for code in 0..2 do
                  queue.Enqueue(input code)

              Expect.equal (queue.TryDequeue()) (ValueSome(input 0)) "first"
              Expect.equal (queue.TryDequeue()) (ValueSome(input 1)) "second"

              for code in 3..11 do
                  queue.Enqueue(input code)

              let rest = List.init queue.Count (fun _ -> queue.TryDequeue().Value.Code)

              Expect.equal rest [ 2..11 ] "nothing is lost or reordered"
              Expect.equal (queue.TryDequeue()) ValueNone "empty"
          }

          test "reading a warm queue allocates nothing" {
              let queue = DeviceInputQueue 64
              let input = DeviceInput.motion 1f 1f 0L

              let cycle () =
                  for _ in 1..32 do
                      queue.Enqueue input

                  while queue.TryDequeue().IsSome do
                      ()

              cycle ()
              let before = GC.GetAllocatedBytesForCurrentThread()

              for _ in 1..1000 do
                  cycle ()

              Expect.isLessThan (GC.GetAllocatedBytesForCurrentThread() - before) 1000L "under a byte per cycle"
          }

          test "every named key has its own name" {
              let named =
                  [ 4..101 ] @ [ 104..115 ] @ [ 224..231 ] |> List.map Scancode.displayName

              Expect.equal (List.distinct named).Length named.Length "no two keys share a name"

              Expect.isFalse
                  (named
                   |> List.exists (fun name -> name.StartsWith("Key ", StringComparison.Ordinal)))
                  "none is left as a number"

              Expect.equal (Scancode.displayName Scancode.leftControl) "Left Ctrl" "a modifier"
              Expect.equal (Scancode.displayName Scancode.f12) "F12" "a function key"
              Expect.equal (Scancode.displayName Scancode.digit0) "0" "a digit"
              Expect.equal (Scancode.displayName 200) "Key 200" "an unnamed key still shows something"
              Expect.equal (Scancode.displayName -1) "Key -1" "and so does a code out of range"
          }

          test "a binding survives the settings file" {
              for binding in
                  [ DeviceBinding.Key Scancode.w
                    DeviceBinding.Key Scancode.rightAlt
                    DeviceBinding.Button MouseButton.forward
                    DeviceBinding.WheelUp
                    DeviceBinding.WheelDown ] do
                  Expect.equal (DeviceBinding.tryParse (DeviceBinding.format binding)) (ValueSome binding) "round trip"

              for text in [ ""; "key:"; "key:x"; "key:-4"; "key:9999"; "button:0"; "wheel:left"; "W" ] do
                  Expect.equal (DeviceBinding.tryParse text) ValueNone text
          }

          test "capture takes the next press and nothing else" {
              let after kind code =
                  DeviceBinding.capture (transition kind code)

              Expect.equal (after DeviceInputKind.ButtonUp MouseButton.left) BindingCapture.Waiting "a release"
              Expect.equal (DeviceBinding.capture (DeviceInput.motion 3f 1f 0L)) BindingCapture.Waiting "motion"
              Expect.equal (after DeviceInputKind.KeyDown Scancode.escape) BindingCapture.Cancelled "escape"
              Expect.equal (after DeviceInputKind.Released 0) BindingCapture.Cancelled "the window lost the focus"

              Expect.equal
                  (after DeviceInputKind.KeyDown Scancode.leftAlt)
                  (BindingCapture.Captured(DeviceBinding.Key Scancode.leftAlt))
                  "a modifier on its own"

              Expect.equal
                  (after DeviceInputKind.ButtonDown MouseButton.back)
                  (BindingCapture.Captured(DeviceBinding.Button MouseButton.back))
                  "a side button"

              Expect.equal
                  (DeviceBinding.capture
                      { transition DeviceInputKind.Wheel 0 with
                          DeltaY = -1f })
                  (BindingCapture.Captured DeviceBinding.WheelDown)
                  "the wheel"
          }

          test "a frame limit keeps the average rate and forgives a stall" {
              Expect.equal (FramePace.next 100L 1000L 1020L) 1100L "a late frame does not shift the next ones"
              Expect.equal (FramePace.next 100L 1000L 5000L) 5100L "a stall is not recovered with a burst"
              Expect.equal (FramePace.next 0L 1000L 1020L) 1020L "no limit"

              Expect.equal (FramePace.remaining true 400 1100L 1020L) 80L "a UI over a scene keeps its turn"
              Expect.equal (FramePace.remaining true 400 1100L 1120L) 0L "late"
              Expect.equal (FramePace.remaining false 400 1100L 1020L) 0L "a UI alone does not wait"
              Expect.equal (FramePace.remaining true 0 1100L 1020L) 0L "nothing to wait for without a limit"
          } ]
