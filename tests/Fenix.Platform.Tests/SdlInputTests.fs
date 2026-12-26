module Fenix.Platform.Tests.SdlInputTests

open Expecto
open Fenix.Core
open Fenix.Platform
open Fenix.Platform.Sdl

let private modifiers ctrl shift alt meta =
    { Ctrl = ctrl
      Shift = shift
      Alt = alt
      Meta = meta }

let tests =
    testList
        "Fenix.Platform.SdlInput"
        [ test "only key-down events become input actions" {
              Expect.isTrue (SdlInput.publishesKeyEvent SdlNative.EventKeyDown) "Key down reaches Elmish once"

              Expect.isFalse
                  (SdlInput.publishesKeyEvent SdlNative.EventKeyUp)
                  "Key up must not repeat clipboard or editing actions"
          }
          test "SDL scancodes map to letters" {
              Expect.equal (SdlInput.mapScancode 4) KeyA "A"
              Expect.equal (SdlInput.mapScancode 20) KeyQ "Q"
              Expect.equal (SdlInput.mapScancode 29) KeyZ "Z"
          }

          test "SDL scancodes map to digits" {
              Expect.equal (SdlInput.mapScancode 30) Digit1 "1"
              Expect.equal (SdlInput.mapScancode 38) Digit9 "9"
              Expect.equal (SdlInput.mapScancode 39) Digit0 "0"
          }

          test "SDL scancodes map to named keys" {
              Expect.equal (SdlInput.mapScancode 40) Enter "Return"
              Expect.equal (SdlInput.mapScancode 41) Escape "Escape"
              Expect.equal (SdlInput.mapScancode 42) Backspace "Backspace"
              Expect.equal (SdlInput.mapScancode 43) Tab "Tab"
              Expect.equal (SdlInput.mapScancode 44) Space "Space"
              Expect.equal (SdlInput.mapScancode 73) Insert "Insert"
              Expect.equal (SdlInput.mapScancode 74) Home "Home"
              Expect.equal (SdlInput.mapScancode 76) Delete "Delete"
              Expect.equal (SdlInput.mapScancode 77) End "End"
              Expect.equal (SdlInput.mapScancode 75) PageUp "Page up"
              Expect.equal (SdlInput.mapScancode 78) PageDown "Page down"
              Expect.equal (SdlInput.mapScancode 88) Enter "Keypad enter types what Enter does"
              Expect.equal (SdlInput.mapScancode 79) ArrowRight "Right"
              Expect.equal (SdlInput.mapScancode 80) ArrowLeft "Left"
              Expect.equal (SdlInput.mapScancode 81) ArrowDown "Down"
              Expect.equal (SdlInput.mapScancode 82) ArrowUp "Up"
          }

          test "SDL function scancodes map to F1 through F12" {
              Expect.equal (SdlInput.mapScancode 58) F1 "F1"
              Expect.equal (SdlInput.mapScancode 69) F12 "F12"
          }

          test "unmapped scancodes stay unknown and preserve the native scancode" {
              Expect.equal (SdlInput.mapScancode 0) (Unknown 0) "unknown scancode"
              Expect.equal (SdlInput.mapScancode 57) (Unknown 57) "caps lock has no contract case"
              Expect.equal (SdlInput.mapScancode 83) (Unknown 83) "num lock has no contract case"
              Expect.equal (SdlInput.mapScancode 400) (Unknown 400) "reserved scancode"
          }

          test "SDL modifier bits map to contract modifiers" {
              Expect.equal (SdlInput.mapModifiers 0) (modifiers false false false false) "none"
              Expect.equal (SdlInput.mapModifiers 0x0003) (modifiers false true false false) "shift"
              Expect.equal (SdlInput.mapModifiers 0x00C0) (modifiers true false false false) "ctrl"
              Expect.equal (SdlInput.mapModifiers 0x0300) (modifiers false false true false) "alt"
              Expect.equal (SdlInput.mapModifiers 0x0C00) (modifiers false false false true) "meta"

              Expect.equal (SdlInput.mapModifiers 0x0EC3) (modifiers true true true true) "all modifiers combined"
          }

          test "key events preserve native code, repeat flag and timestamp" {
              let event = SdlInput.mapKeyEvent 4 0x61 0x0003 true 123L
              Expect.equal (SdlInput.mapKeyEvent 48 0x2B 0 false 0L).Key Equals "The + of a Spanish keyboard"
              Expect.equal (SdlInput.mapKeyEvent 56 0x2D 0 false 0L).Key Minus "The - of a Spanish keyboard"
              Expect.equal event.Key KeyA "physical key"
              Expect.equal event.NativeCode 0x61 "native keycode"
              Expect.isTrue event.IsRepeat "repeat"
              Expect.equal event.Modifiers (modifiers false true false false) "shift"
              Expect.equal event.Timestamp 123L "timestamp"
          }

          test "key events map the release to the same physical key" {
              let event = SdlInput.mapKeyEvent 80 0x40000050 0 false 7L
              Expect.equal event.Key ArrowLeft "physical key"
              Expect.isFalse event.IsRepeat "release cannot repeat"
          }

          test "mouse buttons map left to primary and keep unknown indexes unknown" {
              Expect.equal (SdlInput.mapMouseButton 1) Primary "left"
              Expect.equal (SdlInput.mapMouseButton 3) Secondary "right"
              Expect.equal (SdlInput.mapMouseButton 2) Auxiliary "middle"
              Expect.equal (SdlInput.mapMouseButton 4) (UnknownButton 4) "X1"
              Expect.equal (SdlInput.mapMouseButton 5) (UnknownButton 5) "X2"
              Expect.equal (SdlInput.mapMouseButton 9) (UnknownButton 9) "unmapped"
              Expect.equal (SdlInput.mapMouseButton 0) (UnknownButton 0) "zero is not primary"
          }

          test "mouse button masks produce the complete pressed button set" {
              let expected =
                  Set.ofList [ Primary; Secondary; Auxiliary; UnknownButton 4; UnknownButton 5 ]

              Expect.equal (SdlInput.buttonsFromMask 0x1Fu) expected "all five documented buttons"
              Expect.equal (SdlInput.buttonsFromMask 0u) Set.empty "no buttons"

              Expect.equal
                  (SdlInput.buttonsFromMask (1u <<< 6))
                  (Set.singleton (UnknownButton 7))
                  "undocumented mask bits stay unknown"
          }

          test "mouse motion uses the stable mouse id and reports the full button set" {
              let event = SdlInput.mouseMotion 10f 20f 0b101u 0 7L
              Expect.equal event.Id SdlInput.mousePointerId "stable mouse id"
              Expect.equal event.Id 1L "mouse id is the documented constant"
              Expect.equal event.Kind Mouse "kind"
              Expect.equal event.Position { X = 10f; Y = 20f } "logical position"
              Expect.equal event.ChangedButton None "motion changes no button"
              Expect.equal event.Buttons (Set.ofList [ Primary; Secondary ]) "pressed buttons"
              Expect.equal event.Pressure None "mouse has no pressure"
              Expect.equal event.WheelDelta { X = 0f; Y = 0f } "no wheel delta"
              Expect.equal event.Timestamp 7L "timestamp"
          }

          test "mouse button presses and releases toggle only the changed button" {
              let pressed = SdlInput.mouseButton 1f 2f 1 true Set.empty 0 1L
              Expect.equal pressed.ChangedButton (Some Primary) "pressed primary"
              Expect.equal pressed.Buttons (Set.singleton Primary) "primary pressed"

              let released = SdlInput.mouseButton 1f 2f 1 false pressed.Buttons 0 2L
              Expect.equal released.ChangedButton (Some Primary) "released primary"
              Expect.equal released.Buttons Set.empty "primary released"

              let rightPressed = SdlInput.mouseButton 1f 2f 3 true (Set.singleton Primary) 0 3L
              Expect.equal rightPressed.ChangedButton (Some Secondary) "pressed secondary"
              Expect.equal rightPressed.Buttons (Set.ofList [ Primary; Secondary ]) "both pressed"
          }

          test "wheel deltas follow the SDL direction flag" {
              Expect.equal (SdlInput.mapWheelDelta 0 1.5f -2.5f) { X = 1.5f; Y = -2.5f } "normal"
              Expect.equal (SdlInput.mapWheelDelta 1 1.5f -2.5f) { X = -1.5f; Y = 2.5f } "flipped"

              let event =
                  SdlInput.mouseWheel 3f 4f (Set.singleton Primary) { X = -1.5f; Y = 2.5f } 0 9L

              Expect.equal event.WheelDelta { X = -1.5f; Y = 2.5f } "wheel delta"
              Expect.equal event.Position { X = 3f; Y = 4f } "pointer position"
              Expect.equal event.Buttons (Set.singleton Primary) "buttons stay pressed"
          }

          test "composition maps text, selection and replacement ranges" {
              let event = SdlInput.mapComposition "abc" 1 2

              Expect.equal
                  event
                  (CompositionChanged
                      { Text = "abc"
                        SelectionStart = 1
                        SelectionLength = 2
                        ReplacementStart = 1
                        ReplacementLength = 2 })
                  "composition"
          }

          test "composition maps unset SDL selection values to zero" {
              let event = SdlInput.mapComposition "a" -1 -1

              Expect.equal
                  event
                  (CompositionChanged
                      { Text = "a"
                        SelectionStart = 0
                        SelectionLength = 0
                        ReplacementStart = 0
                        ReplacementLength = 0 })
                  "unset values"
          }

          test "empty composition text ends the composition" {
              Expect.equal (SdlInput.mapComposition "" 0 0) CompositionEnded "empty text"
              Expect.equal (SdlInput.mapComposition null -1 -1) CompositionEnded "null text"
          }

          test "touch ids are stable, positive and distinct from the mouse id" {
              Expect.equal (SdlInput.touchPointerId 7L) (SdlInput.touchPointerId 7L) "stable"
              Expect.isTrue (SdlInput.touchPointerId 7L <> SdlInput.mousePointerId) "not the mouse"
              Expect.isTrue (SdlInput.touchPointerId 7L <> SdlInput.touchPointerId 8L) "distinct fingers"
              Expect.isTrue (SdlInput.penPointerId 7L <> SdlInput.touchPointerId 7L) "pen does not collide with touch"
              Expect.isTrue (SdlInput.penPointerId 7L <> SdlInput.mousePointerId) "pen does not collide with mouse"
              Expect.isTrue (SdlInput.touchPointerId 7L > 0L) "positive"
          }

          test "touch positions scale normalized coordinates by the logical window size" {
              Expect.equal (SdlInput.mapTouchPosition 800f 600f 0.5f 0.25f) { X = 400f; Y = 150f } "scaled"
              Expect.equal (SdlInput.mapTouchPosition 800f 600f -0.1f 1.2f) { X = -80f; Y = 720f } "unclamped"
          }

          test "touch pointers carry finger id, pressure and button state" {
              let event =
                  SdlInput.touchPointer 3L 800f 600f 0.5f 0.5f (Some Primary) (Set.singleton Primary) 0.75f 0 5L

              Expect.equal event.Id (SdlInput.touchPointerId 3L) "finger id"
              Expect.equal event.Kind Touch "kind"
              Expect.equal event.Position { X = 400f; Y = 300f } "logical position"
              Expect.equal event.ChangedButton (Some Primary) "changed button"
              Expect.equal event.Buttons (Set.singleton Primary) "buttons"
              Expect.equal event.Pressure (Some 0.75f) "pressure"
              Expect.equal event.Timestamp 5L "timestamp"
          }

          test "pen buttons derive from the complete pen input flags" {
              Expect.equal (SdlInput.penButtonsFromState 0u) Set.empty "none"
              Expect.equal (SdlInput.penButtonsFromState 0x01u) (Set.singleton Primary) "tip down"
              Expect.equal (SdlInput.penButtonsFromState 0x02u) (Set.singleton Secondary) "button 1"
              Expect.equal (SdlInput.penButtonsFromState 0x04u) (Set.singleton Auxiliary) "button 2"
              Expect.equal (SdlInput.penButtonsFromState 0x08u) (Set.singleton (UnknownButton 3)) "button 3"
              Expect.equal (SdlInput.penButtonsFromState 0x20u) (Set.singleton (UnknownButton 5)) "button 5"

              Expect.equal (SdlInput.penButtonsFromState 0x03u) (Set.ofList [ Primary; Secondary ]) "tip plus button 1"
          }

          test "pen button indexes never map to primary" {
              Expect.equal (SdlInput.penPointerButton 1) Secondary "button 1"
              Expect.equal (SdlInput.penPointerButton 2) Auxiliary "button 2"
              Expect.equal (SdlInput.penPointerButton 3) (UnknownButton 3) "button 3"
              Expect.equal (SdlInput.penPointerButton 5) (UnknownButton 5) "button 5"
          }

          test "only the pen pressure axis maps to contract pressure" {
              Expect.equal (SdlInput.penPressure 0 0.75f) (Some 0.75f) "pressure"
              Expect.equal (SdlInput.penPressure 1 45f) None "tilt has no contract case"
              Expect.equal (SdlInput.penPressure 6 0.4f) None "tangential pressure has no contract case"
          }

          test "pen pointers carry id, pressure and kind" {
              let event =
                  SdlInput.penPointer 9L 12f 34f (Set.singleton Primary) (Some Primary) (Some 0.5f) 0 11L

              Expect.equal event.Id (SdlInput.penPointerId 9L) "pen id"
              Expect.equal event.Kind Pen "kind"
              Expect.equal event.Position { X = 12f; Y = 34f } "position"
              Expect.equal event.Pressure (Some 0.5f) "pressure"
              Expect.equal event.Timestamp 11L "timestamp"
          }

          test "synthetic touch and pen mouse ids are recognized" {
              Expect.isTrue (SdlInput.isSyntheticMouse 0xFFFFFFFFu) "touch synthetic mouse"
              Expect.isTrue (SdlInput.isSyntheticMouse 0xFFFFFFFEu) "pen synthetic mouse"
              Expect.isFalse (SdlInput.isSyntheticMouse 0u) "no mouse"
              Expect.isFalse (SdlInput.isSyntheticMouse 3u) "real mouse"
          }

          test "finger events read the window id from the finger struct offset" {
              Expect.equal (SdlInput.windowIdOffset 0x700u) 52 "finger down"
              Expect.equal (SdlInput.windowIdOffset 0x703u) 52 "finger canceled"
              Expect.equal (SdlInput.windowIdOffset 0x400u) 16 "mouse motion"
              Expect.equal (SdlInput.windowIdOffset 0x1302u) 16 "pen down"
          } ]
