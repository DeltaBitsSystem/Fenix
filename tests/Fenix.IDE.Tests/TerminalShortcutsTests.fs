module Fenix.IDE.Tests.TerminalShortcutsTests

open Expecto
open Fenix.Platform
open Fenix.Dsl
open Fenix.IDE

let private event key ctrl shift =
    { Key = key
      NativeCode = 0
      IsRepeat = false
      Modifiers =
        { Ctrl = ctrl
          Shift = shift
          Alt = false
          Meta = false }
      Timestamp = 0L }

let rec private containsText (text: string) (element: Element) =
    element.Text = Some text || element.Children |> List.exists (containsText text)

let tests =
    testList
        "Terminal shortcuts"
        [ test "save, run, palette and panel shortcuts are reserved" {
              Expect.isTrue (TerminalShortcuts.isReserved (event F5 false false)) "F5 runs"
              Expect.isTrue (TerminalShortcuts.isReserved (event KeyS true false)) "Ctrl+S saves"
              Expect.isTrue (TerminalShortcuts.isReserved (event KeyP true true)) "Ctrl+Shift+P opens the palette"
              Expect.isTrue (TerminalShortcuts.isReserved (event (Unknown 53) true false)) "Ctrl+backtick toggles"
              Expect.isTrue (TerminalShortcuts.isReserved (event KeyB true true)) "Ctrl+Shift+B builds"
              Expect.isTrue (TerminalShortcuts.isReserved (event KeyA true true)) "Ctrl+Shift+A toggles the chat"
          }

          test "chat visibility toggles without touching the terminal" {
              let state, _ = Ide.init ()
              Expect.isTrue state.AgentVisible "The chat starts visible"

              let hidden, _ = Ide.update ToggleAgentPanel state
              Expect.isFalse hidden.AgentVisible "The chat can be hidden"

              let shown, _ = Ide.update ToggleAgentPanel hidden
              Expect.isTrue shown.AgentVisible "The chat can be shown again"

              Expect.isFalse
                  (containsText "AGENTE" (IdeView.view hidden ignore))
                  "The hidden chat is omitted from the view"

              Expect.isTrue
                  (containsText "Mostrar chat" (IdeView.view hidden ignore))
                  "The hidden chat has a visible restore button"

              Expect.isTrue (containsText "AGENTE" (IdeView.view shown ignore)) "The shown chat is in the view"

              let restored, _ = Ide.update (SelectStudioPanel TasksPanel) hidden
              Expect.isTrue restored.AgentVisible "Selecting the agent panel restores the chat"
          }

          test "shell editing keys are not reserved" {
              Expect.isFalse (TerminalShortcuts.isReserved (event KeyJ true false)) "Ctrl+J reaches the shell"
              Expect.isFalse (TerminalShortcuts.isReserved (event KeyP true false)) "Ctrl+P reaches the shell"
              Expect.isFalse (TerminalShortcuts.isReserved (event KeyF true false)) "Ctrl+F reaches the shell"
              Expect.isFalse (TerminalShortcuts.isReserved (event KeyZ true false)) "Ctrl+Z reaches the shell"
              Expect.isFalse (TerminalShortcuts.isReserved (event KeyC true false)) "Ctrl+C reaches the terminal"
              Expect.isFalse (TerminalShortcuts.isReserved (event KeyV true false)) "Ctrl+V reaches the terminal"
          } ]
