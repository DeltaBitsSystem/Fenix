namespace Fenix.Terminal

open System

type TerminalSize = { Columns: int; Rows: int }

[<Struct>]
type TerminalColor =
    | Default
    | Indexed of index: int
    | Rgb of red: byte * green: byte * blue: byte

[<Struct>]
type TerminalCell =
    { Text: string
      Width: byte
      Foreground: TerminalColor
      Background: TerminalColor
      Flags: byte }

type TerminalLine =
    { Id: int64
      Cells: TerminalCell[]
      Wrapped: bool }

[<Struct>]
type TerminalCursor =
    { Column: int; Row: int; Visible: bool }

type TerminalModes =
    { AutoWrap: bool
      Origin: bool
      Insert: bool
      LineFeedNewLine: bool
      CursorVisible: bool
      AlternateScreen: bool
      BracketedPaste: bool
      ApplicationCursorKeys: bool }

[<Struct>]
type TerminalPosition = { LineId: int64; Column: int }

type TerminalSelection =
    { Start: TerminalPosition
      End: TerminalPosition }

type TerminalSnapshot =
    { Revision: int64
      Size: TerminalSize
      Lines: TerminalLine[]
      Cursor: TerminalCursor
      Modes: TerminalModes
      Selection: TerminalSelection option
      Title: string option
      WorkingDirectory: string option
      ScrollbackCount: int }

type TerminalLaunch =
    { Program: string
      Arguments: string list
      WorkingDirectory: string
      Environment: Map<string, string>
      Size: TerminalSize }

type TerminalExit = { ExitCode: int; Signal: int option }

type TerminalError =
    | HelperNotFound of path: string
    | LaunchFailed of message: string
    | ProtocolFailed of message: string
    | UnsupportedPlatform of message: string

type TerminalEvent =
    | Output of bytes: byte[]
    | Exited of exit: TerminalExit
    | Failed of error: TerminalError

type ITerminalSession =
    inherit IDisposable
    abstract member Id: string
    abstract member ProcessId: int option
    abstract member Events: IObservable<TerminalEvent>
    abstract member Write: payload: byte[] -> unit
    abstract member Resize: size: TerminalSize -> unit
    abstract member Terminate: unit -> unit

type ITerminalHost =
    abstract member IsAvailable: bool
    abstract member Start: TerminalLaunch -> Result<ITerminalSession, TerminalError>

module TerminalFlags =

    [<Literal>]
    let Bold = 1uy

    [<Literal>]
    let Dim = 2uy

    [<Literal>]
    let Italic = 4uy

    [<Literal>]
    let Underline = 8uy

    [<Literal>]
    let Inverse = 16uy

    [<Literal>]
    let Hidden = 32uy

    [<Literal>]
    let Strikethrough = 64uy

    [<Literal>]
    let Blink = 128uy

module TerminalLimits =

    [<Literal>]
    let DefaultScrollbackLines = 5000

    [<Literal>]
    let MaxScrollbackLines = 50000

    [<Literal>]
    let MaxOscBytes = 4096

    [<Literal>]
    let MaxDcsBytes = 65536

    [<Literal>]
    let MaxCsiBytes = 256

    [<Literal>]
    let MaxPasteBytes = 8388608
