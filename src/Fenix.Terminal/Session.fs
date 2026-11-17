namespace Fenix.Terminal

type TerminalEmulator = { Screen: Screen; Parser: Parser }

module TerminalEmulator =

    let create (size: TerminalSize) (scrollbackLines: int) =
        { Screen = Screen.create size scrollbackLines
          Parser = Parser.create () }

    let feed (bytes: byte[]) (emulator: TerminalEmulator) =
        Parser.feed emulator.Screen emulator.Parser bytes

    let flush (emulator: TerminalEmulator) =
        Parser.flush emulator.Screen emulator.Parser

    let resize (size: TerminalSize) (emulator: TerminalEmulator) = Screen.resize size emulator.Screen

    let snapshot (emulator: TerminalEmulator) = Screen.snapshot emulator.Screen

    let snapshotAt (scrollOffset: int) (emulator: TerminalEmulator) =
        Screen.snapshotAt scrollOffset emulator.Screen

    let setSelection (selection: TerminalSelection option) (emulator: TerminalEmulator) =
        Screen.setSelection selection emulator.Screen

    let copySelection (emulator: TerminalEmulator) = Screen.copySelection emulator.Screen

    let takeResponses (emulator: TerminalEmulator) = Parser.takeResponses emulator.Parser
