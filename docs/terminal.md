# Embedded terminal

> Status: implemented base, 2026-11-17. Linux is validated end to end; Windows
> and macOS are compile-verified but still need runtime smoke runs.
> Scope: a cross-platform terminal component inside Studio that runs a real
> shell in the active project, with multiple sessions, scrollback, selection and
> theming. It is a bottom-panel component, not a separate window.
> This document is the implementation contract for the first terminal slice.
> Decisions: [ADR-0021](../roadmap/decisions/architecture-decisions.md#adr-0021--f-is-the-product-surface-internal-complements-are-allowed)
> (F# product surface) and
> [ADR-0022](../roadmap/decisions/architecture-decisions.md#adr-0022--the-embedded-terminal-is-a-vt-emulator-over-a-native-pty)
> (terminal architecture). Related: P4 Studio, [platforms](platforms.md),
> [dependency policy](dependency-policy.md).

## 1. Summary

Fenix gets a terminal as a bottom-panel surface. It is a real terminal, not a
log viewer:

- Linux and macOS use a POSIX pseudo-terminal; Windows uses ConPTY.
- A small Zig helper (`fenix-pty`) owns the OS-specific PTY code. It is built
  with [Vezel Zig SDK](https://docs.vezel.dev/zig-sdk), ships with Fenix and is
  invisible to the user.
- The VT parser, screen buffer, scrollback, key encoding, rendering and Studio
  integration are F#.
- The terminal is human-first. The agent cannot type into it in the first
  version; build, test and inspection stay behind the existing typed tools.
- Multiple sessions live in one bottom panel tab. Sessions are ephemeral: they
  are not restored after Fenix restarts.
- Desktop only. Mobile heads have no shell and are out of scope.

The product remains an F# product. The helper is a bounded OS boundary, not a
second application platform. ADR-0021 records the rule: F# is the default and
the only user-facing language; a non-F# complement is allowed only when it is
necessary, hidden, shipped with Fenix and kept behind an F# contract. The Zig
toolchain is a build-time detail; users install only Fenix.

## 2. Why this shape

### 2.1 A pipe is not a terminal

The existing `ProcessRunner` redirects `stdout` and `stderr`. That is the right
tool for build and run logs, and it stays that way. It is not a terminal:

| Need | Redirected process | Real PTY |
|---|---|---|
| Programs detect a terminal (`isatty`) | no | yes |
| Color and cursor control | partial, often disabled | yes |
| Line editing, history and completion | no | yes |
| Ctrl+C, Ctrl+Z, Ctrl+\ and job control | no | yes |
| `vim`, `htop`, `less`, `ssh`, test runners with a TTY | fail or degrade | work |
| Resize propagates to the program (`SIGWINCH`) | no | yes |
| Alternate screen and scroll regions | no | yes |

A terminal also must not fake a TTY with pipes. Programs inspect the terminal
and change behavior; a fake is worse than an honest failure.

### 2.2 Options rejected

| Option | Why it is not the choice |
|---|---|
| Redirected process (`ProcessRunner`) | No TTY, no line discipline, no interactive programs. Keep it for build/run. |
| WebView plus xterm.js | Adds a browser runtime and JavaScript to the product surface, duplicates input and IME handling, and breaks the F#-only user experience. |
| A native terminal widget per OS | Breaks the single canvas, theming and input model; three UIs and three bug sets. |
| A full terminal emulator package | Large dependency, hard to theme, hard to verify, and its API becomes a second platform. |
| Vezel Cathode | It is a toolkit for applications that run inside a terminal; it does not provide an embedded emulator or a PTY. |
| An external terminal window | Not inside Fenix; breaks the integrated workflow the terminal exists for. |

The chosen shape is a PTY behind a stable contract and a VT emulator that
paints through the existing `ICanvas`. That is the smallest design that is
honest about what a terminal is.

## 3. User experience

### 3.1 Placement

The terminal is a fourth tab in the existing bottom panel, next to Output,
Errores and Buscar:

```
+--------------------------------------------------------------+
| Output | Errores | Buscar | Terminal |                 Ocultar |
+--------------------------------------------------------------+
| bash  ~/Projects/App  x | +                         salida 0 |
|                                                              |
| user@host:~/Projects/App$ dotnet run                          |
| ...                                                          |
|                                                              |
+--------------------------------------------------------------+
```

- The panel header keeps the existing tabs and adds `Terminal`.
- Inside the terminal content, a slim session bar shows one tab per session:
  title, status dot, close button and a `+` button.
- The active session fills the rest of the panel. The panel splitter keeps
  working; resizing it resizes the terminal grid.
- `Terminal` opens the panel if it is hidden. If no session exists, it creates
  one. The first session starts in the active project root.
- The agent chat is a separate right panel. Collapsing it with the toolbar
  button or Ctrl+Shift+A does not hide or stop the terminal.
- Hiding the panel does not stop a session. Closing the window or quitting
  Fenix terminates every session.
- A session may be started from the command palette or a shortcut; the tab is
  the visible surface, not a separate mode.

### 3.2 Session lifecycle

| State | What the user sees | What is possible |
|---|---|---|
| Starting | A dim "Iniciando shell..." line until the helper reports ready | Close |
| Running | The shell screen, cursor, scrollback | Type, paste, resize, close |
| Exited | The final screen plus the exit code; `Reiniciar` | Read, copy, restart, close |
| Failed | A clear error, the attempted program and cwd, `Reintentar` | Close, retry |
| Unsupported | "El terminal no esta disponible en esta plataforma" with the reason | Close |

Exit is not an error. A shell that exits with `exit` keeps its tab so the user
can read the last output. The tab title shows `salida N`; a crash of the helper
shows a failure state. Fenix itself must remain usable when the terminal fails.

### 3.3 Keyboard

Terminal input is raw: almost every key goes to the shell. Only a small,
documented set of Studio shortcuts is reserved. The exact set is refined by
dogfooding, but the first version is:

| Action | Linux | Windows | macOS |
|---|---|---|---|
| Toggle terminal panel | Ctrl+&#96; | Ctrl+&#96; | Ctrl+&#96; |
| New terminal | Ctrl+Shift+&#96; | Ctrl+Shift+&#96; | Ctrl+Shift+&#96; |
| Next / previous session | `Ctrl+Tab` / `Ctrl+Shift+Tab` | same | same |
| Leave terminal focus | `F6` / `Shift+F6` | same | same |
| Copy selection | `Ctrl+Shift+C` | `Ctrl+C` with selection, or `Ctrl+Shift+C` | `Cmd+C` |
| Paste | `Ctrl+Shift+V` | `Ctrl+V`, `Ctrl+Shift+V` | `Cmd+V` |
| Interrupt | `Ctrl+C` | `Ctrl+C` without selection | `Ctrl+C` |
| Search terminal (T5) | `Ctrl+Shift+F` | `Ctrl+Shift+F` | `Ctrl+Shift+F` |
| Save | `Ctrl+S` | `Ctrl+S` | `Cmd+S` |
| Command palette | `Ctrl+Shift+P` | `Ctrl+Shift+P` | `Cmd+Shift+P` |
| Run / stop project | `F5` / `Shift+F5` | same | same |
| Scroll | wheel, `Shift+PageUp/PageDown` | same | same |
| Scroll to top / bottom | `Ctrl+Home` / `Ctrl+End` | same | `Cmd+Home` / `Cmd+End` |

Notes:

- `Ctrl+C` always sends `ETX` on Linux and macOS. On Windows, a non-empty
  selection turns `Ctrl+C` into copy, matching Windows Terminal; with no
  selection it interrupts. `Ctrl+Shift+C` copies everywhere.
- `Ctrl+V` is paste on Windows. On Linux and macOS it is sent to the shell;
  paste is `Ctrl+Shift+V` or `Cmd+V`.
- `Ctrl+S` is reserved for save. This consumes the traditional XOFF key; users
  can still send XOFF from a program that needs it, and `Ctrl+Q` remains XON.
- `Ctrl+J` is not reserved: it sends a newline to the shell. While the terminal
  has focus, the current `Ctrl+J` panel shortcut is suppressed; the panel is
  toggled with Ctrl+&#96; instead. Outside the terminal, `Ctrl+J` keeps its
  current behavior.
- `Tab` goes to the shell for completion. `Ctrl+Tab` switches terminal
  sessions. `F6`/`Shift+F6` moves focus out of the terminal to the next or
  previous Studio surface, so a keyboard user is never trapped.
- `Alt` sends an ESC prefix (MetaSendsEscape) by default, so `Alt+B`/`Alt+F`
  work in shells. `Cmd` on macOS is reserved for Studio and terminal shortcuts;
  it is never sent to the shell.
- Function keys, arrows, Home/End, Insert/Delete/PageUp/PageDown, Backspace and
  Escape follow the classic xterm encoding. Application cursor mode (`DECCKM`)
  switches arrows and Home/End to SS3.
- The terminal uses the platform IME. Committed text is sent as UTF-8; a
  composition preview is not painted in the terminal in the first version.

### 3.4 Selection, copy and scrollback

- Click focuses the terminal. Drag selects a linear range by character cell.
  Double-click selects a word; triple-click selects a line; Shift-click extends
  the selection.
- Selection is anchored to absolute scrollback line ids, so new output does not
  move it.
- Copy trims trailing blank cells on each line and joins soft-wrapped lines
  without a newline. Hard line breaks become `\n`.
- Copy is explicit by default; copy-on-select is a setting for later.
- The wheel scrolls three lines per notch. `Shift+PageUp/PageDown` scrolls a
  viewport. New output auto-follows only while the view is at the bottom; when
  the user is scrolled up, the position holds and a small "nuevas lineas"
  indicator appears.
- Scrollback is 5,000 lines by default (configurable 1,000 to 50,000) with a
  per-session memory cap. The alternate screen has no scrollback.
- A custom scrollbar is drawn at the right edge of the terminal. It is part of
  the terminal view, not a child widget, so the grid math stays exact. The
  thumb is draggable; pointer capture keeps the drag stable.
- Middle-click paste is disabled by default. It is a security-sensitive
  convenience and can be added as a setting.

### 3.5 Theme and typography

The terminal has its own palette, not the editor syntax palette. ANSI colors
are semantic slots that a shell program chooses; mapping them to random theme
accents would lie about the program's intent.

`ThemeTerminal` contains:

- background and foreground;
- cursor and cursor text;
- selection background and selection text;
- the 16 ANSI colors (`Black` through `BrightWhite`);
- font family, font size, line height and padding.

`Themes.dark` and `Themes.light` provide readable defaults. A user accent does
not rewrite the ANSI palette; it only affects Studio chrome. The terminal
background is the terminal theme background, so a dark terminal stays dark in a
light Studio if the user chooses that.

The font is `theme.Typography.MonoFamily` (JetBrains Mono today), 13 px by
default, line height 1.3. Ligatures are disabled: cell widths must stay
predictable. Bold and italic use the renderer's font faces when available.
Underline and strikethrough are drawn as rules, not font decorations.

The cursor is a steady block by default. Blinking is optional and must not
schedule a frame when the terminal is not focused.

### 3.6 Empty, error and accessibility states

- No sessions: a single `Nueva terminal` button, no tutorial paragraph.
- Helper missing: the exact expected path and a short explanation; other IDE
  features keep working.
- Shell missing: show the attempted program and cwd; offer a settings entry to
  choose a shell.
- Accessibility: the terminal tab has an accessible name; the terminal element
  exposes a bounded read-only text value for the visible screen and the cursor
  line. A screen reader can read the visible output, but the terminal is not a
  full accessible text editor in v1. Native accessibility bridges remain a
  separate platform task.

### 3.7 Non-goals for the first terminal

- Sixel, iTerm2 inline images and other graphics protocols.
- OSC 52 clipboard writes.
- Automatic hyperlink opening.
- Shell integration injection (prompt marks, command status, cwd tracking via
  injected scripts). OSC 7 cwd parsing is supported when the shell sends it.
- Mouse reporting for full-screen programs. Selection uses the mouse; programs
  do not receive mouse events in v1. `Shift` will later override reporting for
  selection.
- Split panes inside a terminal tab.
- Persistent sessions across restarts.
- Remote session management or an SSH manager.
- Mobile support.
- Agent-driven shell commands.

These are not rejections forever; they are deliberately outside the first
slice so the core is correct.

## 4. Architecture

### 4.1 Projects and dependencies

| Project | Responsibility | References |
|---|---|---|
| `src/Fenix.Terminal` | VT parser, screen buffer, scrollback, colors, key encoding, `ITerminalHost`/`ITerminalSession` contracts | `Fenix.Core`, `Fenix.Platform` (input enums only) |
| `src/Fenix.Terminal.Pty` | F# client for the helper: launch, protocol frames, process lifecycle, helper locator | `Fenix.Core`, `Fenix.Terminal` |
| `native/Fenix.Pty` | Zig helper: one PTY/ConPTY per process, raw byte relay, resize and cleanup | Zig standard library, libc, Win32 |
| `src/Fenix.Controls/TerminalView.fs` | Paint a terminal snapshot through `RenderCallback`; selection and scrollbar geometry | `Fenix.Core`, `Fenix.Dsl`, `Fenix.Layout`, `Fenix.Render`, `Fenix.Platform`, `Fenix.Terminal` |
| `src/Fenix.IDE/TerminalRuntime.fs` | Session ownership, output pump, coalescing, snapshots, settings, cleanup | `Fenix.Terminal`, `Fenix.Terminal.Pty`, `Fenix.Controls` |
| `src/Fenix.IDE/View.fs` | Bottom-panel tab, session bar, focus and shortcuts | existing IDE projects |
| `tests/Fenix.Terminal.Tests` | Parser, screen, key encoding, selection, reflow, properties | `Fenix.Terminal` |
| `tests/Fenix.Platform.Tests` | PTY helper integration on the host OS | `Fenix.Terminal.Pty` |

Why not put the contract in `Fenix.Platform`:

- `Fenix.Platform` is the window, input and lifecycle abstraction. A PTY is a
  process and terminal service; Android and iOS heads have no shell and should
  not implement it.
- A separate contract keeps `Fenix.Platform.Sdl` focused on SDL and lets the
  IDE compose the terminal backend explicitly.
- `Fenix.Controls` depends on `Fenix.Terminal` for snapshot types, never on the
  backend. The backend is injected at the IDE boundary.
- Presentation remains untouched. `Render` gains only the small
  `KeyRouting.Raw`/`OnTextCommitted` extension described in section 8.3; the
  terminal paints through the existing canvas path.

The new dependency edge is:

```
Fenix.Core
  -> Fenix.Terminal
       -> Fenix.Terminal.Pty (backend client)
       -> Fenix.Controls (view)
            -> Fenix.IDE (runtime and Studio)
```

`Fenix.Terminal` references only `Fenix.Platform` for the `Key`/`KeyModifiers`
input enums; it does not reference `Fenix.Render`, `Fenix.Dsl` or
`Fenix.Controls`. `Fenix.Terminal.Pty` does not reference `Fenix.Render` or
`Fenix.Platform`. This preserves the layer rules.

### 4.2 Runtime data flow

```
keyboard / text / paste
        |
        v
TerminalKeyEncoder  ->  ITerminalSession.Write  ->  helper stdin
                                                        |
                                                        v
                                                    PTY / ConPTY
                                                        |
                                                        v
                                                      shell
                                                        |
                                                        v
helper stdout  ->  frame reader  ->  VtParser + Screen
                                        |
                                        v
                                  revision / dirty
                                        |
                                        v
                              TerminalUpdated (coalesced)
                                        |
                                        v
                              TerminalView snapshot
```

- One helper process per terminal session. It owns one PTY and one shell.
- One output-reading task per session on the thread pool. It never touches the
  UI.
- The parser applies output on the session's consumer task. It publishes a
  monotonically increasing revision when the visible screen or metadata
  changes.
- Notifications are coalesced: at most one `TerminalUpdated` is queued per UI
  turn. The UI requests one frame, not one frame per chunk.
- The model holds session metadata, not the screen. The screen is a stream, not
  a document; copying a grid into the immutable Elmish model on every chunk
  would be wasteful. `TerminalRuntime` owns the mutable buffer and exposes a
  snapshot by revision.
- A snapshot is an immutable array of visible rows plus cursor, modes, title
  and selection anchors. The view caches it by revision. Reading a snapshot
  takes a short lock; parsing a 64 KB chunk takes the same lock. This is
  measured in T1; if contention appears, the writer publishes a double-buffered
  snapshot instead.
- Writes are queued per session and bounded. A large paste is chunked. The UI
  thread never blocks on a full PTY.
- Resize is coalesced over about 50 ms. The emulator resizes immediately when
  the deferred resize runs, and the PTY is resized once. This avoids a storm of
  `SIGWINCH`/`ResizePseudoConsole` calls while the user drags a splitter.

### 4.3 Error model

- `Start` returns `Result<ITerminalSession, TerminalError>`. A missing helper,
  a missing shell and a protocol failure are explicit errors, not exceptions.
- After start, runtime failures arrive as events (`Failed`, `Exited`). The
  session stops producing output after a terminal event.
- `Write` and `Resize` do not throw on a broken pipe; the session records the
  failure and emits `Failed`. The runtime does not crash the IDE.
- Disposal is idempotent and always ends the shell. No zombie processes.

## 5. Contracts

These are design sketches, not final signatures.

```fsharp
namespace Fenix.Terminal

type TerminalSize = { Columns: int; Rows: int }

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
    inherit System.IDisposable
    abstract member Id: string
    abstract member ProcessId: int option
    abstract member Events: System.IObservable<TerminalEvent>
    abstract member Write: payload: byte[] -> unit
    abstract member Resize: size: TerminalSize -> unit
    abstract member Terminate: unit -> unit

type ITerminalHost =
    abstract member IsAvailable: bool
    abstract member Start: TerminalLaunch -> Result<ITerminalSession, TerminalError>
```

Contract rules:

- `Start` returns only after the helper reports `Ready`; `ProcessId` is then
  available. The shell may not have printed its prompt yet; that output arrives
  as `Output`.
- `Output` chunks preserve byte order and never interleave with another
  session. The parser owns UTF-8 decoding across chunk boundaries.
- `Write` and `Resize` are thread-safe. They may block briefly; the runtime
  writes from a dedicated writer queue so the UI never blocks on a large paste.
- `Terminate` is idempotent. It asks the helper to hang up, waits, then forces
  the process group/job. `Dispose` calls it and releases the helper process.
- Events complete after `Exited` or `Failed`; no event arrives after disposal.
- A session is single-use. Restart creates a new session with a new id.

### 5.1 Helper protocol

The helper and the F# client speak a small binary protocol over stdin/stdout.
Stderr is for helper diagnostics, never terminal output.

| Direction | Frame | Payload |
|---|---|---|
| Fenix -> helper | `Data` | Raw bytes for the PTY |
| Fenix -> helper | `Resize` | `columns: u16`, `rows: u16` |
| Fenix -> helper | `Terminate` | Empty |
| Helper -> Fenix | `Ready` | Protocol version, child pid, helper pid |
| Helper -> Fenix | `Data` | Raw PTY bytes |
| Helper -> Fenix | `Exit` | Exit code, signal |
| Helper -> Fenix | `Error` | UTF-8 message |

- Header: one byte type, four bytes little-endian payload length.
- Maximum frame length: 1 MiB. `Data` payloads are at most 64 KiB.
- The first helper frame must be `Ready` or `Error`; the client times out after
  five seconds.
- Protocol version 1 is the only accepted version in the first slice.
- A `Data` frame from the helper is not a line; it is an arbitrary byte chunk.
  Line splitting belongs to the emulator, not the transport.
- The client validates lengths and types; malformed input fails the session.

### 5.2 Helper location and packaging

The F# client locates the helper in this order:

1. `FENIX_PTY_PATH`, for development and tests.
2. `AppContext.BaseDirectory/runtimes/<rid>/native/fenix-pty[.exe]`.
3. `AppContext.BaseDirectory/fenix-pty[.exe]`.

The `<rid>` is normalized from `RuntimeInformation` (`linux-x64`,
`linux-arm64`, `osx-x64`, `osx-arm64`, `win-x64`, `win-arm64`). If the helper
is missing, the terminal reports `HelperNotFound` with the searched path; the
rest of Studio keeps working. There is no silent fallback to pipes.

## 6. PTY helper

### 6.1 Why Zig

The PTY boundary is the one place where the operating system is not friendly to
the .NET runtime:

- Calling `fork()` from a multi-threaded .NET process and then executing managed
  code is unsafe. `forkpty` has the same hazard.
- `posix_spawn` with `POSIX_SPAWN_SETSID` and opaque `posix_spawn_file_actions_t`
  structures works on some libc versions and not others; controlling-terminal
  setup differs between Linux and macOS.
- Windows ConPTY is a C API with handles, `STARTUPINFOEX` attributes and a job
  object. It can be P/Invoked, but the code is dense and easy to get wrong.

A small native process solves all three with one implementation. Zig is a good
fit: no runtime, small static binaries, explicit memory, direct POSIX and Win32
access, and cross-compilation. The [Vezel Zig SDK](https://docs.vezel.dev/zig-sdk)
turns the helper into an MSBuild project that `dotnet build` can drive and
NuGet can package for every RID. The user installs nothing extra.

This is a deliberate exception, not a new default. The terminal's parser,
screen, input, rendering and IDE behavior remain F#. If the Zig helper cannot
be packaged reliably, the same `ITerminalHost` contract can be implemented with
F# P/Invoke; the rest of the design does not change.

### 6.2 Build integration

- Add `Vezel.Zig.Sdk` to `global.json` under `msbuild-sdks` and pin the version.
  At the time of writing the package is `7.0.115`; T0 validates it with the
  .NET 10 SDK. The package is 0BSD and development-only. Record the pinned
  build-time SDK in `docs/ecosystem.md`; it is not a runtime package and does
  not enter `Directory.Packages.props`.
- Add `native/Fenix.Pty/Fenix.Pty.zigproj`:

```xml
<Project Sdk="Vezel.Zig.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <AssemblyName>fenix-pty</AssemblyName>
    <RuntimeIdentifiers>linux-x64;linux-arm64;osx-x64;osx-arm64;win-x64;win-arm64</RuntimeIdentifiers>
    <IsPackable>false</IsPackable>
    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
  </PropertyGroup>
</Project>
```

- `Fenix.Terminal.Pty.fsproj` gets a target that builds the helper for the
  current RID and copies `fenix-pty[.exe]` to
  `$(OutDir)runtimes/<rid>/native/`. The exact output path is fixed in T0; the
  SDK currently documents the project as standalone, not as a `ProjectReference`
  in a multi-project solution, so the target invokes MSBuild explicitly.
- For a normal developer build, only the host RID is built. CI and release
  builds enumerate all supported RIDs.
- NuGet packaging of the helper is the release path once T0 proves the build
  target. It lets `dotnet publish` place the helper in the same runtime asset
  layout as other native dependencies.
- The helper is first-party source. It has no network access and no third-party
  native code. It is covered by the repository license.

The T0 spike is the gate: if the Zig SDK cannot produce and copy a working
helper from a clean `dotnet build` on Linux, the design falls back to F# P/Invoke
before any UI work starts.

### 6.3 Unix behavior

The helper creates a pseudo-terminal and starts the shell as a session leader:

- `forkpty(3)` where available, otherwise `posix_openpt` + `grantpt` + `unlockpt`
  + `fork` + `setsid` + `ioctl(TIOCSCTTY)` + `dup2`.
- The child gets the slave as stdin/stdout/stderr and is the controlling
  terminal. This is what makes job control, Ctrl+C and `isatty` work.
- The helper reads the master and emits `Data` frames; it writes incoming
  `Data` frames to the master.
- The helper is one thread around `poll(2)` on stdin, the master and a
  `SIGCHLD` self-pipe. The master is non-blocking. Client input goes into a
  bounded 256 KiB queue that drains on `POLLOUT`, so a large paste never
  blocks output relay; stdin is only polled while the queue has room for a
  full frame, which is the backpressure towards the client.
- Each wakeup reads everything the master has (up to 64 KiB) into one `Data`
  frame, written with a single `write(2)` including its header.
- `SIGCHLD` ends the relay as soon as the shell exits; remaining output is
  drained until the master is closed or idle for 100 ms, so background
  processes holding the slave cannot keep the session alive.
- `Resize` uses `ioctl(TIOCSWINSZ)`. The kernel sends `SIGWINCH` to the
  foreground process group.
- The helper waits for the child and reports the exit status and signal.
- On terminate or stdin close, the helper sends `SIGHUP` to the child process
  group, waits briefly, then sends `SIGTERM` and `SIGKILL` if needed.
- The shell's pid is reported in `Ready`; the F# runtime can force-kill the
  process group if the helper itself becomes unresponsive.
- The helper ignores `SIGPIPE` and treats a closed stdout as termination.
  The child restores `SIGPIPE` and `SIGCHLD` to their defaults and clears the
  signal mask before `exec`, so pipelines such as `yes | head` behave as in
  any other terminal.
- `ioctl` request numbers come from `std.os.linux.T` on Linux (they differ per
  architecture) and from fixed values on macOS.

macOS uses the same code path. The helper is built for `osx-x64` and
`osx-arm64`. Distribution signing and notarization are packaging tasks, not
terminal logic.

### 6.4 Windows behavior

The helper uses ConPTY:

- `CreatePseudoConsole` with a pair of anonymous pipes.
- `CreateProcessW` with `EXTENDED_STARTUPINFO_PRESENT` and
  `PROC_THREAD_ATTRIBUTE_PSEUDOCONSOLE`.
- `ResizePseudoConsole` on `Resize`, `ClosePseudoConsole` on termination.
- `CreateJobObject` with `JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE`; assign the shell
  so closing Fenix cannot leave children behind.
- The helper reads the pseudoconsole output pipe and writes `Data`; input is
  written to the input pipe.
- Three threads, each blocking, with no polling: the main thread waits on the
  child process and a stop event; an output thread is the only writer of
  `Data` frames; an input thread reads client frames. `Ready`, `Error` and
  `Exit` are written by the main thread only before the output thread starts
  or after it has joined, so stdout needs no lock.
- The pseudoconsole handle and its input pipe sit behind an `SRWLOCK` with an
  open flag, so a resize or write that races with shutdown never touches a
  closed handle. State shared with the detached input thread lives in static
  storage.
- The child is created suspended, assigned to the job and then resumed, so no
  grandchild can escape the job. `STARTF_USESTDHANDLES` with invalid handles
  keeps the child from inheriting the helper's redirected stdio.
- A bare program name is resolved against `PATH` (adding `.exe` when there is
  no extension) and never against the working directory, which may be an
  untrusted project folder.
- Win32 declarations are local `extern` functions with plain integer types
  rather than `std.os.windows` bindings, which change between Zig releases.
- The child is created without a visible console window. The helper itself is a
  hidden console process launched by Fenix.
- `Ready` reports the child pid. `Exit` reports the process exit code.
- Windows 10 1809 or later is required. If `CreatePseudoConsole` is missing,
  the helper returns `UnsupportedPlatform` with the Windows version.

The shell is selected in this order: `pwsh.exe` on `PATH`, then
`powershell.exe`, then `%COMSPEC%` or `cmd.exe`. The helper passes `-NoLogo`
where the shell accepts it. It does not force `-NoProfile`; users expect their
profile.

### 6.5 Shell, working directory and environment

- Linux/macOS: use `$SHELL` when it is an absolute executable path; otherwise
  `/bin/bash` on Linux and `/bin/zsh` on macOS. No `-l` by default; the shell
  reads its normal interactive startup files because stdin is a TTY.
- Windows: `pwsh`, `powershell`, `cmd`, in that order.
- Working directory: the active project root. If no project is open, the user
  home directory. A terminal tab keeps its own cwd; `OSC 7` updates it when the
  shell reports it.
- Environment: inherit the Fenix process environment, then set
  `TERM=xterm-256color`, `COLORTERM=truecolor`, `TERM_PROGRAM=Fenix`,
  `TERM_PROGRAM_VERSION`, and `FENIX_TERMINAL=1`. Do not inject AI keys or
  other secrets that are not already in the environment.
- Shell and arguments are configurable. The setting is user-level, not
  project-level, because shells are machine-specific.
- A worktree is not the default cwd. A future explicit action can open a
  terminal in the active task worktree; it is not implicit.

### 6.6 Lifecycle and cleanup

- One helper per session. The helper owns exactly one shell.
- Closing a tab: send `Terminate`, close stdin, wait up to two seconds, then
  kill the helper. On Unix, also kill the shell process group; on Windows, the
  job object does it.
- Quitting Fenix: terminate every session in parallel, wait up to two seconds,
  then force. Quit must not hang on a shell that ignores `SIGHUP`.
- If Fenix crashes, the helper sees stdin close and kills the shell. If the
  helper crashes, the shell loses its master and exits; the F# runtime also
  force-kills the process group reported in `Ready`. The Windows job object
  enforces the same guarantee.
- No session process outlives Fenix.
- Log lifecycle events, never terminal output. Output can contain secrets.

## 7. Terminal emulation

### 7.1 Screen model

```fsharp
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

type TerminalScreen =
    { Size: TerminalSize
      Primary: TerminalLine[]
      Alternate: TerminalLine[] option
      Scrollback: TerminalLine[]
      Cursor: TerminalCursor
      SavedCursor: TerminalCursor option
      Modes: TerminalModes
      Title: string option
      WorkingDirectory: string option }
```

- A cell stores a grapheme string and a display width of 0, 1 or 2. Single
  ASCII characters should avoid per-cell string allocation in the
  implementation; the design keeps the model explicit first and optimizes after
  measurement.
- Colors are `Default`, indexed (0-255) or truecolor. Attributes are bold, dim,
  italic, underline, inverse, hidden, strikethrough and blink. Blink is parsed
  but not painted in v1.
- The primary and alternate screens share the cursor and modes but not
  scrollback. The alternate screen has no scrollback.
- Scrollback lines carry absolute, monotonically increasing ids. Selection,
  search and scroll positions use those ids, not array indexes.
- Tabs are every eight columns unless the program changes them.

### 7.2 Parser

The parser is incremental and byte-based:

- UTF-8 decoder that tolerates split sequences and invalid bytes (replacement
  character).
- Ground, escape, CSI, OSC, DCS, SOS/PM/APC states. Unknown sequences are
  consumed and ignored, not printed.
- CSI parsing with parameters, sub-parameters and intermediates; private
  markers (`?`, `>`, `!`) are preserved.
- OSC strings are terminated by BEL or ST; length-capped.
- DCS strings are consumed and discarded; only a small set of responses is
  implemented.

Supported in v1:

| Category | Sequences and behavior |
|---|---|
| Cursor | CUU/CUD/CUF/CUB, CNL/CPL, CHA, CUP/HVP, save/restore, origin mode |
| Erase | ED, EL, ECH; selective erase is not supported |
| Editing | IL, DL, ICH, DCH |
| Scroll | SU, SD, DECSTBM, reverse index, index, next line |
| Tabs | HTS, TBC, tab stops |
| Graphics | SGR 0-9, 21-29, 30-37, 39, 40-47, 49, 90-97, 100-107, 38/48/58 with 5;n and 2;r;g;b |
| Modes | DECAWM, DECOM, IRM, LNM, DECTCEM, alt screen 47/1047/1049, bracketed paste 2004, application cursor keys 1 |
| Reports | DA, DSR cursor position, terminal identity; no expensive queries |
| OSC | title 0/2, cwd 7, hyperlink 8 parsed and stored, palette changes ignored, clipboard 52 ignored |
| Control | BEL, BS, HT, LF, VT, FF, CR, SO/SI ignored |

Not in v1: mouse reporting, focus reporting, sixel, iTerm2 images, OSC 52
writes, kitty keyboard protocol, modifyOtherKeys, shell integration injection,
DCS passthrough, ZMODEM. They are consumed safely or reported as unsupported,
never printed as garbage.

### 7.3 Unicode and width

- Display width uses a wcwidth-style table: combining marks and zero-width
  scalars are 0; East Asian wide/fullwidth and emoji presentation are 2;
  everything else is 1.
- Combining marks attach to the previous cell. ZWJ emoji sequences are stored
  as a grapheme where the font supports them, but complex emoji rendering is
  not guaranteed in v1.
- Invalid UTF-8 becomes U+FFFD. NUL is ignored. C1 controls are treated as
  controls, not printable characters.
- A wide character at the last column wraps to the next line; the trailing cell
  is marked as a continuation. This keeps selection and copy correct.
- The renderer draws each grapheme at the cell origin with the theme font. The
  font determines whether a glyph is actually two cells wide; the cell grid
  remains authoritative.

### 7.4 Scrollback, reflow and selection

- Default 5,000 lines; maximum 50,000 or a memory cap, whichever is smaller.
  Old lines are evicted whole. The alternate screen never enters scrollback.
- Soft-wrapped lines carry `Wrapped = true`. On width change, the primary screen
  and scrollback reflow across those boundaries; hard-wrapped lines stay hard.
  The alternate screen is clamped, not reflowed.
- The cursor is mapped through reflow; if it cannot be placed, it stays at the
  nearest valid cell.
- Selection is a pair of absolute positions `{ LineId; Column }`. Copy extracts
  the visible text, trims trailing blanks, joins soft-wrapped lines, and uses
  `\n` for hard breaks.
- Search (T5) walks scrollback and highlights matches without changing the
  selection model.

### 7.5 Performance budgets

- Visible-grid paint: 80x24 at 60 fps, and a 200x50 grid without dropped frames
  on the development machine. Draw text in attribute runs, not per cell.
- Output: sustain a 10 MB/s burst without freezing the UI. Parser and screen
  updates run off the UI thread; notifications coalesce.
- Keystroke to PTY write: under 16 ms; the shell's own latency is outside the
  IDE.
- Memory: 5,000 lines at 200 columns should stay within a 64 MB per-session
  budget; the exact cell representation is measured in T1. Evict when over.
- No per-frame allocation of the full grid. The view caches the snapshot and
  only repaints when the revision changes.
- No PTY data is dropped. If the consumer cannot keep up, backpressure pauses
  reads and the child blocks; this is better than corrupting output.

## 8. Studio integration

### 8.1 State and messages

```fsharp
type TerminalSessionId = TerminalSessionId of int

type TerminalStatus =
    | TerminalStarting
    | TerminalRunning
    | TerminalExited of TerminalExit
    | TerminalFailed of string

type TerminalSessionInfo =
    { Id: TerminalSessionId
      Title: string
      Status: TerminalStatus
      ProcessId: int option
      Size: TerminalSize
      Revision: int64 }

type TerminalPanelState =
    { Sessions: TerminalSessionInfo list
      Active: TerminalSessionId option
      Focused: bool
      ScrollOffset: int
      Selection: TerminalSelection option
      PendingSize: TerminalSize option }
```

`IdeState` gains one `Terminal: TerminalPanelState` field. The screen buffer is
not in `IdeState`; `TerminalRuntime` owns it and the view resolves a snapshot by
session id and revision.

Messages:

| Message | Meaning |
|---|---|
| `TerminalNew` | Create a session in the project root and focus it |
| `TerminalClose` | Terminate and remove a session |
| `TerminalSelect` | Make a session active |
| `TerminalRestart` | Replace an exited/failed session in the same tab |
| `TerminalStarted` | Helper ready; status running |
| `TerminalUpdated` | Screen revision changed; request a frame |
| `TerminalExited` | Shell exited; keep the final screen |
| `TerminalFailed` | Helper or protocol failure |
| `TerminalGridChanged` | The view computed a new columns/rows pair |
| `TerminalResizeApplied` | Debounced resize is ready for the PTY |
| `TerminalScrolled` | Wheel or key changed the viewport |
| `TerminalSelectionChanged` | Mouse selection changed |
| `TerminalInput` | Encoded bytes for the active session |
| `TerminalPaste` | Clipboard text paste |
| `TerminalCopy` | Copy the current selection |
| `TerminalBell` | Visual bell indicator on the tab |
| `TerminalFocusChanged` | Terminal gained or lost keyboard focus |

`Ide.update` stays pure. `TerminalRuntime` is an injected service, like
`IdeRuntime`; `Cmd`s start, stop and resize sessions. Output never mutates the
model directly; it posts `TerminalUpdated` through the dispatcher.

### 8.2 View

- `BottomPanelTab` gains `TerminalTab`; the header gets a terminal icon, added
  to `StudioIcon` with the existing vector/PNG pattern.
- `bottomPanel` renders the session bar and `TerminalView.create`.
- `TerminalView.create` receives:
  - the theme;
  - an immutable `TerminalSnapshot`;
  - selection and scroll state;
  - focus state;
  - handlers for input, copy, paste, scroll, selection and grid change.
- The view uses `RenderCallback`: it paints the background, background runs,
  text runs, underline/strikethrough rules, selection rectangles, cursor and
  scrollbar. It does not build one Element per cell.
- The render callback measures the mono cell once per snapshot and computes
  `columns = floor(contentWidth / cellWidth)` and
  `rows = floor(contentHeight / lineHeight)`. When the grid changes, it calls
  the `onGridChanged` handler; the IDE posts the message through the dispatcher
  so no model update happens during paint.
- The view records its last layout rectangle from the render callback. Pointer
  coordinates are absolute, so selection and scrollbar drags need that rectangle
  to map a point to a cell or a scroll position.
- The terminal element uses `KeyRouting.Raw`, a stable key and an accessible
  name. Clicking it requests focus through the existing focus request
  mechanism.
- The session bar is a normal Element with buttons; it does not receive raw
  terminal keys.

### 8.3 Input routing changes

The current input layer intercepts several keys before a control sees them.
The terminal needs a small, explicit extension, not a fork of `Render`:

- Add `OnTextCommitted: (string -> unit) option` to `Element` and
  `onTextCommitted` to `Props`. `TextCommitted` routes to it when present, and
  falls back to `OnTextChanged` for existing controls. `syncTextInput` starts
  the IME for either handler.
- Add `KeyRouting` to `Element` with `Standard` and `Raw`. When the focused
  element is `Raw`:
  - do not treat `Ctrl+C/X/V` as global clipboard shortcuts;
  - do not use `Tab` for focus traversal;
  - do not activate `OnClick` on `Enter` or `Space`;
  - do not toggle the debug overlay on `F3`;
  - deliver the key to `OnKeyDown` and committed text to `OnTextCommitted`.
- The terminal's `OnKeyDown` skips a reserved-shortcut predicate supplied by
  the IDE. `StudioShortcuts.map` uses the same predicate, so a reserved key is
  handled once by the app and never sent to the shell. A non-reserved key is
  sent to the shell and returns `None` from `StudioShortcuts` while the
  terminal is focused.
- The reserved predicate is the table in section 3.3. It must be a pure
  function of `IdeState`, `Key` and `KeyModifiers`, and it must be tested.
- Clipboard handling stays in the terminal, not in `Render`: on Windows,
  `Ctrl+C` with a selection copies; otherwise the terminal sends `ETX`.
  `Ctrl+Shift+C/V` and `Cmd+C/V` work everywhere. `Render` does not intercept
  clipboard keys for a `Raw` element.
- The terminal reads and writes the clipboard through the platform `IClipboard`
  service owned by the IDE runtime, not through `Element.OnPaste`. Paste is
  platform- and selection-dependent, and the terminal must decide whether a key
  is paste or a control byte. `TerminalRuntime` receives the clipboard service
  at startup and handles the asynchronous read/write off the UI thread.
- `TextCommitted` includes IME results and composed characters. The terminal
  encodes the string as UTF-8 and writes it to the PTY.
- `Fenix.Platform.Key` stays unchanged. The terminal key encoder maps
  PageUp/PageDown and punctuation from the portable SDL scancodes carried by
  `Key.Unknown` (PageUp 75, PageDown 78, punctuation 45-56). Printable
  punctuation already arrives through `TextCommitted`; the scancodes are needed
  for Ctrl/Alt combinations and terminal scrolling.

This is the only change to the shared input path. It is generic enough for a
future code editor that wants raw keys, but it is introduced for the terminal.

### 8.4 Theme fields

Add `ThemeTerminal` to `Fenix.Dsl/Types.fs` and `Theme`:

```fsharp
type ThemeTerminal =
    { Background: Color
      Foreground: Color
      Cursor: Color
      CursorText: Color
      Selection: Color
      SelectionText: Color
      Black: Color
      Red: Color
      Green: Color
      Yellow: Color
      Blue: Color
      Magenta: Color
      Cyan: Color
      White: Color
      BrightBlack: Color
      BrightRed: Color
      BrightGreen: Color
      BrightYellow: Color
      BrightBlue: Color
      BrightMagenta: Color
      BrightCyan: Color
      BrightWhite: Color
      FontFamily: string
      FontSize: float32
      LineHeight: float32
      Padding: float32 }
```

- `Theme.Default` supplies the dark palette; `Themes.light` overrides it with a
  light palette.
- The user font size setting overrides the theme's terminal font size; the
  theme supplies the default.
- No terminal color is hard-coded in `TerminalView` or the IDE. A missing token
  is a compile error, not a fallback.
- The accent setting does not recolor ANSI slots.

### 8.5 Settings and persistence

`TerminalSettings` is user-level, stored under the local application data
directory, not in the project:

```fsharp
type TerminalSettings =
    { Shell: string option
      Arguments: string list
      FontSize: float32
      ScrollbackLines: int
      CursorStyle: TerminalCursorStyle
      CopyOnSelect: bool
      MiddleClickPaste: bool
      ConfirmMultilinePaste: bool }
```

Defaults: shell auto-detected, empty arguments, font size 13, 5,000 scrollback
lines, block cursor, copy-on-select off, middle-click paste off, multiline paste
confirmation on. `FENIX_SHELL` overrides the shell for development and tests.
Invalid values fall back to defaults and are logged; they never stop the IDE
from starting.

The existing `.fenix/studio.json` keeps the Studio layout (bottom panel
visibility and ratio). Terminal sessions and screen contents are not persisted.
After a restart the terminal tab is empty until the user creates a session.

### 8.6 Commands

The command registry gains only what a human or a future approved agent needs to
manage sessions:

- `terminal.new` with optional `cwd` and `shell`;
- `terminal.close` with a session id;
- `terminal.list` returning id, title, status and cwd.

There is no `terminal.send` in v1. An agent cannot type into a shell through the
command registry, and the agent tool allowlist does not include the terminal
session commands. A future `run_in_terminal` tool is a separate security
decision with an allowlist, visible command text and human approval; it is not
implied by this design.

## 9. Security and limits

- The terminal is not a sandbox. It runs with the user's identity, environment
  and filesystem access. This is expected and must be documented in the UI's
  help, not hidden.
- The agent cannot inject text. Build, test, format and inspection remain typed
  tools with their own limits.
- OSC 52 clipboard writes are ignored. OSC 8 hyperlinks are parsed and rendered
  with an underline but are not opened automatically; a future Ctrl+click must
  confirm the URL and allow only `http`, `https` and explicit `file` paths.
- OSC titles and cwd strings are sanitized: control characters removed, length
  capped, and never used outside the terminal tab.
- OSC, DCS and APC payloads are length-capped (4 KiB for OSC, 64 KiB for DCS).
  Oversized sequences are discarded, not buffered indefinitely.
- Output is never logged. Lifecycle events and errors are logged with session id
  and exit status only.
- Paste is capped (8 MiB) and chunked. Bracketed paste wraps the payload when
  the program enabled mode 2004. A multi-line paste asks for confirmation by
  default, because pasting into a shell can execute commands. The setting can
  turn the confirmation off.
- The helper validates the shell path and arguments. It does not build a shell
  command string from user input and never invokes a shell to parse another
  shell.
- The helper has no network access and no configuration files. It speaks one
  protocol on stdin/stdout.
- Process cleanup is part of the contract: process group on Unix, job object on
  Windows. A closed tab or a quit must not leave orphaned shells.
- macOS signing and Windows Defender behavior are packaging concerns. The
  helper is small, local and first-party; the release pipeline signs it with the
  rest of Fenix.

## 10. Testing and acceptance

### 10.1 Unit and property tests

`tests/Fenix.Terminal.Tests` (Expecto):

- Parser: C0 controls, CSI parameters and intermediates, SGR 16/256/truecolor,
  cursor movement, erase, insert/delete, scroll regions, tabs, save/restore,
  alt screen, bracketed paste, OSC title/cwd, DCS discard, malformed sequences.
- UTF-8 split at every byte boundary; invalid sequences; wide characters;
  combining marks; continuation cells.
- Screen: wrapping, wide characters at the edge, scrollback eviction, reflow,
  selection extraction, cursor mapping, alternate screen.
- Key encoding: Ctrl+letter, Alt prefix, arrows in normal/application mode,
  Home/End, function keys, PageUp/PageDown, paste, IME text.
- FsCheck: arbitrary byte streams never throw; cursor stays in bounds; line
  lengths equal columns; scrollback stays within the cap; parser progress is
  monotonic.

`tests/Fenix.Controls.Tests`:

- `TerminalView` with a fake canvas: background runs, text runs, color mapping,
  cursor, selection, scrollbar geometry, clipping.
- Focus and key routing: Tab reaches the terminal, Ctrl+Tab switches sessions,
  reserved shortcuts do not reach the shell.

`tests/Fenix.IDE.Tests`:

- Create, select and close sessions with a fake `ITerminalHost`.
- Output -> revision -> `TerminalUpdated`; coalescing.
- Resize debounce and PTY resize call.
- Exit keeps the final screen; failure shows an error; restart creates a new id.
- Project switch keeps sessions; quit disposes all sessions.
- Command JSON for `terminal.new`, `terminal.close`, `terminal.list`.

### 10.2 Platform integration tests

`tests/Fenix.Platform.Tests`:

- Linux/macOS: spawn `/bin/sh -c 'tty; stty size; printf "ok\n"'`; assert the
  output says a TTY and the requested size.
- Resize: run a shell with a `WINCH` trap, resize, assert the trap wrote the
  marker; `stty size` reflects the new size.
- Ctrl+C: start `sleep 100`, write `0x03`, assert it terminates and the shell
  returns to the prompt.
- Job control: start a background job, assert `jobs` sees it.
- Exit status: `exit 7` reports 7; a signal reports a signal.
- Cleanup: close the session while a child runs; assert the process group is
  gone and no zombie remains.
- Windows: `cmd /c echo ok`, PowerShell, ConPTY resize, Ctrl+C, exit code, job
  object cleanup. These require a Windows runner; until then they are recorded
  as manual validation, not claimed as green.
- macOS: the same Unix tests on a real Mac; signing is separate.

Native helper tests:

- The helper is the one exception to the Expecto rule. Its tests run through
  the Zig SDK (`dotnet test` on the `.zigproj`), which invokes Zig's test
  runner. They cover frame parsing, resize math and argv validation.
- `dotnet build` the `.zigproj` for all RIDs in CI.
- A protocol test launches the helper with a fake shell and checks `Ready`,
  `Data`, `Exit` and malformed-frame rejection.

### 10.3 Manual acceptance

1. Open Studio in a project, press Ctrl+&#96;, and get a shell at the project
   root.
2. `git status` shows colors and the prompt; `pwd` is the project root.
3. `dotnet run` starts the app; `Ctrl+C` stops it and returns to the prompt.
4. `vim` opens, arrows and insert mode work, `Esc` and `:q` work.
5. `htop` renders, the panel resizes, and the display redraws without
   corruption; `stty size` matches the grid.
6. Multiple sessions: create, switch, close, restart; exit codes are visible.
7. Copy a multi-line selection, paste it, and verify the shell receives it.
8. Scroll back through 1,000 lines; new output does not jump the view; the
   scrollbar reflects the position.
9. Unicode: accented text, CJK and an emoji render without breaking the grid.
10. Windows: PowerShell and `cmd` sessions, ConPTY resize, Ctrl+C, close.
11. macOS: zsh, Cmd+C/V, Option as Meta, resize.
12. Failure: rename the helper temporarily; the terminal reports a clear error
    and the rest of Studio keeps working.

### 10.4 Gates

The normal gates remain:

```bash
dotnet build Fenix.slnx -c Debug
dotnet run --project tests/Fenix.Terminal.Tests
dotnet run --project tests/Fenix.Controls.Tests
dotnet run --project tests/Fenix.IDE.Tests
dotnet run --project tests/Fenix.Platform.Tests
```

The helper build is part of `dotnet build` once T0 lands. T1 updates
`scripts/gates.sh`, the gate list in `ROADMAP.md` and the counts in
`roadmap/testing.md` so the new suite is not a local-only check. The PTY
integration tests skip with an explicit reason when the OS cannot run them;
they never pass silently.

## 11. Delivery

T0 is a gate, not a demo. No terminal UI is written until it passes.

| Phase | Deliverable | Exit criteria | Size |
|---|---|---|---|
| T0 | Zig SDK spike: a minimal `fenix-pty` that opens a PTY, runs a shell, resizes and exits; F# client proof | `dotnet build` builds/copies the helper on Linux; a console test proves TTY, size, `SIGWINCH`, Ctrl+C and exit status; macOS and Windows builds produced and, where runners exist, run | M |
| T1 | `Fenix.Terminal` core: parser, screen, colors, UTF-8, scrollback, reflow, selection, key encoder | Unit/property/golden tests green; 10 MB/s parser budget measured | L |
| T2 | `Fenix.Terminal.Pty`: protocol, helper lifecycle, locator, fake host, integration tests | Start/write/resize/exit/cleanup tests green on Linux; Windows/macOS evidence recorded | M |
| T3 | Studio UI: terminal tab, session bar, snapshot view, focus, key routing, theme, scroll/selection/copy/paste | Manual acceptance 1-8 pass; Controls/IDE tests green | L |
| T4 | Compatibility hardening: alt screen, bracketed paste, app cursor keys, 256/truecolor, OSC title/cwd, Unicode width, performance | `vim`, `htop`, `less` and a test runner behave; no frame drops at the budget | L |
| T5 | Polish: terminal search, mouse reporting, hyperlink confirmation, settings UI, accessibility value, session limits | Search and mouse work without breaking selection; docs updated | M |
| T6 | Optional agent command (separate ADR) | Approved tool, allowlist, visible command, audit trail | L |

The first shippable slice is T0-T4. T5 can follow without blocking daily use.
T6 is not part of this design's approval.

Implementation status (2026-11-17): T0-T3 are implemented, with Linux validated
end to end by the terminal suite and the Studio integration test. The T4 parser,
alt-screen, bracketed-paste, 256/truecolor and OSC features are present; the
manual `vim`/`htop` matrix and Windows/macOS runtime smoke runs are still
pending. T5 and T6 are not started.

## 12. Risks and open questions

| Risk | Impact | Mitigation |
|---|---|---|
| Vezel Zig SDK does not integrate cleanly with .NET 10 or the output copy | Blocks the helper path | T0 proves it; if it fails, implement `ITerminalHost` with F# P/Invoke behind the same contract |
| macOS signing/notarization of the helper | Distribution friction | Add to P7 packaging; ad-hoc builds for development; document the gate |
| Windows ConPTY differences and CI has no Windows runner yet | Unverified behavior | Manual validation with recorded evidence; add the runner before claiming support |
| Unix controlling-terminal setup differs across libc/OS | Shell starts without job control | T0 tests `tty`, `stty size`, `SIGWINCH`, Ctrl+C and jobs; helper falls back to a second spawn strategy |
| Unicode width and emoji | Grid corruption | wcwidth table, continuation cells, property tests; document complex emoji limits |
| Reflow correctness | Scrollback/cursor drift on resize | Soft-wrap flags, golden tests, clamp alternate screen; defer advanced reflow if needed |
| Global shortcut conflicts | Terminal unusable for Ctrl+J/P/F/B | Raw routing plus one shared reserved predicate; dogfood and adjust |
| Performance under output floods | UI freezes | Background parser, coalesced notifications, run-based painting, backpressure, benchmarks |
| Native helper trust | Security and maintenance | Small auditable code, no network, first-party, protocol tests, ADR; user installs nothing |
| Scope creep into a full terminal | Delay | Non-goals in section 3.7; ship T0-T4 first |

Open questions to settle in T0/T3:

- Does the Zig SDK copy the executable reliably for `dotnet publish`, or is a
  NuGet package the only stable path?
- Is one helper process per session cheaper than a single multiplexed helper?
  Start with one per session; measure.
- Does the renderer's `DrawText` handle a run of mixed bold/italic cells well
  enough, or should the view split runs by font face? Assume split; measure.
- Is `forkpty` available in the Zig libc for every target, or is the manual
  `posix_openpt` path required on one of them?
- Does `TerminalView` need a dedicated layout hook instead of reporting grid
  changes from `RenderCallback`? The callback is the first plan; a hook is the
  fallback.
- Should `Ctrl+Tab` switch terminal sessions or Studio editor tabs? Start with
  terminal sessions; revisit after dogfooding.
- Should a terminal open in a task worktree on request? Not in v1; add an
  explicit action if the workflow needs it.

## 13. References

- [ADR-0021](../roadmap/decisions/architecture-decisions.md#adr-0021--f-is-the-product-surface-internal-complements-are-allowed)
- [ADR-0022](../roadmap/decisions/architecture-decisions.md#adr-0022--the-embedded-terminal-is-a-vt-emulator-over-a-native-pty)
- [Vezel Zig SDK](https://docs.vezel.dev/zig-sdk)
- [Vezel Cathode](https://docs.vezel.dev/cathode) is a toolkit for applications
  that run inside a terminal; it is not an embedded terminal emulator and is not
  used here.
- [Xterm control sequences](https://invisible-island.net/xterm/ctlseqs/ctlseqs.html)
- [Windows pseudoconsole](https://learn.microsoft.com/en-us/windows/console/creating-a-pseudoconsole-session)
- `src/Fenix.IDE/View.fs` bottom panel
- `src/Fenix.IDE/Model.fs` `BottomPanelTab` and `IdeState`
- `src/Fenix.IDE/ProcessRunner.fs` existing redirected-process runner
- `src/Fenix.Controls/CodeEditor.fs` cell measurement and render callback pattern
