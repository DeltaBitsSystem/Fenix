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

let rec private containsTooltip (text: string) (element: Element) =
    element.Extra.TryFind ElementKeys.Tooltip = Some(box text)
    || element.Children |> List.exists (containsTooltip text)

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
                  (containsText "Hablale al agente" (IdeView.view hidden ignore))
                  "The hidden chat is omitted from the view"

              Expect.isTrue
                  (containsTooltip "Mostrar agente  Ctrl+Shift+A" (IdeView.view hidden ignore))
                  "The hidden chat has a visible restore button"

              Expect.isTrue
                  (containsText "Hablale al agente" (IdeView.view shown ignore))
                  "The shown chat is in the view"

              for panel in [ ExplorerPanel; ChangesPanel; PackagesPanel; SettingsPanel; TasksPanel ] do
                  let selected, _ = Ide.update (SelectStudioPanel panel) shown
                  Expect.isTrue selected.AgentVisible (sprintf "%A keeps the chat open" panel)

                  Expect.isTrue
                      (containsText "Hablale al agente" (IdeView.view selected ignore))
                      (sprintf "%A only replaces the left panel" panel)
          }

          test "shell editing keys are not reserved" {
              Expect.isFalse (TerminalShortcuts.isReserved (event KeyJ true false)) "Ctrl+J reaches the shell"
              Expect.isFalse (TerminalShortcuts.isReserved (event KeyP true false)) "Ctrl+P reaches the shell"
              Expect.isFalse (TerminalShortcuts.isReserved (event KeyF true false)) "Ctrl+F reaches the shell"
              Expect.isFalse (TerminalShortcuts.isReserved (event KeyZ true false)) "Ctrl+Z reaches the shell"
              Expect.isFalse (TerminalShortcuts.isReserved (event KeyC true false)) "Ctrl+C reaches the terminal"
              Expect.isFalse (TerminalShortcuts.isReserved (event KeyV true false)) "Ctrl+V reaches the terminal"
          } ]
