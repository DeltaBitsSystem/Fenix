namespace Fenix.Platform

open Fenix.Core

type Key =
    | KeyA
    | KeyB
    | KeyC
    | KeyD
    | KeyE
    | KeyF
    | KeyG
    | KeyH
    | KeyI
    | KeyJ
    | KeyK
    | KeyL
    | KeyM
    | KeyN
    | KeyO
    | KeyP
    | KeyQ
    | KeyR
    | KeyS
    | KeyT
    | KeyU
    | KeyV
    | KeyW
    | KeyX
    | KeyY
    | KeyZ
    | Digit0
    | Digit1
    | Digit2
    | Digit3
    | Digit4
    | Digit5
    | Digit6
    | Digit7
    | Digit8
    | Digit9
    | Escape
    | Enter
    | Backspace
    | Tab
    | Space
    | ArrowUp
    | ArrowDown
    | ArrowLeft
    | ArrowRight
    | Home
    | End
    | PageUp
    | PageDown
    | Delete
    | Insert
    | F1
    | F2
    | F3
    | F4
    | F5
    | F6
    | F7
    | F8
    | F9
    | F10
    | F11
    | F12
    /// Named for the character it writes, wherever the keyboard's layout puts it. `+` counts as `Equals`.
    | Equals
    | Minus
    | Comma
    | Period
    | Semicolon
    | Slash
    | LeftBracket
    | RightBracket
    | Backquote
    | Unknown of int

type KeyModifiers =
    { Ctrl: bool
      Shift: bool
      Alt: bool
      Meta: bool }
