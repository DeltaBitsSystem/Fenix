namespace Fenix.IDE

open System
open System.Collections.Concurrent
open System.IO
open System.Threading
open System.Threading.Tasks
open Fenix.Platform
open Fenix.Terminal

type private RuntimeSession =
    { Id: TerminalSessionId
      Session: ITerminalSession
      Emulator: TerminalEmulator
      Gate: obj
      mutable Subscription: IDisposable
      LaunchDirectory: string
      mutable Status: TerminalStatus
      mutable Revision: int64
      mutable Title: string
      mutable Disposed: bool }

module TerminalRuntime =
    let private sessions = ConcurrentDictionary<TerminalSessionId, RuntimeSession>()
    let private gate = obj ()
    let mutable private host: ITerminalHost option = None
    let mutable private clipboard: IClipboard option = None
    let mutable private sink: (IdeMsg -> unit) option = None

    let private describeError error =
        match error with
        | HelperNotFound path -> sprintf "No se encontró el helper del terminal: %s" path
        | LaunchFailed message -> sprintf "No se pudo iniciar el shell: %s" message
        | ProtocolFailed message -> sprintf "El helper del terminal falló: %s" message
        | UnsupportedPlatform message -> sprintf "El terminal no está disponible: %s" message

    let private post message =
        IdeRuntime.post (fun () -> sink |> Option.iter (fun dispatch -> dispatch message))

    let initialize (terminalHost: ITerminalHost) (terminalClipboard: IClipboard) (dispatch: IdeMsg -> unit) =
        lock gate (fun () ->
            host <- Some terminalHost
            clipboard <- Some terminalClipboard
            sink <- Some dispatch)

    let isAvailable () =
        match lock gate (fun () -> host) with
        | Some terminalHost -> terminalHost.IsAvailable
        | None -> false

    let start
        (id: TerminalSessionId)
        (launch: TerminalLaunch)
        (scrollbackLines: int)
        : Result<TerminalSessionInfo, string> =
        match lock gate (fun () -> host) with
        | None -> Error "El terminal no está inicializado."
        | Some terminalHost ->
            match terminalHost.Start launch with
            | Error error -> Error(describeError error)
            | Ok session ->
                let emulator = TerminalEmulator.create launch.Size scrollbackLines

                let title =
                    let name =
                        try
                            Path.GetFileName(
                                launch.WorkingDirectory.TrimEnd(
                                    Path.DirectorySeparatorChar,
                                    Path.AltDirectorySeparatorChar
                                )
                            )
                        with _ ->
                            ""

                    if String.IsNullOrWhiteSpace name then "Terminal" else name

                let runtime =
                    { Id = id
                      Session = session
                      Emulator = emulator
                      Gate = obj ()
                      Subscription = null
                      LaunchDirectory = launch.WorkingDirectory
                      Status = TerminalSessionRunning
                      Revision = 0L
                      Title = title
                      Disposed = false }

                let subscription =
                    session.Events.Subscribe(fun event ->
                        match event with
                        | Output bytes ->
                            let revision, responses =
                                lock runtime.Gate (fun () ->
                                    TerminalEmulator.feed bytes runtime.Emulator
                                    let responses = TerminalEmulator.takeResponses runtime.Emulator
                                    let revision = Screen.revision runtime.Emulator.Screen
                                    runtime.Revision <- revision
                                    revision, responses)

                            for response in responses do
                                try
                                    session.Write response
                                with _ ->
                                    ()

                            post (TerminalUpdated(id, revision))
                        | Exited exit ->
                            lock runtime.Gate (fun () -> runtime.Status <- TerminalSessionExited exit)
                            post (TerminalExited(id, exit))
                        | Failed error ->
                            let message = describeError error
                            lock runtime.Gate (fun () -> runtime.Status <- TerminalSessionFailed message)
                            post (TerminalFailed(id, message)))

                runtime.Subscription <- subscription
                sessions[id] <- runtime

                let info =
                    { Id = id
                      Title = title
                      Status = TerminalSessionRunning
                      ProcessId = session.ProcessId
                      Size = launch.Size
                      Revision = 0L
                      WorkingDirectory = launch.WorkingDirectory }

                Ok info

    let info (id: TerminalSessionId) : TerminalSessionInfo option =
        match sessions.TryGetValue id with
        | true, runtime ->
            lock runtime.Gate (fun () ->
                { Id = id
                  Title = runtime.Title
                  Status = runtime.Status
                  ProcessId = runtime.Session.ProcessId
                  Size = runtime.Emulator.Screen.Size
                  Revision = runtime.Revision
                  WorkingDirectory =
                    Screen.workingDirectory runtime.Emulator.Screen
                    |> Option.defaultValue runtime.LaunchDirectory })
            |> Some
        | _ -> None

    let maxScrollOffset (id: TerminalSessionId) =
        match sessions.TryGetValue id with
        | true, runtime -> lock runtime.Gate (fun () -> (Screen.scrollback runtime.Emulator.Screen).Length)
        | _ -> 0

    let snapshot (id: TerminalSessionId) (scrollOffset: int) : TerminalSnapshot option =
        match sessions.TryGetValue id with
        | true, runtime ->
            lock runtime.Gate (fun () -> TerminalEmulator.snapshotAt scrollOffset runtime.Emulator)
            |> Some
        | _ -> None

    let write (id: TerminalSessionId) (payload: byte[]) =
        match sessions.TryGetValue id with
        | true, runtime when payload.Length > 0 ->
            try
                runtime.Session.Write payload
            with _ ->
                post (TerminalFailed(id, "No se pudo escribir en el terminal."))
        | _ -> ()

    let resize (id: TerminalSessionId) (size: TerminalSize) =
        match sessions.TryGetValue id with
        | true, runtime ->
            lock runtime.Gate (fun () -> TerminalEmulator.resize size runtime.Emulator)

            try
                runtime.Session.Resize size
            with _ ->
                post (TerminalFailed(id, "No se pudo redimensionar el terminal."))
        | _ -> ()

    let setSelection (id: TerminalSessionId) (selection: TerminalSelection option) =
        match sessions.TryGetValue id with
        | true, runtime -> lock runtime.Gate (fun () -> TerminalEmulator.setSelection selection runtime.Emulator)
        | _ -> ()

    let copy (id: TerminalSessionId) : Result<unit, string> =
        match sessions.TryGetValue id with
        | false, _ -> Error "El terminal ya no existe."
        | true, runtime ->
            let text =
                lock runtime.Gate (fun () -> TerminalEmulator.copySelection runtime.Emulator)

            if String.IsNullOrEmpty text then
                Error "No hay una selección para copiar."
            else
                match lock gate (fun () -> clipboard) with
                | None -> Error "El portapapeles no está disponible."
                | Some target ->
                    try
                        target.SetText(text, CancellationToken.None).AsTask().GetAwaiter().GetResult()
                        Ok()
                    with error ->
                        Error error.Message

    let pasteText (id: TerminalSessionId) (text: string) : Result<unit, string> =
        match sessions.TryGetValue id with
        | false, _ -> Error "El terminal ya no existe."
        | true, runtime ->
            let bracketed =
                lock runtime.Gate (fun () -> runtime.Emulator.Screen.Modes.BracketedPaste)

            try
                runtime.Session.Write(Keys.encodePaste bracketed text)
                Ok()
            with error ->
                Error error.Message

    let pasteFromClipboard (id: TerminalSessionId) : Task<Result<unit, string>> =
        task {
            let target = lock gate (fun () -> clipboard)

            match target with
            | None -> return Error "El portapapeles no está disponible."
            | Some value ->
                try
                    let! text = value.GetText(CancellationToken.None).AsTask()

                    match text with
                    | Some content when not (String.IsNullOrEmpty content) -> return pasteText id content
                    | _ -> return Error "El portapapeles está vacío."
                with error ->
                    return Error error.Message
        }

    let close (id: TerminalSessionId) =
        match sessions.TryRemove id with
        | true, runtime ->
            lock runtime.Gate (fun () -> runtime.Disposed <- true)

            try
                runtime.Session.Terminate()
            with _ ->
                ()

            try
                runtime.Subscription.Dispose()
            with _ ->
                ()

            try
                runtime.Session.Dispose()
            with _ ->
                ()
        | _ -> ()

    let shutdown () =
        for id in sessions.Keys do
            close id
