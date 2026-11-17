namespace Fenix.IDE

open Fenix.Platform

module TerminalShortcuts =
    let isReservedKey (key: Key) (modifiers: KeyModifiers) =
        let modifiers =
            { modifiers with
                Ctrl = modifiers.Ctrl || modifiers.Meta }

        match key with
        | F5 -> true
        | KeyS when modifiers.Ctrl -> true
        | KeyP when modifiers.Ctrl && modifiers.Shift -> true
        | KeyB when modifiers.Ctrl && modifiers.Shift -> true
        | KeyE when modifiers.Ctrl && modifiers.Shift -> true
        | KeyG when modifiers.Ctrl && modifiers.Shift -> true
        | KeyT when modifiers.Ctrl && modifiers.Shift -> true
        | KeyA when modifiers.Ctrl && modifiers.Shift -> true
        | Unknown 53 when modifiers.Ctrl -> true
        | _ -> false

    let isReserved (event: KeyEvent) = isReservedKey event.Key event.Modifiers
