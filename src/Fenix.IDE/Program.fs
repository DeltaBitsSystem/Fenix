namespace Fenix.IDE

open Fenix.Core
open System
open System.Threading.Tasks
open Fenix.Platform
open Fenix.Platform.Sdl
open Fenix.Presentation.WebGPU.Sdl
open Fenix.Terminal
open Fenix.Terminal.Pty
open Fenix.Elmish
open Fenix.Controls
open Fenix.Designer
open Fenix.Dsl

module Program =
    let private prepareStudioState project mode panel =
        let initial, commands = Ide.init ()
        let mutable state = initial

        let rec dispatch message =
            let next, commands = Ide.update message state
            state <- next

            for command in commands do
                command dispatch

        match project with
        | Some project ->
            Commands.ProjectActions.openProject project
            |> fun result -> dispatch (ProjectDialogCompleted result)
        | None ->
            for command in commands do
                command dispatch

        state <- { state with Mode = mode }

        match panel with
        | Some TasksPanel -> state <- { state with StudioPanel = TasksPanel }
        | _ -> ()

        if mode = ReviewView then
            let result =
                LocalTools.run
                    ignore
                    System.Threading.CancellationToken.None
                    (LocalTools.gitDiff state.Project.RootPath)

            state <-
                { state with
                    ReviewLines = result.Output |> List.map (fun line -> line.Text)
                    StatusMessage = sprintf "Git diff: código %d" result.ExitCode }

        state

    let private capture path project mode panel =
        StudioCapture.write path (prepareStudioState project mode panel)
        0

    let private semantics (output: System.IO.TextWriter) project mode panel =
        output.WriteLine(StudioCapture.semanticsJson (prepareStudioState project mode panel))
        0

    type private NoopClipboard() =
        interface IClipboard with
            member _.GetText _ = ValueTask<string option>(None)
            member _.SetText(_, _) = ValueTask.CompletedTask

    let private waitUntil (timeout: TimeSpan) (predicate: unit -> bool) =
        let deadline = DateTime.UtcNow + timeout
        let mutable found = false

        while not found && DateTime.UtcNow < deadline do
            if predicate () then
                found <- true
            else
                System.Threading.Thread.Sleep 25

        found

    let private captureTerminal path project =
        TerminalRuntime.shutdown ()
        let clipboard = new NoopClipboard()
        TerminalRuntime.initialize (PtyHost()) (clipboard :> IClipboard) ignore

        let state = prepareStudioState project CodeView None

        let workingDirectory =
            if
                not (String.IsNullOrWhiteSpace state.Project.RootPath)
                && System.IO.Directory.Exists state.Project.RootPath
            then
                state.Project.RootPath
            else
                Environment.GetFolderPath Environment.SpecialFolder.UserProfile

        let shell =
            if OperatingSystem.IsWindows() then
                Environment.GetEnvironmentVariable "COMSPEC"
                |> Option.ofObj
                |> Option.filter (fun value -> not (String.IsNullOrWhiteSpace value))
                |> Option.defaultValue "cmd.exe"
            else
                let value = Environment.GetEnvironmentVariable "SHELL"

                if String.IsNullOrWhiteSpace value then
                    if OperatingSystem.IsMacOS() then
                        "/bin/zsh"
                    else
                        "/bin/bash"
                else
                    value

        let id = TerminalSessionId 1

        let launch =
            { Program = shell
              Arguments = []
              WorkingDirectory = workingDirectory
              Environment =
                Map.ofList
                    [ "TERM", "xterm-256color"
                      "COLORTERM", "truecolor"
                      "TERM_PROGRAM", "Fenix"
                      "FENIX_TERMINAL", "1" ]
              Size = { Columns = 100; Rows = 24 } }

        match TerminalRuntime.start id launch 5000 with
        | Result.Error message ->
            System.Console.Error.WriteLine message
            1
        | Ok started ->
            try
                let command =
                    if OperatingSystem.IsWindows() then
                        "echo fenix-terminal\r\n"
                    else
                        "echo fenix-terminal\n"

                TerminalRuntime.write id (Keys.encodeText command)

                waitUntil (TimeSpan.FromSeconds 5.0) (fun () ->
                    match TerminalRuntime.snapshot id 0 with
                    | Some snapshot ->
                        snapshot.Lines
                        |> Array.exists (fun line ->
                            line.Cells
                            |> Array.map (fun cell -> cell.Text)
                            |> String.concat ""
                            |> fun text -> text.Contains("fenix-terminal"))
                    | None -> false)
                |> ignore

                let info = TerminalRuntime.info id |> Option.defaultValue started

                let terminal =
                    { TerminalPanelState.empty with
                        Sessions = [ info ]
                        Active = Some id
                        Focused = true
                        ViewStates = Map.ofList [ id, TerminalViewState.Empty ] }

                let next =
                    { state with
                        BottomVisible = true
                        BottomPanelTab = TerminalTab
                        Terminal = terminal }

                StudioCapture.write path next
                0
            finally
                TerminalRuntime.close id
                TerminalRuntime.shutdown ()

    let private studioView modeName =
        let mode =
            match modeName with
            | "design" -> DesignerView
            | "review" -> ReviewView
            | _ -> CodeView

        let panel =
            match modeName with
            | "assistant"
            | "tasks" -> Some TasksPanel
            | _ -> None

        mode, panel

    let private runStudio projectPath =
        Logger.setSink (StdErrSink(LogLevel.Debug, []) :> ILogSink)
        Logger.info LogArea.Platform (obj ()) "Fenix IDE starting"

        let init () =
            let initial, commands = Ide.init ()

            match projectPath with
            | None ->
                let welcome =
                    { initial with
                        Project =
                            { initial.Project with
                                Name = "Sin proyecto"
                                Files = []
                                ActiveFile = None }
                        Documents = Map.empty
                        ActiveDocumentId = None
                        StatusMessage = "Abrí o creá un proyecto desde Archivo." }

                welcome,
                [ fun dispatch ->
                      let recent = ProjectSystem.Recent.load (ProjectSystem.Recent.defaultPath ())
                      dispatch (RecentProjectsLoaded recent)

                      match recent |> List.tryFind System.IO.Directory.Exists with
                      | Some path ->
                          Commands.ProjectActions.openProject path
                          |> fun result -> dispatch (ProjectDialogCompleted result)
                      | None -> () ]
            | Some path ->
                initial,
                [ fun dispatch ->
                      Commands.ProjectActions.openProject path
                      |> fun result -> dispatch (ProjectDialogCompleted result) ]

        let mutable current: IdeState option = None
        let mutable send: (IdeMsg -> unit) = ignore

        let update message state =
            let next, commands = Ide.update message state
            current <- Some next
            next, commands

        let view state dispatch =
            current <- Some state
            send <- dispatch
            IdeView.view state dispatch

        let program = Program.mkProgram init update view
        use application = new SdlApplicationHost()

        let host =
            (application :> IApplicationHost)
                .CreateWindow("Fenix Studio IDE & GUI Designer", { Width = 1280f; Height = 800f })

        use presenter = new WebGpuSdlPresenter(host, None)

        IdeRuntime.setDispatcher host.Dispatcher
        TerminalRuntime.initialize (PtyHost()) host.Clipboard (fun message -> send message)
        let mutable confirmedClose = false

        IdeRuntime.setCloseWindow (fun () ->
            confirmedClose <- true
            host.Close())

        use closeSubscription =
            host.WindowEvents.Subscribe(fun event ->
                match event, current with
                | FocusChanged true, Some _ -> send CheckExternalChanges
                | CloseRequested request, Some state when
                    not confirmedClose
                    && ((state.Project.Files |> List.exists (fun file -> file.IsDirty))
                        || ProcessState.isActive state.Process)
                    ->
                    request.Cancel()
                    send RequestQuit
                | _ -> ())

        let mapInput event = StudioShortcuts.map current event

        try
            Render.runWithTheme
                host
                presenter
                Themes.dark.Chrome.Canvas
                (fun (state: IdeState) -> state.Theme)
                mapInput
                view
                program
        finally
            TerminalRuntime.shutdown ()
            StudioAiRuntime.cancel ()
            IdeRuntime.cancelRun () |> ignore
            IdeRuntime.cancelBackgroundWork ()
            DesignerSurface.reset DesignerSurface.defaultKey
            IdeRuntime.setCloseWindow ignore

        0

    [<EntryPoint>]
    let main args =
        match args with
        | [| "--ai-import-key-file"; path |] ->
            match StudioAi.importKeyFile path with
            | Ok() ->
                System.Console.WriteLine("Credencial DeepSeek guardada en el keyring.")
                0
            | Result.Error error ->
                System.Console.Error.WriteLine error
                1
        | [| "--ai-key-status" |] ->
            match StudioAi.checkKey () with
            | Ok(Some source) ->
                let origin =
                    match source with
                    | Fenix.Ai.KeySource.Keyring -> "keyring"
                    | Fenix.Ai.KeySource.Environment -> "DEEPSEEK_API_KEY"
                    | Fenix.Ai.KeySource.LocalFile -> "local file"
                    | Fenix.Ai.KeySource.NoKey -> "none"

                System.Console.WriteLine(sprintf "configured (%s)" origin)
                0
            | Ok None ->
                System.Console.WriteLine "missing"
                0
            | Result.Error error ->
                System.Console.Error.WriteLine error
                1
        | [| "--ai-key-remove" |] ->
            match StudioAi.removeKey () with
            | Ok() ->
                System.Console.WriteLine("Credencial DeepSeek eliminada del keyring.")
                0
            | Result.Error error ->
                System.Console.Error.WriteLine error
                1
        | [| "--ai-test" |] ->
            match StudioAi.testConnection().GetAwaiter().GetResult() with
            | Ok(source, status) ->
                let origin =
                    if source = Fenix.Ai.KeySource.Keyring then
                        "keyring"
                    else
                        "entorno"

                System.Console.WriteLine(sprintf "Conexión DeepSeek OK (HTTP %d, %s)." status origin)
                0
            | Result.Error error ->
                System.Console.Error.WriteLine error
                1
        | [| "--task-list"; workspace |] -> TaskCli.listTasks workspace
        | [| "--task-diff"; workspace; id |] ->
            match System.Guid.TryParse id with
            | true, parsed -> TaskCli.diffTask workspace parsed
            | _ ->
                System.Console.Error.WriteLine "Id de tarea inválido."
                1
        | [| "--task-validate"; workspace; id |] ->
            match System.Guid.TryParse id with
            | true, parsed -> TaskCli.validateTask workspace parsed
            | _ ->
                System.Console.Error.WriteLine "Id de tarea inválido."
                1
        | [| "--task-apply"; workspace; id |] ->
            match System.Guid.TryParse id with
            | true, parsed -> TaskCli.applyTask workspace parsed
            | _ ->
                System.Console.Error.WriteLine "Id de tarea inválido."
                1
        | [| "--task-revert"; workspace; id |] ->
            match System.Guid.TryParse id with
            | true, parsed -> TaskCli.revertTask workspace parsed
            | _ ->
                System.Console.Error.WriteLine "Id de tarea inválido."
                1
        | [| "--task-discard"; workspace; id |] ->
            match System.Guid.TryParse id with
            | true, parsed -> TaskCli.discardTask workspace parsed
            | _ ->
                System.Console.Error.WriteLine "Id de tarea inválido."
                1
        | [| "--task-run"; workspace; objective |] -> TaskCli.run workspace objective
        | [| "--ai-run"; workspace; objective |] -> TaskCli.run workspace objective
        | [| "--ai-run"; workspace; objective; model |] -> TaskCli.runWithModel workspace objective model
        | [| "--ai-eval"; manifest |] ->
            EvalCli.run
                manifest
                "deepseek-chat"
                (System.IO.Path.Combine(System.IO.Path.GetTempPath(), "fenix-ai-eval.json"))
        | [| "--ai-eval"; manifest; "--output"; output |] -> EvalCli.run manifest "deepseek-chat" output
        | [| "--ai-ping" |] ->
            match AiRuntime.resolve None with
            | Result.Error error ->
                System.Console.Error.WriteLine error
                1
            | Ok resolved ->
                try
                    let request =
                        { Fenix.Ai.ChatRequest.create resolved.Model [ Fenix.Ai.ChatMessage.user "Responde solo: OK" ] with
                            MaxTokens = Some 16 }

                    let events =
                        Fenix.Ai.AiProvider.collect resolved.Provider request System.Threading.CancellationToken.None
                        |> fun work -> work.GetAwaiter().GetResult()

                    match
                        events
                        |> List.tryPick (function
                            | Fenix.Ai.Failed error -> Some(Fenix.Ai.AiError.message error)
                            | _ -> None)
                    with
                    | Some error ->
                        System.Console.Error.WriteLine error
                        1
                    | None ->
                        let text =
                            events
                            |> List.choose (function
                                | Fenix.Ai.TextDelta value -> Some value
                                | _ -> None)
                            |> String.concat ""

                        System.Console.WriteLine($"{resolved.ProviderId} respondió: {text}")
                        0
                finally
                    resolved.Dispose()
        | [| "--inspect-app"; project; output |] ->
            match AppInspection.run project (Some output) None None with
            | Ok _ ->
                System.Console.WriteLine output
                0
            | Result.Error error ->
                System.Console.Error.WriteLine error
                1
        | [| "--verify-studio"; output |] -> StudioVerification.run output false
        | [| "--verify-studio"; output; "--with-nuget" |] -> StudioVerification.run output true
        | [||] -> runStudio None
        | [| "--capture-terminal"; path |] -> captureTerminal path None
        | [| "--capture-terminal"; path; project |] -> captureTerminal path (Some project)
        | [| "--capture-studio"; path |] -> capture path None CodeView None
        | [| "--capture-studio"; path; project; modeName |] ->
            let mode, panel = studioView modeName
            capture path (Some project) mode panel
        | [| "--semantics-studio" |] -> semantics System.Console.Out None CodeView None
        | [| "--semantics-studio"; project; modeName |] ->
            let mode, panel = studioView modeName
            semantics System.Console.Out (Some project) mode panel
        | [| "--studio"; path |] -> runStudio (Some path)
        | [| "--help" |]
        | [| "-h" |] ->
            System.Console.Out.WriteLine Commands.CommandCli.usage
            0
        | args when args.Length > 0 && (args.[0] = "commands" || args.[0] = "command") ->
            Commands.CommandCli.run args System.Console.Out System.Console.Error
        | _ -> DesignCli.run args System.Console.Out
