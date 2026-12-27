namespace Fenix.Platform

open System
open System.Threading
open Fenix.Core

type PixelSize = { Width: int; Height: int }

type WindowMetrics =
    { LogicalSize: Size
      PixelSize: PixelSize
      ScaleFactor: float32
      SafeArea: Edges }

type ApplicationEvent =
    | Started
    | Activated
    | Deactivated
    | Suspended
    | Resumed
    | LowMemory
    | ShuttingDown
    | Shutdown

type SurfaceState =
    | SurfaceAvailable
    | SurfaceUnavailable

type CloseRequest = { Cancel: unit -> unit }

type WindowEvent =
    | MetricsChanged of WindowMetrics
    | FocusChanged of bool
    | VisibilityChanged of bool
    | CloseRequested of request: CloseRequest
    | SurfaceChanged of SurfaceState
    /// A file dropped on the window, as a full path. Several files arrive one by one.
    | FileDropped of path: string

type PointerKind =
    | Mouse
    | Touch
    | Pen
    | UnknownPointer of int

type PointerButton =
    | Primary
    | Secondary
    | Auxiliary
    | UnknownButton of int

type PointerEvent =
    { Id: int64
      Kind: PointerKind
      Position: Point
      ChangedButton: PointerButton option
      Buttons: Set<PointerButton>
      Pressure: float32 option
      WheelDelta: Point
      Modifiers: KeyModifiers
      Timestamp: int64 }

type KeyEvent =
    { Key: Key
      NativeCode: int
      IsRepeat: bool
      Modifiers: KeyModifiers
      Timestamp: int64 }

type TextComposition =
    { Text: string
      SelectionStart: int
      SelectionLength: int
      ReplacementStart: int
      ReplacementLength: int }

type InputEvent =
    | Pointer of PointerEvent
    | Key of KeyEvent
    | TextCommitted of string
    | CompositionChanged of TextComposition
    | CompositionEnded

/// Implemented by a 3D scene that wants unhandled UI pointer, wheel or key events.
type ISceneInput =
    abstract member HandleInput: InputEvent -> bool

type ITextInputService =
    abstract member Start: string -> unit
    abstract member Update: TextComposition -> unit

    /// Where the caret is in the window, so that what the input method shows opens beside it.
    abstract member Place: Rect -> unit
    abstract member Stop: unit -> unit

type Cursor =
    | Default
    | Text
    | Hand
    | ResizeHorizontal
    | ResizeVertical
    | ResizeNorthWestSouthEast
    | ResizeNorthEastSouthWest
    | Hidden

type ICursorService =
    abstract member SetCursor: Cursor -> unit

type IDispatcher =
    abstract member CheckAccess: unit -> bool
    abstract member Post: (unit -> unit) -> unit

type IFrameScheduler =
    abstract member FrameRequested: IObservable<int64 * TimeSpan>
    abstract member RequestFrame: unit -> unit
    abstract member Run: unit -> unit
    abstract member Stop: unit -> unit

and IWindow =
    inherit IDisposable
    abstract member Id: string
    abstract member Title: string with get, set
    abstract member Metrics: WindowMetrics
    abstract member ApplicationEvents: IObservable<ApplicationEvent>
    abstract member WindowEvents: IObservable<WindowEvent>
    abstract member InputEvents: IObservable<InputEvent>
    abstract member Clipboard: IClipboard
    abstract member FileDialogs: IFileDialogs
    abstract member Cursor: ICursorService
    abstract member TextInput: ITextInputService
    abstract member Dispatcher: IDispatcher
    abstract member Scheduler: IFrameScheduler
    abstract member Show: unit -> unit
    abstract member Hide: unit -> unit
    abstract member RequestFrame: unit -> unit
    /// Asks for a new logical size; the platform answers with MetricsChanged. A platform
    /// that cannot resize (a phone) ignores it.
    abstract member Resize: Size -> unit
    /// Enters or leaves borderless fullscreen; ignored where windows are always fullscreen.
    abstract member SetFullscreen: bool -> unit
    /// The picture the system shows for the window, as straight RGBA8 rows from the top. Ignored where the system takes
    /// it from the installed application instead.
    abstract member SetIcon: width: int * height: int * rgba: byte[] -> unit
    abstract member Close: unit -> unit

and IApplicationHost =
    inherit IDisposable
    abstract member Dispatcher: IDispatcher
    abstract member Windows: IWindow list
    abstract member CreateWindow: string * Size -> IWindow
    abstract member Run: unit -> unit
    abstract member Shutdown: unit -> unit
