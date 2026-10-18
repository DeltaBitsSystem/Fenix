module Fenix.Platform.Silk.Interop

open Silk.NET.Input

let mapKey (key: Silk.NET.Input.Key) : Fenix.Platform.Key =
    match key with
    | Silk.NET.Input.Key.A -> Fenix.Platform.Key.KeyA
    | Silk.NET.Input.Key.B -> Fenix.Platform.Key.KeyB
    | Silk.NET.Input.Key.C -> Fenix.Platform.Key.KeyC
    | Silk.NET.Input.Key.D -> Fenix.Platform.Key.KeyD
    | Silk.NET.Input.Key.E -> Fenix.Platform.Key.KeyE
    | Silk.NET.Input.Key.F -> Fenix.Platform.Key.KeyF
    | Silk.NET.Input.Key.G -> Fenix.Platform.Key.KeyG
    | Silk.NET.Input.Key.H -> Fenix.Platform.Key.KeyH
    | Silk.NET.Input.Key.I -> Fenix.Platform.Key.KeyI
    | Silk.NET.Input.Key.J -> Fenix.Platform.Key.KeyJ
    | Silk.NET.Input.Key.K -> Fenix.Platform.Key.KeyK
    | Silk.NET.Input.Key.L -> Fenix.Platform.Key.KeyL
    | Silk.NET.Input.Key.M -> Fenix.Platform.Key.KeyM
    | Silk.NET.Input.Key.N -> Fenix.Platform.Key.KeyN
    | Silk.NET.Input.Key.O -> Fenix.Platform.Key.KeyO
    | Silk.NET.Input.Key.P -> Fenix.Platform.Key.KeyP
    | Silk.NET.Input.Key.Q -> Fenix.Platform.Key.KeyQ
    | Silk.NET.Input.Key.R -> Fenix.Platform.Key.KeyR
    | Silk.NET.Input.Key.S -> Fenix.Platform.Key.KeyS
    | Silk.NET.Input.Key.T -> Fenix.Platform.Key.KeyT
    | Silk.NET.Input.Key.U -> Fenix.Platform.Key.KeyU
    | Silk.NET.Input.Key.V -> Fenix.Platform.Key.KeyV
    | Silk.NET.Input.Key.W -> Fenix.Platform.Key.KeyW
    | Silk.NET.Input.Key.X -> Fenix.Platform.Key.KeyX
    | Silk.NET.Input.Key.Y -> Fenix.Platform.Key.KeyY
    | Silk.NET.Input.Key.Z -> Fenix.Platform.Key.KeyZ
    | Silk.NET.Input.Key.Number0 -> Fenix.Platform.Key.Digit0
    | Silk.NET.Input.Key.Number1 -> Fenix.Platform.Key.Digit1
    | Silk.NET.Input.Key.Number2 -> Fenix.Platform.Key.Digit2
    | Silk.NET.Input.Key.Number3 -> Fenix.Platform.Key.Digit3
    | Silk.NET.Input.Key.Number4 -> Fenix.Platform.Key.Digit4
    | Silk.NET.Input.Key.Number5 -> Fenix.Platform.Key.Digit5
    | Silk.NET.Input.Key.Number6 -> Fenix.Platform.Key.Digit6
    | Silk.NET.Input.Key.Number7 -> Fenix.Platform.Key.Digit7
    | Silk.NET.Input.Key.Number8 -> Fenix.Platform.Key.Digit8
    | Silk.NET.Input.Key.Number9 -> Fenix.Platform.Key.Digit9
    | Silk.NET.Input.Key.Escape -> Fenix.Platform.Key.Escape
    | Silk.NET.Input.Key.Enter -> Fenix.Platform.Key.Enter
    | Silk.NET.Input.Key.Backspace -> Fenix.Platform.Key.Backspace
    | Silk.NET.Input.Key.Tab -> Fenix.Platform.Key.Tab
    | Silk.NET.Input.Key.Space -> Fenix.Platform.Key.Space
    | Silk.NET.Input.Key.Up -> Fenix.Platform.Key.ArrowUp
    | Silk.NET.Input.Key.Down -> Fenix.Platform.Key.ArrowDown
    | Silk.NET.Input.Key.Left -> Fenix.Platform.Key.ArrowLeft
    | Silk.NET.Input.Key.Right -> Fenix.Platform.Key.ArrowRight
    | Silk.NET.Input.Key.F1 -> Fenix.Platform.Key.F1
    | Silk.NET.Input.Key.F2 -> Fenix.Platform.Key.F2
    | Silk.NET.Input.Key.F3 -> Fenix.Platform.Key.F3
    | Silk.NET.Input.Key.F4 -> Fenix.Platform.Key.F4
    | Silk.NET.Input.Key.F5 -> Fenix.Platform.Key.F5
    | Silk.NET.Input.Key.F6 -> Fenix.Platform.Key.F6
    | Silk.NET.Input.Key.F7 -> Fenix.Platform.Key.F7
    | Silk.NET.Input.Key.F8 -> Fenix.Platform.Key.F8
    | Silk.NET.Input.Key.F9 -> Fenix.Platform.Key.F9
    | Silk.NET.Input.Key.F10 -> Fenix.Platform.Key.F10
    | Silk.NET.Input.Key.F11 -> Fenix.Platform.Key.F11
    | Silk.NET.Input.Key.F12 -> Fenix.Platform.Key.F12
    | other -> Fenix.Platform.Key.Unknown(int other)

let mapMouseButton (button: Silk.NET.Input.MouseButton) : Fenix.Platform.MouseButton =
    match button with
    | Silk.NET.Input.MouseButton.Left -> Fenix.Platform.MouseButton.Left
    | Silk.NET.Input.MouseButton.Right -> Fenix.Platform.MouseButton.Right
    | Silk.NET.Input.MouseButton.Middle -> Fenix.Platform.MouseButton.Middle
    | _ -> Fenix.Platform.MouseButton.Left

let currentModifiers (keyboard: IKeyboard) : Fenix.Platform.KeyModifiers =
    { Fenix.Platform.KeyModifiers.Ctrl = keyboard.IsKeyPressed(Silk.NET.Input.Key.ControlLeft) || keyboard.IsKeyPressed(Silk.NET.Input.Key.ControlRight)
      Shift = keyboard.IsKeyPressed(Silk.NET.Input.Key.ShiftLeft) || keyboard.IsKeyPressed(Silk.NET.Input.Key.ShiftRight)
      Alt = keyboard.IsKeyPressed(Silk.NET.Input.Key.AltLeft) || keyboard.IsKeyPressed(Silk.NET.Input.Key.AltRight)
      Meta = keyboard.IsKeyPressed(Silk.NET.Input.Key.SuperLeft) || keyboard.IsKeyPressed(Silk.NET.Input.Key.SuperRight) }
