namespace Fenix.Platform

open System
open Fenix.Core

/// One line of the menu a tray icon opens.
type TrayEntry =
    | TrayCommand of label: string
    | TraySeparator

type TrayContent =
    { Tooltip: string
      Entries: TrayEntry list }

type TrayEvent =
    /// The icon itself was activated, usually by a left click.
    | TrayActivated
    /// The command at this position of `Entries` was chosen; separators count.
    | TrayCommandChosen of index: int

/// An icon in the system's notification area. Disposing it removes it.
type ITrayIcon =
    inherit IDisposable
    abstract member Update: TrayContent -> unit
    /// Raised on the thread of the application host.
    abstract member Events: IObservable<TrayEvent>

/// Implemented by an application host whose system has a notification area.
type ITrayHost =
    /// None when the system refuses the icon, such as a Linux desktop without a tray.
    abstract member CreateTray: icon: ImageData option * content: TrayContent -> ITrayIcon option
