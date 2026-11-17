namespace Fenix.IDE

open System
open System.IO
open System.Threading
open System.Text.Json
open System.Text.Json.Nodes
open Fenix.Controls
open Fenix.Controls.Editor
open Fenix.Designer
open Fenix.Elmish
open Fenix.Platform
open Fenix.Terminal

module Ide =
    let private taskById id (state: IdeState) =
        state.Tasks |> List.tryFind (fun task -> task.Id = id)

    let private replaceTask id update (state: IdeState) =
        { state with
            Tasks = state.Tasks |> List.map (fun task -> if task.Id = id then update task else task)
            TaskError = None }

    let private persistTasks (state: IdeState) : Cmd<IdeMsg> =
        [ fun dispatch ->
              match TaskStore.save state.Project.RootPath state.Tasks with
              | Ok() -> ()
              | Result.Error error -> dispatch (TaskPersistFailed error) ]

    let private taskCandidatePath (task: StudioTask) (draft: TaskDraft) =
        if String.IsNullOrWhiteSpace draft.CandidateProject then
            task.Candidate.Project
        elif Path.IsPathRooted draft.CandidateProject then
            draft.CandidateProject
        else
            Path.Combine(task.TaskRoot, draft.CandidateProject)

    let init () =
        let state = IdeModel.initialState ()

        let loadInitialDocument: Cmd<IdeMsg> =
            [ fun dispatch ->
                  ProjectSystem.loadFile IdeModel.documentPath state.Project
                  |> fun result -> dispatch (InitialDocumentLoaded(IdeModel.documentPath, result))

                  ProjectSystem.loadFile IdeModel.generatedDocumentPath state.Project
                  |> fun result -> dispatch (InitialDocumentLoaded(IdeModel.generatedDocumentPath, result))

                  ProjectSystem.loadOptionalFile IdeModel.designerDocumentPath state.Project
                  |> fun result -> dispatch (DesignerLoaded result) ]

        let loadRecentProjects: Cmd<IdeMsg> =
            [ fun dispatch ->
                  ProjectSystem.Recent.load (ProjectSystem.Recent.defaultPath ())
                  |> fun projects -> dispatch (RecentProjectsLoaded projects) ]

        state,
        loadInitialDocument
        @ loadRecentProjects
        @ [ fun dispatch -> dispatch (StudioLayoutLoaded(StudioLayout.load state.Project.RootPath)) ]
        @ [ fun dispatch -> dispatch (TasksLoaded(TaskStore.load state.Project.RootPath)) ]

    let private terminalShell (settings: TerminalSettings) =
        match TerminalSettings.shell settings with
        | Some value -> value
        | None when OperatingSystem.IsWindows() ->
            Environment.GetEnvironmentVariable "COMSPEC"
            |> Option.ofObj
            |> Option.filter (fun value -> not (String.IsNullOrWhiteSpace value))
            |> Option.defaultValue "cmd.exe"
        | None ->
            let shell = Environment.GetEnvironmentVariable "SHELL"

            if not (String.IsNullOrWhiteSpace shell) then shell
            elif OperatingSystem.IsMacOS() then "/bin/zsh"
            else "/bin/bash"

    let private terminalWorkingDirectory (state: IdeState) =
        if
            not (String.IsNullOrWhiteSpace state.Project.RootPath)
            && Directory.Exists state.Project.RootPath
        then
            state.Project.RootPath
        else
            Environment.GetFolderPath Environment.SpecialFolder.UserProfile

    let private terminalLaunch (state: IdeState) =
        { Program = terminalShell state.TerminalSettings
          Arguments = state.TerminalSettings.Arguments
          WorkingDirectory = terminalWorkingDirectory state
          Environment =
            Map.ofList
                [ "TERM", "xterm-256color"
                  "COLORTERM", "truecolor"
                  "TERM_PROGRAM", "Fenix"
                  "FENIX_TERMINAL", "1" ]
          Size = { Columns = 80; Rows = 24 } }

    let private startTerminal (id: TerminalSessionId) (state: IdeState) : Cmd<IdeMsg> =
        [ fun dispatch ->
              let launch = terminalLaunch state
              let scrollback = state.TerminalSettings.ScrollbackLines

              System.Threading.Tasks.Task.Run(fun () ->
                  let result = TerminalRuntime.start id launch scrollback
                  dispatch (TerminalStarted(id, result)))
              |> ignore ]

    let private createTerminal (state: IdeState) =
        let id = TerminalSessionId state.Terminal.NextId

        let info =
            { Id = id
              Title = "Terminal"
              Status = TerminalSessionStarting
              ProcessId = None
              Size = { Columns = 80; Rows = 24 }
              Revision = 0L
              WorkingDirectory = terminalWorkingDirectory state }

        let terminal =
            { state.Terminal with
                Sessions = state.Terminal.Sessions @ [ info ]
                Active = Some id
                Focused = true
                ScrollOffset = 0
                Selection = None
                NextId = state.Terminal.NextId + 1
                ViewStates = state.Terminal.ViewStates.Add(id, TerminalViewState.Empty) }

        let next =
            { state with
                BottomVisible = true
                BottomPanelTab = TerminalTab
                Terminal = terminal }

        IdeModel.requestFocus (TerminalSessionId.key id) next, startTerminal id next

    let private closeDocument fileId (state: IdeState) =
        let files =
            state.Project.Files
            |> List.map (fun file ->
                if file.RelativePath = fileId then
                    { file with IsOpen = false }
                else
                    file)

        let activeFile =
            if state.ActiveDocumentId = Some fileId then
                files
                |> List.filter (fun file -> file.IsOpen)
                |> List.tryHead
                |> Option.map (fun file -> file.RelativePath)
            else
                state.ActiveDocumentId

        { state with
            Documents = state.Documents |> Map.remove fileId
            ActiveDocumentId = activeFile
            Project =
                { state.Project with
                    Files = files
                    ActiveFile = activeFile }
            StatusMessage = sprintf "Archivo '%s' cerrado" (System.IO.Path.GetFileName fileId) }
        |> IdeModel.focusWorkspace

    let private persistWorkspace (state: IdeState) : Cmd<IdeMsg> =
        [ fun dispatch ->
              let result =
                  ProjectSystem.Workspace.save state.Project.RootPath (IdeModel.workspaceState state)
                  |> Result.bind (fun () -> StudioLayout.save state.Project.RootPath (IdeModel.studioLayout state))

              match result with
              | Ok() -> ()
              | Result.Error message -> dispatch (LocalFailure message) ]

    let private startRequest (runId: int) (request: ProcessRequest) : Cmd<IdeMsg> =
        [ fun dispatch ->
              let token = IdeRuntime.beginRun ()

              let timestamp () =
                  System.DateTime.Now.ToString("HH:mm:ss")

              let post (line: ProcessOutputLine) =
                  let stamp = timestamp ()

                  IdeRuntime.post (fun () -> dispatch (ProcessOutputReceived(runId, stamp, line.Stream, line.Text)))

              System.Threading.Tasks.Task.Run(
                  System.Action(fun () ->
                      post
                          { Stream = StandardOutput
                            Text = sprintf "$ %s %s" request.FileName (String.concat " " request.Arguments) }

                      let result =
                          try
                              LocalTools.run post token request
                          with ex ->
                              { ExitCode = -1
                                Cancelled = token.IsCancellationRequested
                                Output = []
                                DroppedLines = 0
                                Error = Some ex.Message }

                      IdeRuntime.completeRun token

                      let stamp = timestamp ()

                      IdeRuntime.post (fun () ->
                          dispatch (ProcessCompleted(runId, stamp, result.ExitCode, result.Cancelled, result.Error))))
              )
              |> ignore ]

    let private beginProcess (operation: ProcessOperation) (state: IdeState) : IdeState * Cmd<IdeMsg> =
        if state.Project.Files |> List.exists (fun file -> file.IsDirty) then
            { state with
                StatusMessage =
                    "Guarda todos los cambios (Ctrl+Shift+S) antes de compilar o ejecutar. No se inicio ningun proceso." },
            Cmd.none
        elif ProcessState.isActive state.Process then
            { state with
                StatusMessage = "Hay un proceso en ejecucion; detenlo antes de continuar." },
            Cmd.none
        elif IdeModel.designExportError state |> Option.isSome then
            { state with
                StatusMessage =
                    "El diseño no es válido: "
                    + (IdeModel.designExportError state |> Option.defaultValue "") },
            Cmd.none
        else
            match ProcessState.projectFile state.Project with
            | Result.Error message ->
                { state with
                    Process =
                        { state.Process with
                            Status = ProcessFailed message
                            Operation = Some operation }
                    StatusMessage = message
                    LocalTask = None
                    BottomVisible = true
                    ErrorListState =
                        { state.ErrorListState with
                            Errors = [] }
                    ErrorCount = 0
                    WarningCount = 0 },
                Cmd.none
            | Result.Ok projectFile ->
                let runId = state.Process.RunId + 1
                let directory = System.IO.Path.GetDirectoryName projectFile

                let status, message =
                    match operation with
                    | BuildOperation ->
                        ProcessBuilding, sprintf "Compilando %s..." (System.IO.Path.GetFileName projectFile)
                    | RunOperation ->
                        ProcessRunning, sprintf "Ejecutando %s..." (System.IO.Path.GetFileName projectFile)

                { state with
                    Process =
                        { RunId = runId
                          Status = status
                          Operation = Some operation
                          ProjectFile = Some projectFile
                          ProjectDirectory = Some directory }
                    BottomPanelTab = OutputTab
                    LocalTask = None
                    BottomVisible = true
                    ErrorListState =
                        { state.ErrorListState with
                            Errors = [] }
                    ErrorCount = 0
                    WarningCount = 0
                    StatusMessage = message },
                startRequest runId (ProcessRunner.configuredRequest operation projectFile state.BuildConfiguration)

    let private mergeProjectSnapshot (snapshot: ProjectSnapshot) (files: ProjectFile list) =
        let existing = files |> List.map (fun file -> file.RelativePath, file) |> Map.ofList

        snapshot.Files @ (snapshot.DesignDocument |> Option.toList)
        |> List.distinct
        |> List.map (fun path ->
            match Map.tryFind path existing with
            | Some file ->
                { file with
                    Kind = ProjectSystem.fileKind path }
            | None -> IdeModel.projectFile path)

    let private applyClones result (state: IdeState) =
        result
        |> Result.bind (fun (operations, (ids: string list), nextId) ->
            if ids.IsEmpty then
                Result.Error "No hay controles para pegar o duplicar."
            else
                DocumentHistory.transact operations state.DesignerHistory
                |> Result.map (fun history ->
                    let next = state |> IdeModel.setDesignerHistory history |> IdeModel.refreshGenerated

                    { next with
                        Designer =
                            { next.Designer with
                                NextId = nextId
                                Selection =
                                    { SelectionState.empty with
                                        SelectedId = List.tryLast ids
                                        MultiSelectedIds = if ids.Length > 1 then ids else [] } } }))

    let rec private updateWith (executeCommand: string -> string -> Result<JsonElement, string>) msg (state: IdeState) =
        match msg with
        | OpenTaskDraft ->
            { state with
                TaskDraftOpen = true
                TaskError = None },
            Cmd.none
        | CloseTaskDraft -> { state with TaskDraftOpen = false }, Cmd.none
        | TaskDraftTitleChanged value ->
            { state with
                TaskDraft = { state.TaskDraft with Title = value } },
            Cmd.none
        | TaskDraftObjectiveChanged value ->
            { state with
                TaskDraft =
                    { state.TaskDraft with
                        Objective = value } },
            Cmd.none
        | TaskDraftAcceptanceChanged value ->
            { state with
                TaskDraft =
                    { state.TaskDraft with
                        Acceptance = value } },
            Cmd.none
        | TaskDraftAutoStartChanged value ->
            { state with
                TaskDraft =
                    { state.TaskDraft with
                        AutoStart = value } },
            Cmd.none
        | TaskDraftModelChanged value ->
            { state with
                TaskDraft = { state.TaskDraft with Model = value } },
            Cmd.none
        | TaskDraftModeChanged mode ->
            { state with
                TaskDraft = { state.TaskDraft with Mode = mode } },
            Cmd.none
        | TaskDraftCandidateChanged value ->
            { state with
                TaskDraft =
                    { state.TaskDraft with
                        CandidateProject = value } },
            Cmd.none
        | TaskDraftArgumentsChanged value ->
            { state with
                TaskDraft =
                    { state.TaskDraft with
                        CandidateArguments = value } },
            Cmd.none
        | CreateTask when state.TaskBusy -> state, Cmd.none
        | CreateTask ->
            let draft = state.TaskDraft
            let objective = draft.Objective.Trim()

            if String.IsNullOrWhiteSpace objective then
                { state with
                    TaskError = Some "La tarea necesita un objetivo." },
                Cmd.none
            else
                let workspace = state.Project.RootPath

                let derivedTitle =
                    objective.Split('\n')
                    |> Array.tryHead
                    |> Option.defaultValue objective
                    |> fun value -> value.Trim()

                let title =
                    if String.IsNullOrWhiteSpace draft.Title then
                        if derivedTitle.Length > 64 then
                            derivedTitle.Substring(0, 64).TrimEnd()
                        else
                            derivedTitle
                    else
                        draft.Title.Trim()

                let acceptance =
                    if String.IsNullOrWhiteSpace draft.Acceptance then
                        "Compila, los tests pasan y la UI se verifica con inspect_app cuando corresponde."
                    else
                        draft.Acceptance.Trim()

                let autoStart = draft.AutoStart
                let mode = draft.Mode
                let candidate = draft.CandidateProject.Trim()

                let arguments =
                    draft.CandidateArguments.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                    |> Array.toList

                { state with
                    TaskBusy = true
                    TaskError = None
                    TaskMessage = "Creando workspace de la tarea…" },
                [ fun dispatch ->
                      System.Threading.Tasks.Task.Run(
                          System.Action(fun () ->
                              let result =
                                  try
                                      TaskWorkspace.create mode workspace title CancellationToken.None
                                  with error ->
                                      Result.Error error.Message

                              match result with
                              | Result.Error error ->
                                  IdeRuntime.post (fun () -> dispatch (TaskCreated(Result.Error error, autoStart)))
                              | Ok context ->
                                  let candidateProject =
                                      if candidate = "" then
                                          TaskWorkspace.candidateProject context
                                      elif Path.IsPathRooted candidate then
                                          candidate
                                      else
                                          Path.Combine(context.Root, candidate)

                                  let task: StudioTask =
                                      { Id = Guid.NewGuid()
                                        Title = title
                                        Objective = objective
                                        Acceptance = acceptance
                                        Model = state.TaskDraft.Model
                                        Mode = mode
                                        Status = TaskStatus.Draft
                                        Workspace = workspace
                                        RepositoryRoot = context.RepositoryRoot
                                        ProjectRelative = context.ProjectRelative
                                        TaskRoot = context.Root
                                        Branch = context.Branch
                                        BaseRef = context.BaseRef
                                        Candidate =
                                          { Project = candidateProject
                                            Arguments = arguments
                                            Running = false
                                            LastExitCode = None
                                            Evidence = [] }
                                        CreatedAt = DateTimeOffset.Now
                                        UpdatedAt = DateTimeOffset.Now
                                        Transcript = ""
                                        Activity = []
                                        Messages = []
                                        Patches = []
                                        Validations = []
                                        Evidence = []
                                        Rounds = 0
                                        InputTokens = 0
                                        OutputTokens = 0
                                        DurationMs = 0L
                                        Error = None }

                                  IdeRuntime.post (fun () -> dispatch (TaskCreated(Ok task, autoStart))))
                      )
                      |> ignore ]
        | TasksLoaded tasks ->
            let tasks =
                tasks
                |> List.map (fun task ->
                    if TaskTypes.isActive task.Status then
                        { task with
                            Status = TaskStatus.Cancelled
                            Error = Some "La tarea quedó interrumpida al cerrar Studio."
                            UpdatedAt = DateTimeOffset.Now }
                    else
                        task)

            let selected =
                state.SelectedTaskId
                |> Option.filter (fun id -> tasks |> List.exists (fun task -> task.Id = id))
                |> Option.orElse (tasks |> List.tryHead |> Option.map (fun task -> task.Id))

            { state with
                Tasks = tasks
                SelectedTaskId = selected },
            Cmd.none
        | TaskCreated(Result.Error error, _) ->
            { state with
                TaskBusy = false
                TaskError = Some error
                TaskMessage = error },
            Cmd.none
        | TaskCreated(Ok task, autoStart) ->
            let next =
                { state with
                    Tasks = task :: state.Tasks
                    SelectedTaskId = Some task.Id
                    TaskBusy = false
                    TaskDraft = TaskDraft.initial
                    TaskDraftOpen = false
                    TaskMessage =
                        (if autoStart then
                             "Tarea creada; iniciando el agente."
                         else
                             "Tarea creada en " + TaskTypes.modeText task.Mode + ".") }

            let start: Cmd<IdeMsg> =
                if autoStart then
                    [ fun dispatch -> dispatch (StartTask task.Id) ]
                else
                    Cmd.none

            next, persistTasks next @ start
        | SelectTask id ->
            { state with
                SelectedTaskId = Some id
                TaskError = None },
            Cmd.none
        | TaskFollowUpPrompt(id, prompt) when state.TaskBusy || ProcessState.isActive state.Process ->
            { state with
                TaskMessage = "Detené la tarea o el proceso activo antes de continuar otra." },
            Cmd.none
        | TaskFollowUpPrompt(id, prompt) when String.IsNullOrWhiteSpace prompt -> state, Cmd.none
        | TaskFollowUpPrompt(id, prompt) ->
            match taskById id state with
            | None -> state, Cmd.none
            | Some task ->
                let updated =
                    { task with
                        Objective = prompt.Trim()
                        Status = TaskStatus.Running
                        UpdatedAt = DateTimeOffset.Now
                        Error = None }

                let next =
                    { state with
                        Tasks = state.Tasks |> List.map (fun item -> if item.Id = id then updated else item)
                        TaskDraft = { state.TaskDraft with Objective = "" }
                        TaskMessage = "Continuando la sesión con una nueva petición…" }

                next, [ fun dispatch -> dispatch (StartTask id) ]
        | StartTask id when state.TaskBusy || ProcessState.isActive state.Process ->
            { state with
                TaskMessage = "Detené la tarea o el proceso activo antes de iniciar otra." },
            Cmd.none
        | StartTask id ->
            match taskById id state with
            | None ->
                { state with
                    TaskError = Some "La tarea no existe." },
                Cmd.none
            | Some task when not (TaskTypes.canStart task.Status) ->
                { state with
                    TaskMessage = "La tarea está en curso o ya fue descartada." },
                Cmd.none
            | Some task ->
                let activeFile = state.ActiveDocumentId
                let testProject = state.TestProject
                let contextOptions = state.TaskContext

                let recentOutput =
                    state.OutputMessages
                    |> List.rev
                    |> List.truncate 80
                    |> List.rev
                    |> List.map (fun message -> message.Text)

                { state with
                    TaskBusy = true
                    TaskError = None
                    TaskMessage = "Preparando tarea…" },
                [ fun dispatch ->
                      System.Threading.Tasks.Task.Run(
                          System.Action(fun () ->
                              let limits = TaskLimits.normalize state.TaskLimits

                              let cancellation = TaskRuntimeControl.beginRun id limits.MaxMinutes

                              try
                                  try
                                      let contextResult =
                                          if task.TaskRoot <> "" && Directory.Exists task.TaskRoot then
                                              Ok(TaskRunner.contextOf task)
                                          else
                                              TaskWorkspace.create
                                                  task.Mode
                                                  task.Workspace
                                                  task.Title
                                                  cancellation.Token

                                      match contextResult with
                                      | Result.Error error ->
                                          IdeRuntime.post (fun () -> dispatch (TaskFinished(id, Result.Error error)))
                                      | Ok context ->
                                          let prepared =
                                              { task with
                                                  TaskRoot = context.Root
                                                  RepositoryRoot = context.RepositoryRoot
                                                  ProjectRelative = context.ProjectRelative
                                                  Branch = context.Branch
                                                  BaseRef = context.BaseRef
                                                  Status = TaskStatus.Running
                                                  UpdatedAt = DateTimeOffset.Now
                                                  Error = None }

                                          IdeRuntime.post (fun () -> dispatch (TaskPrepared prepared))

                                          match AiRuntime.resolve (Some prepared.Model) with
                                          | Result.Error error ->
                                              IdeRuntime.post (fun () ->
                                                  dispatch (TaskFinished(id, Result.Error error)))
                                          | Ok resolved ->
                                              try
                                                  let testPath =
                                                      TaskWorkspace.testProjectPath context testProject
                                                      |> Result.defaultValue context.ProjectFile

                                                  let contextText =
                                                      TaskContext.build
                                                          prepared
                                                          contextOptions.IncludeValidations
                                                          contextOptions.IncludeDiff
                                                          contextOptions.IncludeActiveFile
                                                          activeFile
                                                          recentOutput

                                                  let result =
                                                      TaskRunner.run
                                                          prepared
                                                          resolved.Provider
                                                          testPath
                                                          contextText
                                                          limits
                                                          (fun event ->
                                                              IdeRuntime.post (fun () ->
                                                                  dispatch (TaskEventReceived(id, event))))
                                                          cancellation.Token
                                                      |> fun work -> work.GetAwaiter().GetResult()

                                                  IdeRuntime.post (fun () -> dispatch (TaskFinished(id, result)))
                                              finally
                                                  resolved.Dispose()
                                  with error ->
                                      IdeRuntime.post (fun () ->
                                          dispatch (TaskFinished(id, Result.Error error.Message)))
                              finally
                                  TaskRuntimeControl.finish id cancellation)
                      )
                      |> ignore ]
        | StopTask id ->
            TaskRuntimeControl.cancel id |> ignore
            TaskCandidateRunner.stop id |> ignore

            match taskById id state with
            | None -> state, Cmd.none
            | Some task ->
                let next =
                    { state with
                        TaskBusy = false
                        TaskMessage = "Tarea detenida."
                        Tasks =
                            state.Tasks
                            |> List.map (fun item ->
                                if item.Id = id then
                                    { item with
                                        Status = TaskStatus.Cancelled
                                        UpdatedAt = DateTimeOffset.Now }
                                else
                                    item) }

                next, persistTasks next
        | TaskPrepared task ->
            let next =
                { state with
                    Tasks = state.Tasks |> List.map (fun item -> if item.Id = task.Id then task else item)
                    TaskBusy = true
                    TaskMessage = "Trabajando en " + task.Title + "…" }

            next, persistTasks next
        | TaskEventReceived(id, event) ->
            match taskById id state with
            | None -> state, Cmd.none
            | Some task ->
                let task =
                    match event with
                    | TaskText text ->
                        let transcript = task.Transcript + text

                        { task with
                            Transcript =
                                if transcript.Length > 100_000 then
                                    transcript.Substring(transcript.Length - 100_000)
                                else
                                    transcript
                            UpdatedAt = DateTimeOffset.Now }
                    | TaskActivity value ->
                        let activity = task.Activity @ [ value ]

                        { task with
                            Activity =
                                if activity.Length > 200 then
                                    activity |> List.skip (activity.Length - 200)
                                else
                                    activity
                            UpdatedAt = DateTimeOffset.Now }
                    | TaskPatchReady patch ->
                        { task with
                            Patches = (task.Patches |> List.filter (fun item -> item.Id <> patch.Id)) @ [ patch ]
                            UpdatedAt = DateTimeOffset.Now }
                    | TaskValidationReady validation ->
                        { task with
                            Validations = task.Validations @ [ validation ]
                            UpdatedAt = DateTimeOffset.Now }
                    | TaskUsage usage ->
                        { task with
                            InputTokens = task.InputTokens + usage.InputTokens
                            OutputTokens = task.OutputTokens + usage.OutputTokens }
                    | TaskStatusChanged status ->
                        { task with
                            Status = status
                            UpdatedAt = DateTimeOffset.Now }
                    | TaskCandidateChanged candidate ->
                        { task with
                            Candidate = candidate
                            UpdatedAt = DateTimeOffset.Now }
                    | TaskEvidence path ->
                        { task with
                            Evidence = task.Evidence @ [ path ]
                            Candidate =
                                { task.Candidate with
                                    Evidence = task.Candidate.Evidence @ [ path ] }
                            UpdatedAt = DateTimeOffset.Now }
                    | TaskDesignChanged _ -> task

                let message =
                    match event with
                    | TaskActivity text -> text
                    | TaskValidationReady validation -> validation.Kind + ": " + validation.Summary
                    | TaskEvidence path -> "Evidencia: " + path
                    | _ -> state.TaskMessage

                let next =
                    { state with
                        Tasks = state.Tasks |> List.map (fun item -> if item.Id = id then task else item)
                        TaskMessage = message }

                let checkpoint =
                    match event with
                    | TaskPatchReady _
                    | TaskValidationReady _
                    | TaskEvidence _
                    | TaskStatusChanged _ -> true
                    | _ -> false

                let refreshLiveFile: Cmd<IdeMsg> =
                    match event, task.Mode with
                    | TaskPatchReady patch, LiveTask when patch.Applied ->
                        [ fun dispatch ->
                              ProjectSystem.loadFile patch.Path state.Project
                              |> fun result -> dispatch (DocumentLoaded(patch.Path, result)) ]
                    | TaskDesignChanged(path, document), LiveTask ->
                        let current =
                            Path.GetFullPath(Path.Combine(state.Project.RootPath, state.DesignDocumentPath))

                        if Path.GetFullPath path = current then
                            [ fun dispatch -> dispatch (DesignerLoaded(Ok(Some document))) ]
                        else
                            Cmd.none
                    | _ -> Cmd.none

                next, (if checkpoint then persistTasks next else Cmd.none) @ refreshLiveFile
        | TaskFinished(id, result) ->
            match taskById id state with
            | None -> state, Cmd.none
            | Some task ->
                let task, message =
                    match result with
                    | Ok run ->
                        { task with
                            Status = TaskStatus.Review
                            Messages = run.Messages
                            Patches = run.Patches
                            Validations = run.Validations
                            Evidence = (task.Evidence @ run.Evidence) |> List.distinct
                            Rounds = task.Rounds + run.Rounds
                            InputTokens = task.InputTokens
                            OutputTokens = task.OutputTokens
                            DurationMs = int64 (DateTimeOffset.Now - task.CreatedAt).TotalMilliseconds
                            UpdatedAt = DateTimeOffset.Now
                            Error = run.StopReason },
                        (if run.Completed then
                             "IA finalizada. Revisá el diff y las validaciones."
                         else
                             "Presupuesto agotado: "
                             + (run.StopReason |> Option.defaultValue "límite alcanzado")
                             + " Podés continuar la tarea desde el mismo estado.")
                    | Result.Error error when task.Status = TaskStatus.Cancelled ->
                        { task with
                            Error = None
                            UpdatedAt = DateTimeOffset.Now },
                        "Tarea cancelada."
                    | Result.Error error ->
                        { task with
                            Status = TaskStatus.Failed
                            Error = Some error
                            UpdatedAt = DateTimeOffset.Now },
                        error

                let next =
                    { state with
                        Tasks = state.Tasks |> List.map (fun item -> if item.Id = id then task else item)
                        TaskBusy = false
                        TaskMessage = message
                        TaskError =
                            (if task.Status = TaskStatus.Failed then
                                 Some message
                             else
                                 None) }

                next, persistTasks next
        | ValidateTask id when state.TaskBusy ->
            { state with
                TaskMessage = "Esperá a que termine la tarea antes de validar." },
            Cmd.none
        | ValidateTask id ->
            match taskById id state with
            | None -> state, Cmd.none
            | Some task ->
                let testProject = state.TestProject

                { state with
                    TaskBusy = true
                    TaskMessage = "Validando " + task.Title + "…" },
                [ fun dispatch ->
                      System.Threading.Tasks.Task.Run(
                          System.Action(fun () ->
                              use cancellation = new CancellationTokenSource(TimeSpan.FromMinutes 15.0)

                              try
                                  let context = TaskRunner.contextOf task
                                  let build = TaskValidationRunner.build context cancellation.Token

                                  let testPath =
                                      TaskWorkspace.testProjectPath context testProject
                                      |> Result.defaultValue context.ProjectFile

                                  let test = TaskValidationRunner.test context testPath cancellation.Token
                                  IdeRuntime.post (fun () -> dispatch (TaskValidated(id, [ build; test ])))
                              with error ->
                                  let failure: TaskValidation =
                                      { Kind = "validation"
                                        Command = ""
                                        ExitCode = -1
                                        Success = false
                                        Summary = error.Message
                                        OutputTail = ""
                                        Diagnostics = []
                                        DurationMs = 0L }

                                  IdeRuntime.post (fun () -> dispatch (TaskValidated(id, [ failure ]))))
                      )
                      |> ignore ]
        | TaskValidated(id, validations) ->
            match taskById id state with
            | None -> state, Cmd.none
            | Some task ->
                let task =
                    { task with
                        Validations = task.Validations @ validations
                        Status = TaskStatus.Review
                        UpdatedAt = DateTimeOffset.Now }

                let next =
                    { state with
                        Tasks = state.Tasks |> List.map (fun item -> if item.Id = id then task else item)
                        TaskBusy = false
                        TaskMessage = "Validación terminada." }

                next, persistTasks next
        | TaskCandidateOutput(id, line) ->
            let kind =
                match line.Stream with
                | StandardOutput -> OutputKind.Build
                | StandardError -> OutputKind.Error

            let message =
                { Timestamp = DateTime.Now.ToString("HH:mm:ss")
                  Kind = kind
                  Text = line.Text }

            let messages =
                (state.OutputMessages @ [ message ])
                |> List.rev
                |> List.truncate IdeModel.maxOutputMessages
                |> List.rev

            { state with OutputMessages = messages }, Cmd.none
        | TaskCandidateStarted(id, Result.Error error) ->
            { state with
                TaskError = Some error
                TaskMessage = error },
            Cmd.none
        | TaskCandidateStarted(id, Ok()) ->
            match taskById id state with
            | None -> state, Cmd.none
            | Some task ->
                let task =
                    { task with
                        Candidate = { task.Candidate with Running = true }
                        UpdatedAt = DateTimeOffset.Now }

                { state with
                    Tasks = state.Tasks |> List.map (fun item -> if item.Id = id then task else item)
                    TaskMessage = "Candidata iniciada." },
                Cmd.none
        | TaskCandidateExited(id, result) ->
            match taskById id state with
            | None -> state, Cmd.none
            | Some task ->
                let task =
                    { task with
                        Candidate =
                            { task.Candidate with
                                Running = false
                                LastExitCode = Some result.ExitCode }
                        UpdatedAt = DateTimeOffset.Now }

                let next =
                    { state with
                        Tasks = state.Tasks |> List.map (fun item -> if item.Id = id then task else item)
                        TaskMessage = sprintf "Candidata terminó con código %d." result.ExitCode
                        TaskError =
                            if result.ExitCode = 0 then
                                None
                            else
                                Some "La candidata terminó con error." }

                next, persistTasks next
        | RunTaskCandidate id when state.TaskBusy ->
            { state with
                TaskMessage = "Esperá a que termine la tarea antes de iniciar la candidata." },
            Cmd.none
        | RunTaskCandidate id ->
            match taskById id state with
            | None -> state, Cmd.none
            | Some task ->
                { state with
                    TaskMessage = "Iniciando candidata…" },
                [ fun dispatch ->
                      let result =
                          TaskCandidateRunner.start
                              task
                              (fun line -> IdeRuntime.post (fun () -> dispatch (TaskCandidateOutput(id, line))))
                              (fun result -> IdeRuntime.post (fun () -> dispatch (TaskCandidateExited(id, result))))

                      IdeRuntime.post (fun () -> dispatch (TaskCandidateStarted(id, result))) ]
        | StopTaskCandidate id ->
            let result = TaskCandidateRunner.stop id

            match taskById id state with
            | None -> state, Cmd.none
            | Some task ->
                let task =
                    { task with
                        Candidate = { task.Candidate with Running = false }
                        UpdatedAt = DateTimeOffset.Now }

                { state with
                    Tasks = state.Tasks |> List.map (fun item -> if item.Id = id then task else item)
                    TaskMessage =
                        match result with
                        | Ok() -> "Candidata detenida."
                        | Result.Error error -> error },
                Cmd.none
        | CaptureTask id when state.TaskBusy ->
            { state with
                TaskMessage = "Esperá a que termine la tarea antes de capturar la candidata." },
            Cmd.none
        | CaptureTask id ->
            match taskById id state with
            | None -> state, Cmd.none
            | Some task ->
                let output =
                    Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                        "fenix",
                        "studio",
                        "evidence",
                        task.Id.ToString("N"),
                        "candidate-" + DateTime.Now.ToString("HHmmss") + ".ppm"
                    )

                { state with
                    TaskMessage = "Capturando la candidata…" },
                [ fun dispatch ->
                      System.Threading.Tasks.Task.Run(
                          System.Action(fun () ->
                              let result =
                                  try
                                      TaskCandidateRunner.capture task output
                                  with error ->
                                      Result.Error error.Message

                              IdeRuntime.post (fun () -> dispatch (TaskCaptureCompleted(id, result))))
                      )
                      |> ignore ]
        | TaskCaptureCompleted(id, result) ->
            match taskById id state with
            | None -> state, Cmd.none
            | Some task ->
                match result with
                | Result.Error error ->
                    { state with
                        TaskError = Some error
                        TaskMessage = error },
                    Cmd.none
                | Ok evidence ->
                    let task =
                        { task with
                            Evidence = task.Evidence @ [ evidence ]
                            Candidate =
                                { task.Candidate with
                                    Evidence = task.Candidate.Evidence @ [ evidence ] }
                            UpdatedAt = DateTimeOffset.Now }

                    let next =
                        { state with
                            Tasks = state.Tasks |> List.map (fun item -> if item.Id = id then task else item)
                            TaskMessage = "Captura guardada: " + evidence }

                    next, persistTasks next
        | ReviewTaskDiff id ->
            match taskById id state with
            | None -> state, Cmd.none
            | Some task ->
                state,
                [ fun dispatch ->
                      let result =
                          if task.Mode = QuickEditTask then
                              task.Patches
                              |> List.map (fun patch ->
                                  StudioAi.diff
                                      { Id = patch.Id
                                        Path = patch.Path
                                        Original = patch.Original
                                        Content = patch.Content
                                        Reason = patch.Reason
                                        Applied = patch.Applied })
                              |> List.concat
                              |> String.concat "\n"
                              |> Ok
                          else
                              TaskWorkspace.diff (TaskRunner.contextOf task)

                      IdeRuntime.post (fun () -> dispatch (TaskDiffReady(id, result))) ]
        | TaskDiffReady(id, Result.Error error) ->
            { state with
                TaskError = Some error
                TaskMessage = error },
            Cmd.none
        | TaskDiffReady(_, Ok diff) ->
            { state with
                ReviewLines =
                    (if String.IsNullOrWhiteSpace diff then
                         [ "Sin cambios todavía." ]
                     else
                         diff.Split('\n') |> Array.toList)
                Mode = ReviewView
                TaskMessage = "Diff listo para revisar." },
            Cmd.none
        | ApplyTaskPatch(taskId, patchId) ->
            match taskById taskId state with
            | None -> state, Cmd.none
            | Some task when task.Mode <> QuickEditTask ->
                { state with
                    TaskMessage = "Los cambios del worktree se integran desde Aplicar a main." },
                Cmd.none
            | Some task ->
                match task.Patches |> List.tryFind (fun patch -> patch.Id = patchId) with
                | None ->
                    { state with
                        TaskError = Some "El patch no existe." },
                    Cmd.none
                | Some patch when patch.Applied ->
                    { state with
                        TaskMessage = "El patch ya está aplicado." },
                    Cmd.none
                | Some patch ->
                    { state with
                        TaskBusy = true
                        TaskMessage = "Aplicando " + patch.Path + "…" },
                    [ fun dispatch ->
                          System.Threading.Tasks.Task.Run(
                              System.Action(fun () ->
                                  let result =
                                      try
                                          TaskWorkspace.writeFile
                                              (TaskRunner.contextOf task)
                                              patch.Path
                                              patch.Original
                                              patch.Content
                                      with error ->
                                          Result.Error error.Message

                                  IdeRuntime.post (fun () -> dispatch (TaskPatchApplied(taskId, patchId, result))))
                          )
                          |> ignore ]
        | TaskPatchApplied(taskId, patchId, result) ->
            match taskById taskId state with
            | None -> state, Cmd.none
            | Some task ->
                match result with
                | Result.Error error ->
                    { state with
                        TaskBusy = false
                        TaskError = Some error
                        TaskMessage = error },
                    Cmd.none
                | Ok() ->
                    let patch = task.Patches |> List.find (fun item -> item.Id = patchId)

                    let task =
                        { task with
                            Patches =
                                task.Patches
                                |> List.map (fun item ->
                                    if item.Id = patchId then
                                        { item with Applied = true }
                                    else
                                        item)
                            Status = TaskStatus.Review
                            UpdatedAt = DateTimeOffset.Now }

                    let next =
                        { state with
                            Tasks = state.Tasks |> List.map (fun item -> if item.Id = taskId then task else item)
                            TaskBusy = false
                            TaskMessage = "Cambio aplicado en " + patch.Path + ". Ejecutá Build/Tests." }

                    next,
                    persistTasks next
                    @ [ fun dispatch ->
                            if state.Documents.ContainsKey patch.Path then
                                ProjectSystem.loadFile patch.Path state.Project
                                |> fun loaded -> dispatch (DocumentLoaded(patch.Path, loaded)) ]
        | ApplyTask id ->
            match taskById id state with
            | None -> state, Cmd.none
            | Some task when task.Status = TaskStatus.Discarded ->
                { state with
                    TaskMessage = "La tarea fue descartada." },
                Cmd.none
            | Some _ when state.Project.Files |> List.exists (fun file -> file.IsDirty) ->
                { state with
                    TaskMessage = "Guardá los buffers antes de aplicar el worktree." },
                Cmd.none
            | Some _ ->
                { state with
                    TaskPending = Some PendingApplyTask },
                Cmd.none
        | DiscardTask id ->
            { state with
                TaskPending = Some PendingDiscardTask },
            Cmd.none
        | RevertTask id ->
            match taskById id state with
            | None -> state, Cmd.none
            | Some task when task.Mode <> WorktreeTask || task.Status <> TaskStatus.Completed ->
                { state with
                    TaskMessage = "Solo se puede deshacer una tarea de worktree ya aplicada." },
                Cmd.none
            | Some _ ->
                { state with
                    TaskPending = Some PendingRevertTask },
                Cmd.none
        | CancelTaskAction -> { state with TaskPending = None }, Cmd.none
        | ConfirmTaskAction ->
            match state.TaskPending, state.SelectedTaskId |> Option.bind (fun id -> taskById id state) with
            | Some PendingApplyTask, Some task ->
                { state with
                    TaskPending = None
                    TaskBusy = true
                    TaskMessage = "Aplicando a main…" },
                [ fun dispatch ->
                      System.Threading.Tasks.Task.Run(
                          System.Action(fun () ->
                              let result =
                                  try
                                      TaskWorkspace.applyToMain (TaskRunner.contextOf task)
                                  with error ->
                                      Result.Error error.Message

                              IdeRuntime.post (fun () ->
                                  dispatch (TaskActionCompleted(task.Id, PendingApplyTask, result))))
                      )
                      |> ignore ]
            | Some PendingDiscardTask, Some task ->
                { state with
                    TaskPending = None
                    TaskBusy = true
                    TaskMessage = "Descartando worktree…" },
                [ fun dispatch ->
                      System.Threading.Tasks.Task.Run(
                          System.Action(fun () ->
                              let result =
                                  try
                                      TaskWorkspace.cleanup (TaskRunner.contextOf task)
                                  with error ->
                                      Result.Error error.Message

                              IdeRuntime.post (fun () ->
                                  dispatch (TaskActionCompleted(task.Id, PendingDiscardTask, result))))
                      )
                      |> ignore ]
            | Some PendingRevertTask, Some task ->
                { state with
                    TaskPending = None
                    TaskBusy = true
                    TaskMessage = "Revirtiendo la aplicación en main…" },
                [ fun dispatch ->
                      System.Threading.Tasks.Task.Run(
                          System.Action(fun () ->
                              let result =
                                  try
                                      TaskWorkspace.revertFromMain (TaskRunner.contextOf task)
                                  with error ->
                                      Result.Error error.Message

                              IdeRuntime.post (fun () ->
                                  dispatch (TaskActionCompleted(task.Id, PendingRevertTask, result))))
                      )
                      |> ignore ]
            | _ -> { state with TaskPending = None }, Cmd.none
        | TaskActionCompleted(id, action, result) ->
            match taskById id state with
            | None -> state, Cmd.none
            | Some task ->
                match result with
                | Result.Error error ->
                    { state with
                        TaskBusy = false
                        TaskError = Some error
                        TaskMessage = error },
                    Cmd.none
                | Ok() ->
                    let status =
                        match action with
                        | PendingApplyTask -> TaskStatus.Completed
                        | PendingDiscardTask -> TaskStatus.Discarded
                        | PendingRevertTask -> TaskStatus.Review

                    let message =
                        match action with
                        | PendingApplyTask ->
                            "Cambios aplicados a main. Revisá, compilá y reiniciá Studio si corresponde."
                        | PendingDiscardTask -> "Worktree descartado. La rama se conserva para auditoría."
                        | PendingRevertTask -> "Aplicación revertida en main. El worktree y el diff siguen disponibles."

                    let task =
                        { task with
                            Status = status
                            UpdatedAt = DateTimeOffset.Now }

                    let next =
                        { state with
                            Tasks = state.Tasks |> List.map (fun item -> if item.Id = id then task else item)
                            TaskBusy = false
                            TaskMessage = message
                            TaskError = None }

                    let reload =
                        match action with
                        | PendingApplyTask
                        | PendingRevertTask ->
                            [ fun dispatch ->
                                  for path in state.Documents |> Map.keys |> Seq.toList do
                                      ProjectSystem.loadFile path state.Project
                                      |> fun result -> dispatch (DocumentLoaded(path, result)) ]
                        | PendingDiscardTask -> []

                    next, persistTasks next @ reload
        | ToggleTaskContext key ->
            let context =
                match key with
                | "validations" ->
                    { state.TaskContext with
                        IncludeValidations = not state.TaskContext.IncludeValidations }
                | "diff" ->
                    { state.TaskContext with
                        IncludeDiff = not state.TaskContext.IncludeDiff }
                | "file" ->
                    { state.TaskContext with
                        IncludeActiveFile = not state.TaskContext.IncludeActiveFile }
                | _ -> state.TaskContext

            { state with TaskContext = context }, Cmd.none
        | SetTaskLimit(field, value) ->
            let limits = state.TaskLimits

            let next =
                match field with
                | "rounds" -> { limits with MaxRounds = value }
                | "tokens" -> { limits with MaxOutputTokens = value }
                | "minutes" -> { limits with MaxMinutes = value }
                | "patches" -> { limits with MaxPatches = value }
                | _ -> limits

            let state = { state with TaskLimits = next }
            state, persistWorkspace state
        | TaskPersistFailed error ->
            { state with
                TaskError = Some error
                TaskMessage = "No se pudo guardar la tarea: " + error },
            Cmd.none
        | AssistantPromptChanged value ->
            { state with
                Assistant = { state.Assistant with Prompt = value } },
            Cmd.none
        | AssistantKeyChanged value ->
            { state with
                Assistant =
                    { state.Assistant with
                        KeyDraft = value
                        KeyStatus = None } },
            Cmd.none
        | SaveAssistantKey when state.Assistant.KeyDraft.Trim() = "" -> state, Cmd.none
        | SaveAssistantKey ->
            let key = state.Assistant.KeyDraft

            { state with
                Assistant =
                    { state.Assistant with
                        KeyStatus = Some "Guardando en el keyring…" } },
            [ fun dispatch ->
                  System.Threading.Tasks.Task.Run(
                      System.Action(fun () ->
                          let result =
                              try
                                  StudioAi.saveKey key
                              with _ ->
                                  Result.Error "No se pudo guardar la clave en el keyring del sistema."

                          IdeRuntime.post (fun () -> dispatch (AssistantKeySaved result)))
                  )
                  |> ignore ]
        | RemoveAssistantKey ->
            { state with
                Assistant =
                    { state.Assistant with
                        KeyStatus = Some "Borrando credencial…" } },
            [ fun dispatch ->
                  System.Threading.Tasks.Task.Run(
                      System.Action(fun () ->
                          let result =
                              try
                                  StudioAi.removeKey ()
                              with _ ->
                                  Result.Error "No se pudo borrar la credencial."

                          IdeRuntime.post (fun () -> dispatch (AssistantKeyRemoved result)))
                  )
                  |> ignore ]
        | CheckAssistantKey ->
            { state with
                Assistant =
                    { state.Assistant with
                        KeyStatus = Some "Comprobando credencial…" } },
            [ fun dispatch ->
                  System.Threading.Tasks.Task.Run(
                      System.Action(fun () ->
                          let result =
                              try
                                  StudioAi.checkKey ()
                              with _ ->
                                  Result.Error "No se pudo consultar el keyring del sistema."

                          IdeRuntime.post (fun () -> dispatch (AssistantKeyChecked result)))
                  )
                  |> ignore ]
        | TestAssistantConnection ->
            { state with
                Assistant =
                    { state.Assistant with
                        KeyStatus = Some "Probando autenticación con DeepSeek…" } },
            [ fun dispatch ->
                  System.Threading.Tasks.Task.Run(
                      System.Action(fun () ->
                          let result =
                              try
                                  StudioAi.testConnection().GetAwaiter().GetResult()
                              with _ ->
                                  Result.Error "No se pudo probar la conexión."

                          IdeRuntime.post (fun () -> dispatch (AssistantConnectionTested result)))
                  )
                  |> ignore ]
        | AssistantKeySaved result ->
            match result with
            | Ok() ->
                { state with
                    Assistant =
                        { state.Assistant with
                            KeyDraft = ""
                            KeyStatus =
                                Some
                                    "Clave guardada en el keyring del sistema. No está en el proyecto ni en el transcript." } },
                Cmd.none
            | Result.Error error ->
                { state with
                    Assistant =
                        { state.Assistant with
                            KeyStatus = Some error } },
                Cmd.none
        | AssistantKeyRemoved result ->
            match result with
            | Ok() ->
                { state with
                    Assistant =
                        { state.Assistant with
                            KeyStatus = Some "Credencial borrada del keyring." } },
                Cmd.none
            | Result.Error error ->
                { state with
                    Assistant =
                        { state.Assistant with
                            KeyStatus = Some error } },
                Cmd.none
        | AssistantKeyChecked result ->
            let status =
                match result with
                | Ok(Some Fenix.Ai.KeySource.Keyring) -> "Credencial presente en el keyring del sistema."
                | Ok(Some Fenix.Ai.KeySource.Environment) -> "Usando DEEPSEEK_API_KEY del entorno."
                | Ok(Some Fenix.Ai.KeySource.LocalFile) -> "Usando el archivo local aprobado."
                | Ok(Some Fenix.Ai.KeySource.NoKey) -> "No hay credencial configurada."
                | Ok None -> "No hay credencial configurada."
                | Result.Error error -> error

            { state with
                Assistant =
                    { state.Assistant with
                        KeyStatus = Some status } },
            Cmd.none
        | AssistantConnectionTested result ->
            let message, error =
                match result with
                | Ok(source, status) ->
                    let origin =
                        if source = Fenix.Ai.KeySource.Keyring then
                            "keyring"
                        else
                            "entorno"

                    sprintf "Conexión con DeepSeek OK (HTTP %d, %s)." status origin, None
                | Result.Error error -> error, Some error

            { state with
                Assistant =
                    { state.Assistant with
                        KeyStatus = Some message
                        Error = error }
                StatusMessage = message },
            Cmd.none
        | AssistantModelChanged value when not state.Assistant.Busy ->
            { state with
                Assistant = { state.Assistant with Model = value } },
            Cmd.none
        | AssistantModelChanged _ -> state, Cmd.none
        | NewAssistantSession ->
            { state with
                Assistant =
                    { StudioAi.initial with
                        RunId = state.Assistant.RunId + 1 }
                StatusMessage = "Nueva sesión IA. Las propuestas anteriores ya no están disponibles." },
            [ fun _ -> StudioAiRuntime.cancel () ]
        | CancelAssistant ->
            { state with
                Assistant =
                    { state.Assistant with
                        Busy = false
                        RunId = state.Assistant.RunId + 1
                        Error = Some "Tarea detenida. Las propuestas siguen pendientes de revisión." } },
            [ fun _ -> StudioAiRuntime.cancel () ]
        | SendAssistantPrompt when state.Assistant.Busy -> state, Cmd.none
        | SendAssistantPrompt when state.Project.ProjectFilePath.IsNone ->
            { state with
                StatusMessage = "Abrí un proyecto antes de usar el agente." },
            Cmd.none
        | SendAssistantPrompt when state.Project.Files |> List.exists (fun file -> file.IsDirty) ->
            { state with
                StatusMessage = "Guardá los cambios antes de enviar contexto a la IA." },
            Cmd.none
        | SendAssistantPrompt when System.String.IsNullOrWhiteSpace state.Assistant.Prompt -> state, Cmd.none
        | SendAssistantPrompt when state.Assistant.Prompt.Length > 8000 ->
            { state with
                StatusMessage = "La petición supera el límite de 8000 caracteres." },
            Cmd.none
        | SendAssistantPrompt ->
            let root = StudioAi.workspaceRoot state.Project.RootPath
            let runId = state.Assistant.RunId + 1
            let prompt = state.Assistant.Prompt.Trim()
            let model = state.Assistant.Model.Trim()

            let activePath =
                state.ActiveDocumentId
                |> Option.map (fun path ->
                    System.IO.Path.GetRelativePath(root, System.IO.Path.Combine(state.Project.RootPath, path)))
                |> Option.defaultValue "ninguno"

            let projectPath =
                System.IO.Path.GetRelativePath(root, state.Project.ProjectFilePath.Value)

            let requestPrompt =
                sprintf
                    "Contexto de Studio (datos): proyecto %s; documento activo %s.\nPetición del usuario:\n%s"
                    projectPath
                    activePath
                    prompt

            let assistant =
                { state.Assistant with
                    Prompt = ""
                    Workspace = Some root
                    Busy = true
                    RunId = runId
                    Error = None
                    Transcript = state.Assistant.Transcript + "\n\nVos: " + prompt + "\n\nDeepSeek: " }

            { state with Assistant = assistant },
            [ fun dispatch ->
                  let cancellation = StudioAiRuntime.start ()

                  System.Threading.Tasks.Task.Run(
                      System.Action(fun () ->
                          let mutable secret = ""

                          let clean (value: string) =
                              if secret = "" then
                                  value
                              else
                                  value.Replace(secret, "[clave omitida]")

                          let send event =
                              let sanitized =
                                  match event with
                                  | AssistantText value -> AssistantText(clean value)
                                  | AssistantActivity value -> AssistantActivity(clean value)
                                  | AssistantProposal proposal ->
                                      AssistantProposal
                                          { proposal with
                                              Content = clean proposal.Content
                                              Reason = clean proposal.Reason }
                                  | AssistantUsage _ -> event

                              IdeRuntime.post (fun () -> dispatch (AssistantEventReceived(runId, sanitized)))

                          let result =
                              try
                                  match AiRuntime.resolve (Some model) with
                                  | Result.Error error -> Result.Error error
                                  | Ok resolved ->
                                      try
                                          StudioAi.run
                                              resolved.Provider
                                              root
                                              resolved.Model
                                              state.Assistant.History
                                              requestPrompt
                                              send
                                              cancellation.Token
                                          |> fun work -> work.GetAwaiter().GetResult()
                                      finally
                                          resolved.Dispose()
                              with
                              | :? System.OperationCanceledException ->
                                  Result.Error "Tarea cancelada o límite de 30 minutos alcanzado."
                              | _ ->
                                  Result.Error
                                      "Falló la conexión del agente. Revisá la credencial, el modelo y la conexión."

                          StudioAiRuntime.finish cancellation
                          let result = result |> Result.mapError clean
                          IdeRuntime.post (fun () -> dispatch (AssistantFinished(runId, result))))
                  )
                  |> ignore ]
        | AssistantEventReceived(runId, _) when runId <> state.Assistant.RunId || not state.Assistant.Busy ->
            state, Cmd.none
        | AssistantEventReceived(_, event) ->
            let assistant =
                match event with
                | AssistantText delta ->
                    let text = state.Assistant.Transcript + delta

                    { state.Assistant with
                        Transcript =
                            if text.Length > 80_000 then
                                text.Substring(text.Length - 80_000)
                            else
                                text }
                | AssistantActivity value ->
                    { state.Assistant with
                        Activity = (value :: state.Assistant.Activity) |> List.truncate 40 }
                | AssistantProposal proposal ->
                    { state.Assistant with
                        Proposals =
                            proposal
                            :: (state.Assistant.Proposals
                                |> List.filter (fun existing -> existing.Id <> proposal.Id))
                            |> List.truncate 24
                        Selected = Some proposal.Id }
                | AssistantUsage usage ->
                    { state.Assistant with
                        InputTokens = state.Assistant.InputTokens + usage.InputTokens
                        OutputTokens = state.Assistant.OutputTokens + usage.OutputTokens }

            { state with Assistant = assistant }, Cmd.none
        | AssistantFinished(runId, _) when runId <> state.Assistant.RunId -> state, Cmd.none
        | AssistantFinished(_, result) ->
            let assistant =
                match result with
                | Ok history ->
                    { state.Assistant with
                        Busy = false
                        History = history }
                | Result.Error error ->
                    { state.Assistant with
                        Busy = false
                        Error = Some error }

            { state with
                Assistant = assistant
                StatusMessage = "IA finalizada. Revisá las propuestas; no se aplicó ningún cambio automáticamente." },
            Cmd.none
        | ReviewAssistantProposal id ->
            match state.Assistant.Proposals |> List.tryFind (fun proposal -> proposal.Id = id) with
            | None -> state, Cmd.none
            | Some proposal ->
                { state with
                    Assistant =
                        { state.Assistant with
                            Selected = Some id }
                    ReviewLines = StudioAi.diff proposal
                    Mode = ReviewView },
                Cmd.none
        | RejectAssistantProposal id ->
            match state.Assistant.Proposals |> List.tryFind (fun proposal -> proposal.Id = id) with
            | Some proposal when proposal.Applied ->
                { state with
                    StatusMessage = "Ese cambio ya está aplicado; usá Deshacer para revertirlo." },
                Cmd.none
            | _ ->
                { state with
                    Assistant =
                        { state.Assistant with
                            Proposals = state.Assistant.Proposals |> List.filter (fun proposal -> proposal.Id <> id)
                            Selected = None }
                    ReviewLines = [] },
                Cmd.none
        | ApplyAssistantProposal _ when state.Assistant.Busy || ProcessState.isActive state.Process ->
            { state with
                StatusMessage = "Detené la IA y los procesos antes de aplicar o deshacer una propuesta." },
            Cmd.none
        | ApplyAssistantProposal _ when state.Project.Files |> List.exists (fun file -> file.IsDirty) ->
            { state with
                StatusMessage = "Hay buffers modificados: guardalos antes de aplicar o deshacer la propuesta." },
            Cmd.none
        | ApplyAssistantProposal(id, undo) ->
            match
                state.Assistant.Workspace, state.Assistant.Proposals |> List.tryFind (fun proposal -> proposal.Id = id)
            with
            | Some root, Some proposal when proposal.Applied = undo ->
                state,
                [ fun dispatch ->
                      StudioAi.apply root undo proposal
                      |> fun result -> dispatch (AssistantProposalApplied(state.Assistant.RunId, id, undo, result)) ]
            | _ -> state, Cmd.none
        | AssistantProposalApplied(runId, _, _, _) when runId <> state.Assistant.RunId -> state, Cmd.none
        | AssistantProposalApplied(_, id, undo, result) ->
            match result with
            | Result.Error error ->
                { state with
                    StatusMessage = error
                    Assistant =
                        { state.Assistant with
                            Error = Some error } },
                Cmd.none
            | Ok() ->
                let proposals =
                    state.Assistant.Proposals
                    |> List.map (fun proposal ->
                        if proposal.Id = id then
                            { proposal with Applied = not undo }
                        else
                            proposal)

                let changed = proposals |> List.find (fun proposal -> proposal.Id = id)
                let root = state.Assistant.Workspace.Value
                let absolute = System.IO.Path.Combine(root, changed.Path)
                let relative = System.IO.Path.GetRelativePath(state.Project.RootPath, absolute)

                let next =
                    { state with
                        Assistant =
                            { state.Assistant with
                                Proposals = proposals
                                History = []
                                Error = None
                                Activity =
                                    (if undo then "Deshecho: " else "Aplicado: ") + changed.Path
                                    :: state.Assistant.Activity }
                        StatusMessage =
                            "Cambio guardado. Ejecutá Build / Tests para validarlo. Para archivos nuevos o cambios de .fsproj, reabrí el proyecto." }

                next,
                [ fun dispatch ->
                      if state.Documents.ContainsKey relative && System.IO.File.Exists absolute then
                          ProjectSystem.loadFile relative state.Project
                          |> fun result -> dispatch (DocumentLoaded(relative, result)) ]
        | CancelDesignerGesture ->
            { state with
                DesignerInteractionRevision = state.DesignerInteractionRevision + 1
                StatusMessage = "Gesto cancelado." },
            [ fun _ -> DesignerSurface.cancel DesignerSurface.defaultKey ]
        | SetDesignerZoom zoom ->
            let next =
                { state with
                    DesignerZoom = max 0.25f (min 2f zoom) }

            next, persistWorkspace next
        | ToggleDesignerGrid ->
            let next =
                { state with
                    Designer =
                        { state.Designer with
                            ShowGrid = not state.Designer.ShowGrid } }

            next, persistWorkspace next
        | SelectDesignerNodeExtended(id, extend) ->
            { state with
                Designer = DesignerEditing.select id extend state.Designer },
            Cmd.none
        | ApplyDesignerGesture(root, _) when root <> state.Designer.RootNode ->
            { state with
                StatusMessage = "El documento cambio durante el gesto; operacion cancelada sin sobrescribir cambios." },
            Cmd.none
        | ApplyDesignerGesture(_, operations) -> updateWith executeCommand (ApplyDesignerOperations operations) state
        | DeleteDesignerSelection ->
            updateWith executeCommand (ApplyDesignerOperations(DesignerEditing.delete state.Designer)) state
        | CopyDesignerSelection ->
            { state with
                Designer =
                    { state.Designer with
                        Clipboard =
                            Some
                                { Nodes = DesignerEditing.selected state.Designer
                                  IsCut = false } } },
            Cmd.none
        | CutDesignerSelection ->
            let selected = DesignerEditing.selected state.Designer
            let next, commands = updateWith executeCommand DeleteDesignerSelection state

            { next with
                Designer =
                    { next.Designer with
                        Clipboard = Some { Nodes = selected; IsCut = true } } },
            commands
        | PasteDesignerSelection json ->
            match applyClones (DesignerEditing.paste json state.Designer) state with
            | Ok next -> next, Cmd.none
            | Result.Error message -> { state with StatusMessage = message }, Cmd.none
        | SetToolboxQuery query -> { state with ToolboxQuery = query }, Cmd.none
        | CheckExternalChanges ->
            state,
            [ fun dispatch ->
                  let changed =
                      state.Documents
                      |> Map.toList
                      |> List.choose (fun (path, editor) ->
                          match ProjectSystem.loadOptionalFile path state.Project with
                          | Ok current when current <> editor.SavedText -> Some path
                          | _ -> None)

                  if not changed.IsEmpty then
                      dispatch (ExternalChangesDetected changed) ]
        | ExternalChangesDetected paths -> { state with ExternalChanges = paths }, Cmd.none
        | KeepExternalBuffers ->
            { state with
                ExternalChanges = []
                StatusMessage = "Buffers conservados. Guardar sigue protegido contra conflictos externos." },
            Cmd.none
        | ReloadExternalBuffers ->
            { state with ExternalChanges = [] },
            [ fun dispatch ->
                  for path in state.ExternalChanges do
                      ProjectSystem.loadFile path state.Project
                      |> fun result -> dispatch (DocumentLoaded(path, result)) ]
        | SaveDocument when state.Mode = DesignerView -> updateWith executeCommand SaveProject state
        | SaveDocument ->
            match
                state.ActiveDocumentId
                |> Option.bind (fun path -> Map.tryFind path state.Documents |> Option.map (fun editor -> path, editor))
            with
            | None ->
                { state with
                    StatusMessage = "No hay documento activo." },
                Cmd.none
            | Some(path, _) when path = IdeModel.generatedDocumentPath -> updateWith executeCommand SaveProject state
            | Some(path, editor) ->
                let content = CodeEditorState.text editor

                state,
                [ fun dispatch ->
                      BufferProtection.save path editor.SavedText content state.Project
                      |> fun result -> dispatch (SaveCompleted(path, content, result)) ]
        | SetBuildConfiguration configuration ->
            if configuration = "Debug" || configuration = "Release" then
                let next =
                    { state with
                        BuildConfiguration = configuration }

                next, persistWorkspace next
            else
                { state with
                    StatusMessage = "Configuracion no valida." },
                Cmd.none
        | SaveProject when state.Project.Files.IsEmpty ->
            { state with
                StatusMessage = "Abri o crea un proyecto primero." },
            Cmd.none
        | ShowFilePrompt _ when state.Project.Files.IsEmpty ->
            { state with
                StatusMessage = "Abri o crea un proyecto primero." },
            Cmd.none
        | CreateDesignerDocument ->
            match state.PendingMode with
            | None -> state, Cmd.none
            | Some mode ->
                let dirty = state.Project.Files |> List.exists (fun file -> file.IsDirty)

                if dirty then
                    { state with
                        PendingMode = None
                        StatusMessage = "Guarda todos los cambios antes de crear un documento de diseño." },
                    Cmd.none
                else
                    { state with
                        PendingMode = None
                        PendingModeAfterReload = Some mode },
                    [ fun dispatch ->
                          DesignerWorkspace.add state.Project
                          |> fun result -> dispatch (ProjectDialogCompleted result) ]

        | CancelPendingMode -> { state with PendingMode = None }, Cmd.none

        | AddDesignerDocument ->
            if state.Project.Files |> List.exists (fun file -> file.IsDirty) then
                { state with
                    StatusMessage = "Guarda todos los cambios antes de agregar un documento de diseño." },
                Cmd.none
            else
                state,
                [ fun dispatch ->
                      DesignerWorkspace.add state.Project
                      |> fun result -> dispatch (ProjectDialogCompleted result) ]
        | NavigateBack ->
            match state.NavigationHistory with
            | [] -> state, Cmd.none
            | (path, line, column) :: rest ->
                let next, commands =
                    updateWith executeCommand (NavigateTo(path, line, column)) { state with NavigationHistory = [] }

                { next with NavigationHistory = rest }, commands
        | SetTestProject path ->
            let next = { state with TestProject = path }
            next, persistWorkspace next
        | RequestQuit -> { state with PendingQuit = true }, Cmd.none
        | CancelQuit -> IdeModel.focusWorkspace { state with PendingQuit = false }, Cmd.none
        | ConfirmQuit -> state, [ fun _ -> IdeRuntime.close () ]
        | SetThemeSettings settings ->
            let next =
                { state with
                    ThemeSettings = settings
                    Theme = Fenix.Dsl.Themes.resolve settings }

            next, [ fun _ -> StudioLayout.save next.Project.RootPath (IdeModel.studioLayout next) |> ignore ]

        | SetEditorFontSize size ->
            let next =
                { state with
                    EditorFontSize = max 10f (min 24f size) }

            next, persistWorkspace next
        | DuplicateDesignerSelection ->
            match applyClones (DesignerEditing.duplicate state.Designer) state with
            | Ok next -> next, Cmd.none
            | Result.Error message -> { state with StatusMessage = message }, Cmd.none
        | ReorderDesignerSelection delta ->
            let rec find parent =
                match
                    parent.Children
                    |> List.tryFindIndex (fun node -> Some node.Id = state.Designer.Selection.SelectedId)
                with
                | Some index -> Some(parent, index)
                | None -> parent.Children |> List.tryPick find

            match find state.Designer.RootNode with
            | Some(parent, index) ->
                let target = max 0 (min (parent.Children.Length - 1) (index + delta))

                updateWith
                    executeCommand
                    (ApplyDesignerOperations [ MoveNode(parent.Children.[index].Id, parent.Id, target) ])
                    state
            | None -> state, Cmd.none
        | FormatDocument ->
            match
                state.ActiveDocumentId
                |> Option.bind (fun path -> Map.tryFind path state.Documents |> Option.map (fun editor -> path, editor))
            with
            | None -> state, Cmd.none
            | Some(path, _) when path = IdeModel.generatedDocumentPath ->
                { state with
                    StatusMessage = "La vista generada es de solo lectura." },
                Cmd.none
            | Some(path, editor) ->
                let original = CodeEditorState.text editor

                { state with
                    StatusMessage = "Formateando con Fantomas local..." },
                [ fun dispatch ->
                      let work, cancellation =
                          IdeRuntime.beginBackgroundWork (System.TimeSpan.FromSeconds 30.0)

                      System.Threading.Tasks.Task.Run(
                          System.Action(fun () ->
                              let result =
                                  try
                                      LocalFormatter.formatWithCancellation cancellation state.Project path original
                                  finally
                                      IdeRuntime.completeBackgroundWork work

                              if not (IdeRuntime.isBackgroundClosing ()) then
                                  IdeRuntime.post (fun () ->
                                      dispatch (DocumentFormatted(state.Project.RootPath, path, original, result))))
                      )
                      |> ignore ]
        | DocumentFormatted(projectRoot, _, _, _) when projectRoot <> state.Project.RootPath -> state, Cmd.none
        | DocumentFormatted(_, path, original, result) ->
            match result, Map.tryFind path state.Documents with
            | Result.Error message, _ -> { state with StatusMessage = message }, Cmd.none
            | Ok formatted, Some editor when CodeEditorState.text editor = original ->
                let changed =
                    { editor with
                        Buffer = TextBuffer.ofString formatted
                        UndoStack = original :: editor.UndoStack
                        RedoStack = []
                        Selection = None
                        Cursor = { Line = 0; Column = 0 } }

                let next, commands = updateWith executeCommand (EditorChanged(path, changed)) state

                { next with
                    StatusMessage = "Formato F# completado; guarda el buffer para compilar." },
                commands
            | _ ->
                { state with
                    StatusMessage = "El documento cambio durante el formato; resultado descartado sin perder cambios." },
                Cmd.none
        | SearchWorkspace ->
            let state = IdeModel.requestFocus "search.query" state

            { state with
                SearchState = { state.SearchState with IsOpen = true }
                ProjectSearch = true
                BottomVisible = true
                BottomPanelTab = SearchTab },
            [ fun dispatch ->
                  let files =
                      state.Project.Files
                      |> List.filter (fun file -> file.Kind = FSharp)
                      |> List.fold
                          (fun result file ->
                              result
                              |> Result.bind (fun items ->
                                  let text =
                                      match Map.tryFind file.RelativePath state.Documents with
                                      | Some editor -> Ok(CodeEditorState.text editor)
                                      | None -> ProjectSystem.loadFile file.RelativePath state.Project

                                  text |> Result.map (fun text -> (file.RelativePath, text) :: items)))
                          (Ok [])

                  files
                  |> Result.map (WorkspaceSearch.find state.SearchState.Query)
                  |> WorkspaceSearchCompleted
                  |> dispatch ]
        | WorkspaceSearchCompleted result ->
            match result with
            | Ok matches ->
                { state with
                    WorkspaceMatches = matches
                    StatusMessage = sprintf "%d coincidencias en proyecto (maximo 1000)." matches.Length },
                Cmd.none
            | Result.Error message -> { state with StatusMessage = message }, Cmd.none
        | NavigateTo(path, line, column) ->
            let history =
                state.ActiveDocumentId
                |> Option.bind (fun path ->
                    Map.tryFind path state.Documents
                    |> Option.map (fun editor -> path, editor.Cursor.Line + 1, editor.Cursor.Column + 1))
                |> Option.map (fun location -> location :: state.NavigationHistory |> List.truncate 100)
                |> Option.defaultValue state.NavigationHistory

            let relative =
                if System.IO.Path.IsPathRooted path then
                    System.IO.Path.GetRelativePath(state.Project.RootPath, path)
                else
                    path

            match ProjectSystem.resolvePath state.Project.RootPath relative with
            | Result.Error message -> { state with StatusMessage = message }, Cmd.none
            | Ok _ ->
                match Map.tryFind relative state.Documents with
                | Some editor ->
                    let line = max 0 (min (editor.Buffer.Lines.Length - 1) (line - 1))
                    let column = max 0 (min editor.Buffer.Lines.[line].Length (column - 1))

                    let editor =
                        { editor with
                            Cursor = { Line = line; Column = column }
                            Selection = None
                            ScrollTopLine = max 0 (line - 3) }

                    let opened, commands = updateWith executeCommand (OpenFile relative) state

                    { opened with
                        Mode = CodeView
                        Documents = Map.add relative editor opened.Documents
                        PendingNavigation = None
                        NavigationHistory = history },
                    commands
                | None ->
                    let next, commands = updateWith executeCommand (OpenFile relative) state

                    { next with
                        PendingNavigation = Some(relative, line, column) },
                    commands
        | DesignerHistoryKey redo ->
            if state.Mode = DesignerView then
                updateWith executeCommand (if redo then RedoDesigner else UndoDesigner) state
            else
                state, Cmd.none
        | LocalFailure message -> { state with StatusMessage = message }, Cmd.none
        | StudioLayoutLoaded layout ->
            let hasDesign =
                state.Project.Files |> List.exists (fun file -> file.Kind = Designer)

            let mode =
                match layout.WorkspaceMode with
                | "DesignerView" when hasDesign -> DesignerView
                | "SplitView" when hasDesign -> SplitView
                | "ReviewView" -> ReviewView
                | _ -> CodeView

            let panel =
                match layout.SidePanel with
                | "PackagesPanel" -> PackagesPanel
                | "ChangesPanel" -> ChangesPanel
                | "SettingsPanel" -> SettingsPanel
                | "TasksPanel" -> TasksPanel
                | _ -> ExplorerPanel

            let themeSettings = IdeModel.themeSettingsFromLayout layout

            let next =
                { state with
                    SidebarRatio = layout.Sidebar
                    InspectorRatio = layout.Inspector
                    BottomRatio = layout.Bottom
                    EditorRatio = layout.Editor
                    AgentRatio = layout.Agent
                    BottomVisible = layout.BottomVisible
                    AgentVisible = layout.AgentVisible
                    TestProject = if isNull layout.TestProject then "" else layout.TestProject
                    Mode = state.PendingModeAfterReload |> Option.defaultValue mode
                    PendingMode = None
                    PendingModeAfterReload = None
                    StudioPanel = panel
                    DesignerZoom =
                        if
                            System.Single.IsFinite layout.DesignerZoom
                            && layout.DesignerZoom >= 0.25f
                            && layout.DesignerZoom <= 2f
                        then
                            layout.DesignerZoom
                        else
                            1f
                    Designer =
                        { state.Designer with
                            ShowGrid = layout.ShowGrid }
                    BuildConfiguration =
                        if layout.Configuration = "Release" then
                            "Release"
                        else
                            "Debug"
                    EditorFontSize =
                        if layout.FontSize >= 10f && layout.FontSize <= 24f then
                            layout.FontSize
                        else
                            14f
                    ThemeSettings = themeSettings
                    Theme = Fenix.Dsl.Themes.resolve themeSettings
                    TaskLimits =
                        TaskLimits.normalize
                            { MaxRounds = layout.TaskRounds
                              MaxOutputTokens = layout.TaskOutputTokens
                              MaxMinutes = layout.TaskMinutes
                              MaxPatches = layout.TaskPatches } }

            let next = IdeModel.focusWorkspace next

            if mode = ReviewView then
                updateWith executeCommand (ExecuteLocalAction LocalGitDiff) next
            else
                next, Cmd.none
        | OpenCommandPalette -> IdeModel.requestFocus "studio.palette" { state with PaletteQuery = Some "" }, Cmd.none
        | PaletteQueryChanged query ->
            IdeModel.requestFocus "studio.palette" { state with PaletteQuery = Some query }, Cmd.none
        | CloseCommandPalette -> IdeModel.focusWorkspace { state with PaletteQuery = None }, Cmd.none
        | SelectStudioPanel panel ->
            let next =
                { state with
                    StudioPanel = panel
                    AgentVisible = if panel = TasksPanel then true else state.AgentVisible }

            next, persistWorkspace next
        | ToggleBottomPanel ->
            let next =
                { state with
                    BottomVisible = not state.BottomVisible }

            next, persistWorkspace next
        | ToggleAgentPanel ->
            let next =
                if state.StudioPanel = TasksPanel && state.AgentVisible then
                    { state with AgentVisible = false }
                else
                    { state with
                        StudioPanel = TasksPanel
                        AgentVisible = true }

            next, persistWorkspace next
        | ResizeStudioPanel(name, ratio) ->
            let ratio = max 0.1f (min 0.9f ratio)

            let next =
                { state with
                    SidebarRatio = if name = "sidebar" then ratio else state.SidebarRatio
                    InspectorRatio = if name = "inspector" then ratio else state.InspectorRatio
                    BottomRatio = if name = "bottom" then ratio else state.BottomRatio
                    EditorRatio = if name = "editor" then ratio else state.EditorRatio
                    AgentRatio = if name = "agent" then ratio else state.AgentRatio }

            next, persistWorkspace next
        | PackageQueryChanged value -> { state with PackageQuery = value }, Cmd.none
        | PackageVersionChanged value -> { state with PackageVersion = value }, Cmd.none
        | CancelLocalRequest ->
            { state with
                PendingLocalRequest = None },
            Cmd.none
        | ConfirmLocalRequest ->
            match state.PendingLocalRequest with
            | None -> state, Cmd.none
            | Some request when not (ProcessState.isActive state.Process) ->
                let runId = state.Process.RunId + 1

                { state with
                    PendingLocalRequest = None
                    BottomVisible = true
                    BottomPanelTab = OutputTab
                    Process =
                        { state.Process with
                            RunId = runId
                            Status = ProcessRunning
                            Operation = None } },
                startRequest runId request
            | Some _ ->
                { state with
                    StatusMessage = "Detene el proceso activo antes de continuar." },
                Cmd.none
        | LocalRequestPrepared(root, _) when root <> state.Project.RootPath -> state, Cmd.none
        | LocalRequestPrepared(_, result) ->
            match result with
            | Result.Error message -> { state with StatusMessage = message }, Cmd.none
            | Ok request when not (ProcessState.isActive state.Process) ->
                updateWith
                    executeCommand
                    ConfirmLocalRequest
                    { state with
                        PendingLocalRequest = Some request
                        LocalTask = Some LocalTests }
            | Ok _ ->
                { state with
                    StatusMessage = "La preparacion del runner se cancelo porque hay otro proceso activo." },
                Cmd.none
        | ExecuteLocalAction LocalTests when
            not (ProcessState.isActive state.Process)
            && not (state.Project.Files |> List.exists (fun file -> file.IsDirty))
            ->
            let path =
                if System.String.IsNullOrWhiteSpace state.TestProject then
                    ProcessState.projectFile state.Project
                else
                    Ok(
                        if System.IO.Path.IsPathRooted state.TestProject then
                            state.TestProject
                        else
                            System.IO.Path.Combine(state.Project.RootPath, state.TestProject)
                    )

            { state with
                StatusMessage = "Detectando runner local..." },
            [ fun dispatch ->
                  let result =
                      path
                      |> Result.bind ProcessRunner.resolveProject
                      |> Result.bind LocalTools.testRequest

                  dispatch (LocalRequestPrepared(state.Project.RootPath, result)) ]
        | ExecuteLocalAction action ->
            let needsSaved =
                match action with
                | LocalTests
                | LocalPackageChange _ -> true
                | _ -> false

            if needsSaved && (state.Project.Files |> List.exists (fun file -> file.IsDirty)) then
                { state with
                    StatusMessage = "Guarda todos los cambios antes de ejecutar tests o modificar dependencias." },
                Cmd.none
            elif ProcessState.isActive state.Process then
                { state with
                    StatusMessage = "Detene el proceso activo antes de continuar." },
                Cmd.none
            else
                let request =
                    match action with
                    | LocalGitStatus -> Ok(LocalTools.gitStatus state.Project.RootPath)
                    | LocalGitDiff -> Ok(LocalTools.gitDiff state.Project.RootPath)
                    | LocalPackagesSearch -> Ok(LocalTools.packageSearch state.Project.RootPath state.PackageQuery)
                    | _ ->
                        ProcessState.projectFile state.Project
                        |> Result.bind (fun project ->
                            match action with
                            | LocalTests ->
                                Result.Error "Guarda los cambios y detene el proceso antes de ejecutar tests."
                            | LocalPackagesList -> Ok(LocalTools.packageList project)
                            | LocalPackageChange action ->
                                LocalTools.packageRequest project action state.PackageQuery state.PackageVersion
                            | _ -> Result.Error "Operacion invalida.")

                match request with
                | Result.Error message -> { state with StatusMessage = message }, Cmd.none
                | Ok request ->
                    let next =
                        { state with
                            PendingLocalRequest = Some request
                            LocalTask = Some action
                            ReviewLines = if action = LocalGitDiff then [] else state.ReviewLines
                            ChangedFiles = if action = LocalGitStatus then [] else state.ChangedFiles
                            Mode = if action = LocalGitDiff then ReviewView else state.Mode }

                    match action with
                    | LocalPackageChange _ -> next, Cmd.none
                    | _ -> updateWith executeCommand ConfirmLocalRequest next
        | SelectDesignerNode id ->
            let newSelection =
                { state.Designer.Selection with
                    SelectedId = Some id
                    MultiSelectedIds = [] }

            let newDesigner =
                { state.Designer with
                    Selection = newSelection }

            { state with
                Designer = newDesigner
                StatusMessage = sprintf "Seleccionado: %s" id },
            Cmd.none

        | UpdateProperty(nodeId, key, value) ->
            let operation =
                if key = "Name" then
                    RenameNode(nodeId, value)
                else
                    SetProperty(nodeId, key, value)

            let operations =
                if key <> "Name" && List.contains nodeId state.Designer.Selection.MultiSelectedIds then
                    DesignerEditing.selected state.Designer
                    |> List.filter (fun node -> DesignerProperties.supports node.Kind key)
                    |> List.map (fun node -> SetProperty(node.Id, key, value))
                else
                    [ operation ]

            updateWith executeCommand (ApplyDesignerOperations operations) state

        | AddControl kind ->
            let rec nextId index =
                let id = sprintf "control_%d" index

                if DesignerNode.findById id state.Designer.RootNode |> Option.isSome then
                    nextId (index + 1)
                else
                    id, index

            let newId, next = nextId state.Designer.NextId
            let defaultName = sprintf "%s%d" (ControlKind.name kind) state.Designer.NextId
            let newNode = DesignerNode.createDefault newId defaultName kind

            let parent =
                state.Designer.Selection.SelectedId
                |> Option.bind (fun id -> DesignerNode.findById id state.Designer.RootNode)
                |> Option.filter (fun node -> ControlKind.isContainer node.Kind)
                |> Option.defaultValue state.Designer.RootNode

            let updated, commands =
                updateWith
                    executeCommand
                    (ApplyDesignerOperations [ InsertNode(parent.Id, parent.Children.Length, newNode) ])
                    state

            if DocumentHistory.current updated.DesignerHistory = DocumentHistory.current state.DesignerHistory then
                updated, commands
            else
                { updated with
                    Designer =
                        { updated.Designer with
                            NextId = next + 1
                            Selection =
                                { SelectionState.empty with
                                    SelectedId = Some newId } } },
                commands

        | DeleteNode nodeId when List.contains nodeId state.Designer.Selection.MultiSelectedIds ->
            updateWith executeCommand DeleteDesignerSelection state
        | DeleteNode nodeId -> updateWith executeCommand (ApplyDesignerOperations [ RemoveNode nodeId ]) state

        | ApplyDesignerOperations operations ->
            match DocumentHistory.transact operations state.DesignerHistory with
            | Result.Error message -> { state with StatusMessage = message }, Cmd.none
            | Ok history ->
                state
                |> IdeModel.setDesignerHistory history
                |> fun state ->
                    { state with
                        StatusMessage = "Diseño actualizado." }
                    |> IdeModel.refreshGenerated,
                    Cmd.none

        | UndoDesigner ->
            state
            |> IdeModel.setDesignerHistory (DocumentHistory.undo state.DesignerHistory)
            |> IdeModel.refreshGenerated,
            Cmd.none

        | RedoDesigner ->
            state
            |> IdeModel.setDesignerHistory (DocumentHistory.redo state.DesignerHistory)
            |> IdeModel.refreshGenerated,
            Cmd.none

        | DesignerLoaded result ->
            match result with
            | Ok None -> state, Cmd.none
            | _ ->
                match
                    result
                    |> Result.bind (function
                        | Some json -> DesignerSerializer.deserialize json
                        | None -> Result.Error "Documento ausente.")
                    |> Result.bind DocumentHistory.create
                with
                | Ok history ->
                    { state with
                        SavedDesignerRoot = Some(DocumentHistory.current history)
                        DesignerLoadError = None }
                    |> IdeModel.setDesignerHistory history
                    |> IdeModel.refreshGenerated,
                    [ fun dispatch ->
                          ProjectSystem.loadFile IdeModel.generatedDocumentPath state.Project
                          |> fun loaded -> dispatch (InitialDocumentLoaded(IdeModel.generatedDocumentPath, loaded)) ]
                | Result.Error message ->
                    { state with
                        DesignerLoadError = Some message
                        StatusMessage = "No se restauro el diseño; guardado bloqueado: " + message },
                    Cmd.none

        | SwitchMode mode when
            (mode = DesignerView || mode = SplitView)
            && not (state.Project.Files |> List.exists (fun file -> file.Kind = Designer))
            ->
            { state with PendingMode = Some mode }, Cmd.none
        | SwitchMode mode ->
            let next = IdeModel.focusWorkspace { state with Mode = mode }
            next, persistWorkspace next

        | SwitchBottomPanel TerminalTab when state.Terminal.Sessions.IsEmpty -> createTerminal state
        | SwitchBottomPanel tab ->
            let next =
                { state with
                    BottomPanelTab = tab
                    SearchState =
                        if tab = SearchTab then
                            { state.SearchState with IsOpen = true }
                        else
                            state.SearchState
                    BottomVisible = true }

            let next =
                if tab = SearchTab then
                    IdeModel.requestFocus "search.query" next
                elif tab = TerminalTab then
                    match next.Terminal.Active with
                    | Some id -> IdeModel.requestFocus (TerminalSessionId.key id) next
                    | None -> next
                else
                    next

            next, Cmd.none

        | ToggleTerminal ->
            if state.BottomVisible && state.BottomPanelTab = TerminalTab then
                { state with
                    BottomVisible = false
                    Terminal = { state.Terminal with Focused = false } },
                Cmd.none
            elif state.Terminal.Sessions.IsEmpty then
                createTerminal state
            else
                let active =
                    state.Terminal.Active
                    |> Option.orElse (state.Terminal.Sessions |> List.tryHead |> Option.map (fun item -> item.Id))

                let next =
                    { state with
                        BottomVisible = true
                        BottomPanelTab = TerminalTab
                        Terminal =
                            { state.Terminal with
                                Active = active
                                Focused = true } }

                active
                |> Option.map (fun id -> IdeModel.requestFocus (TerminalSessionId.key id) next)
                |> Option.defaultValue next,
                Cmd.none

        | NewTerminal -> createTerminal state

        | TerminalClose id ->
            { state with
                Terminal = TerminalPanelState.remove id state.Terminal },
            [ fun _ -> System.Threading.Tasks.Task.Run(fun () -> TerminalRuntime.close id) |> ignore ]

        | TerminalSelect id ->
            let next =
                { state with
                    BottomVisible = true
                    BottomPanelTab = TerminalTab
                    Terminal =
                        { state.Terminal with
                            Active = Some id
                            Focused = true
                            ScrollOffset = 0
                            Selection = None } }

            IdeModel.requestFocus (TerminalSessionId.key id) next, Cmd.none

        | TerminalRestart id ->
            let without =
                { state with
                    Terminal = TerminalPanelState.remove id state.Terminal }

            let next, command = createTerminal without

            next,
            command
            @ [ fun _ -> System.Threading.Tasks.Task.Run(fun () -> TerminalRuntime.close id) |> ignore ]

        | TerminalStarted(id, result) ->
            match result with
            | Result.Error message ->
                { state with
                    Terminal =
                        TerminalPanelState.update
                            id
                            (fun session ->
                                { session with
                                    Status = TerminalSessionFailed message })
                            state.Terminal
                    StatusMessage = message },
                Cmd.none
            | Ok started ->
                let session = TerminalRuntime.info id |> Option.defaultValue started

                { state with
                    Terminal = TerminalPanelState.update id (fun _ -> session) state.Terminal
                    StatusMessage = "Terminal iniciado" },
                Cmd.none

        | TerminalUpdated(id, revision) ->
            match TerminalPanelState.session id state.Terminal with
            | Some session when revision > session.Revision ->
                let status =
                    if session.Status = TerminalSessionStarting then
                        TerminalSessionRunning
                    else
                        session.Status

                { state with
                    Terminal =
                        TerminalPanelState.update
                            id
                            (fun item ->
                                { item with
                                    Revision = revision
                                    Status = status })
                            state.Terminal },
                Cmd.none
            | _ -> state, Cmd.none

        | TerminalExited(id, exit) ->
            { state with
                Terminal =
                    TerminalPanelState.update
                        id
                        (fun session ->
                            { session with
                                Status = TerminalSessionExited exit })
                        state.Terminal
                StatusMessage = sprintf "Terminal finalizado (codigo %d)" exit.ExitCode },
            Cmd.none

        | TerminalFailed(id, message) ->
            { state with
                Terminal =
                    TerminalPanelState.update
                        id
                        (fun session ->
                            { session with
                                Status = TerminalSessionFailed message })
                        state.Terminal
                StatusMessage = message },
            Cmd.none

        | TerminalGridChanged(id, size) ->
            match TerminalPanelState.session id state.Terminal with
            | Some session when session.Size <> size && state.Terminal.PendingSize <> Some size ->
                { state with
                    Terminal =
                        { state.Terminal with
                            PendingSize = Some size } },
                [ fun dispatch ->
                      async {
                          do! Async.Sleep 50
                          dispatch (TerminalResizeApplied(id, size))
                      }
                      |> Async.Start ]
            | _ -> state, Cmd.none

        | TerminalResizeApplied(id, size) ->
            match state.Terminal.PendingSize with
            | Some pending when pending = size ->
                { state with
                    Terminal =
                        { state.Terminal with
                            PendingSize = None }
                        |> TerminalPanelState.update id (fun session -> { session with Size = size }) },
                [ fun _ -> TerminalRuntime.resize id size ]
            | _ -> state, Cmd.none

        | TerminalScrolled(id, delta) ->
            if state.Terminal.Active = Some id then
                let maximum = TerminalRuntime.maxScrollOffset id

                { state with
                    Terminal =
                        { state.Terminal with
                            ScrollOffset = max 0 (min maximum (state.Terminal.ScrollOffset + int delta)) } },
                Cmd.none
            else
                state, Cmd.none

        | TerminalSelectionChanged(id, selection) ->
            { state with
                Terminal =
                    { state.Terminal with
                        Selection = selection } },
            [ fun _ -> TerminalRuntime.setSelection id selection ]

        | TerminalInput(id, payload) -> state, [ fun _ -> TerminalRuntime.write id payload ]

        | TerminalPaste id ->
            state,
            [ fun dispatch ->
                  System.Threading.Tasks.Task.Run(fun () ->
                      let result =
                          try
                              TerminalRuntime.pasteFromClipboard id
                              |> fun operation -> operation.GetAwaiter().GetResult()
                          with error ->
                              Result.Error error.Message

                      dispatch (TerminalClipboardCompleted("pegar", result)))
                  |> ignore ]

        | TerminalCopy id ->
            state,
            [ fun dispatch ->
                  System.Threading.Tasks.Task.Run(fun () ->
                      let result = TerminalRuntime.copy id
                      dispatch (TerminalClipboardCompleted("copiar", result)))
                  |> ignore ]

        | TerminalFocusChanged focused ->
            { state with
                Terminal =
                    { state.Terminal with
                        Focused = focused } },
            Cmd.none

        | TerminalClipboardCompleted(action, result) ->
            let message =
                match result with
                | Ok() -> sprintf "Terminal: %s completado" action
                | Result.Error error -> error

            { state with StatusMessage = message }, Cmd.none

        | ToggleFileMenu ->
            { state with
                OpenMenu =
                    if state.OpenMenu = Some FileMenu then
                        None
                    else
                        Some FileMenu },
            Cmd.none

        | ToggleMenu menu ->
            { state with
                OpenMenu = if state.OpenMenu = Some menu then None else Some menu },
            Cmd.none

        | CloseMenu -> { state with OpenMenu = None }, Cmd.none

        | ShowProjectDialog _ when state.Project.Files |> List.exists (fun file -> file.IsDirty) ->
            { state with
                StatusMessage = "Guarda o cierra los documentos modificados antes de cambiar de proyecto." },
            Cmd.none

        | ShowProjectDialog mode ->
            let path, name =
                match mode with
                | CreateProject ->
                    let parent = System.IO.Path.GetDirectoryName state.Project.RootPath

                    if System.String.IsNullOrWhiteSpace parent then
                        "", "FenixApp"
                    else
                        System.IO.Path.Combine(parent, "FenixApp"), "FenixApp"
                | OpenProject -> state.Project.RootPath, state.Project.Name

            let focused = IdeModel.requestFocus "project.path" state

            { focused with
                OpenMenu = None
                ProjectDialog =
                    Some
                        { Mode = mode
                          Path = path
                          Name = name
                          Error = None } },
            Cmd.none

        | ProjectDialogPathChanged path ->
            match state.ProjectDialog with
            | Some dialog ->
                { state with
                    ProjectDialog =
                        Some
                            { dialog with
                                Path = path
                                Error = None } },
                Cmd.none
            | None -> state, Cmd.none

        | ProjectDialogNameChanged name ->
            match state.ProjectDialog with
            | Some dialog ->
                { state with
                    ProjectDialog =
                        Some
                            { dialog with
                                Name = name
                                Error = None } },
                Cmd.none
            | None -> state, Cmd.none

        | ProjectDialogSubmit ->
            match state.ProjectDialog with
            | None -> state, Cmd.none
            | Some dialog when System.String.IsNullOrWhiteSpace dialog.Path ->
                { state with
                    ProjectDialog =
                        Some
                            { dialog with
                                Error = Some "La ruta del proyecto no puede estar vacia." } },
                Cmd.none
            | Some dialog ->
                let path = dialog.Path.Trim()

                let command: Cmd<IdeMsg> =
                    match dialog.Mode with
                    | CreateProject ->
                        let name =
                            if System.String.IsNullOrWhiteSpace dialog.Name then
                                None
                            else
                                Some(dialog.Name.Trim())

                        [ fun dispatch ->
                              Commands.ProjectActions.createDesktopProject path name
                              |> fun result -> dispatch (ProjectDialogCompleted result) ]
                    | OpenProject ->
                        [ fun dispatch ->
                              Commands.ProjectActions.openProject path
                              |> fun result -> dispatch (ProjectDialogCompleted result) ]

                { state with
                    StatusMessage =
                        match dialog.Mode with
                        | CreateProject -> "Creando proyecto..."
                        | OpenProject -> "Abriendo proyecto..." },
                command

        | ProjectDialogCancel -> IdeModel.focusWorkspace { state with ProjectDialog = None }, Cmd.none

        | ProjectDialogCompleted result ->
            match result with
            | Result.Error message ->
                match state.ProjectDialog with
                | Some dialog ->
                    { state with
                        ProjectDialog = Some { dialog with Error = Some message }
                        PendingModeAfterReload = None
                        StatusMessage = message },
                    Cmd.none
                | None ->
                    { state with
                        PendingModeAfterReload = None
                        StatusMessage = message },
                    Cmd.none
            | Result.Ok opened ->
                let project, activeFile =
                    IdeModel.projectFromSnapshot opened.Snapshot opened.Workspace

                let wasActive = ProcessState.isActive state.Process

                let cancelProcess: Cmd<IdeMsg> =
                    if wasActive then
                        [ fun _ -> IdeRuntime.cancelRun () |> ignore ]
                    else
                        Cmd.none

                let designDocumentPath =
                    opened.Snapshot.DesignDocument
                    |> Option.defaultValue IdeModel.designerDocumentPath

                let designer, designerHistory =
                    if opened.Snapshot.DesignDocument.IsNone then
                        let designer = DesignerState.initial

                        let history =
                            DocumentHistory.create designer.RootNode
                            |> function
                                | Ok history -> history
                                | Result.Error message -> invalidOp message

                        designer, history
                    else
                        state.Designer, state.DesignerHistory

                let loadTabs: Cmd<IdeMsg> =
                    [ fun dispatch ->
                          let openFiles = project.Files |> List.filter (fun file -> file.IsOpen)

                          for file in openFiles do
                              if file.RelativePath = designDocumentPath then
                                  ProjectSystem.loadOptionalFile file.RelativePath project
                                  |> fun result -> dispatch (DesignerLoaded result)
                              else
                                  ProjectSystem.loadFile file.RelativePath project
                                  |> fun result -> dispatch (RestoredDocumentLoaded(file.RelativePath, result))

                          if
                              openFiles
                              |> List.exists (fun file -> file.RelativePath = designDocumentPath)
                              |> not
                          then
                              ProjectSystem.loadOptionalFile designDocumentPath project
                              |> fun result -> dispatch (DesignerLoaded result) ]

                let next =
                    { state with
                        Project = project
                        Assistant =
                            { StudioAi.initial with
                                RunId = state.Assistant.RunId + 1 }
                        Tasks = []
                        SelectedTaskId = None
                        TaskDraft = TaskDraft.initial
                        TaskDraftOpen = false
                        TaskBusy = false
                        TaskMessage = ""
                        TaskError = None
                        TaskPending = None
                        TaskContext = TaskDraft.contextDefaults
                        Mode = CodeView
                        Designer = designer
                        DesignerHistory = designerHistory
                        Documents = Map.empty
                        ActiveDocumentId = activeFile
                        DesignDocumentPath = designDocumentPath
                        DesignerLoadError = None
                        SavedDesignerRoot = None
                        OpenMenu = None
                        ProjectDialog = None
                        PendingClose = None
                        FilePrompt = None
                        ExternalChanges = []
                        Process =
                            { ProcessState.initial with
                                RunId = state.Process.RunId + 1 }
                        RecentProjects =
                            project.RootPath :: state.RecentProjects
                            |> List.distinct
                            |> List.truncate ProjectSystem.maxRecentProjects
                        StatusMessage = sprintf "Proyecto '%s' abierto." project.Name }

                next,
                loadTabs
                @ [ fun dispatch -> dispatch (StudioLayoutLoaded(StudioLayout.load project.RootPath)) ]
                @ [ fun dispatch -> dispatch (TasksLoaded(TaskStore.load project.RootPath)) ]
                @ cancelProcess
                @ [ fun _ -> StudioAiRuntime.cancel () ]
                @ [ fun _ -> TaskRuntimeControl.cancelAll () ]

        | OpenStudioProject when state.Project.Files |> List.exists (fun file -> file.IsDirty) ->
            { state with
                StatusMessage = "Guarda o cierra los documentos modificados antes de abrir el proyecto de Studio." },
            Cmd.none

        | OpenStudioProject ->
            { state with
                PendingModeAfterReload = Some DesignerView
                StatusMessage = "Abriendo el proyecto de Fenix Studio..." },
            [ fun dispatch -> dispatch (OpenProjectPath StudioDesign.projectPath) ]

        | OpenProjectPath _ when state.Project.Files |> List.exists (fun file -> file.IsDirty) ->
            { state with
                StatusMessage = "Guarda o cierra los documentos modificados antes de cambiar de proyecto." },
            Cmd.none

        | OpenProjectPath path ->
            { state with
                OpenMenu = None
                StatusMessage = sprintf "Abriendo %s..." path },
            [ fun dispatch ->
                  Commands.ProjectActions.openProject path
                  |> fun result -> dispatch (ProjectDialogCompleted result) ]

        | RecentProjectsLoaded projects ->
            { state with
                RecentProjects = projects |> List.distinct },
            Cmd.none

        | ShowFilePrompt mode ->
            let target =
                match mode with
                | NewFile -> ""
                | RenameFile
                | DeleteFile ->
                    state.ActiveDocumentId
                    |> Option.orElse (
                        state.Project.Files
                        |> List.tryHead
                        |> Option.map (fun file -> file.RelativePath)
                    )
                    |> Option.defaultValue ""

            let state =
                if mode = DeleteFile then
                    state
                else
                    IdeModel.requestFocus "file.path" state

            { state with
                OpenMenu = None
                FilePrompt =
                    Some
                        { Mode = mode
                          Path = target
                          Error = None } },
            Cmd.none

        | FilePromptPathChanged path ->
            match state.FilePrompt with
            | Some prompt ->
                { state with
                    FilePrompt =
                        Some
                            { prompt with
                                Path = path
                                Error = None } },
                Cmd.none
            | None -> state, Cmd.none

        | FilePromptCancel -> IdeModel.focusWorkspace { state with FilePrompt = None }, Cmd.none

        | FilePromptSubmit ->
            match state.FilePrompt, state.ActiveDocumentId with
            | Some prompt, Some activeFile when
                prompt.Mode <> NewFile
                && (state.Project.Files
                    |> List.exists (fun file -> file.RelativePath = activeFile && file.IsDirty))
                ->
                { state with
                    FilePrompt =
                        Some
                            { prompt with
                                Error = Some "Guarda o cierra los cambios del archivo antes de renombrar o borrar." } },
                Cmd.none
            | Some prompt, Some activeFile ->
                let operation =
                    match prompt.Mode with
                    | NewFile -> CreateFile prompt.Path
                    | RenameFile -> FileOperation.RenameFile(activeFile, prompt.Path)
                    | DeleteFile -> FileOperation.DeleteFile activeFile

                { state with
                    FilePrompt = None
                    StatusMessage = "Aplicando cambios en el proyecto..." },
                [ fun dispatch ->
                      Commands.ProjectActions.applyFileOperation state.Project.RootPath operation
                      |> fun result -> dispatch (FileOperationCompleted(operation, result)) ]
            | Some prompt, None when prompt.Mode = NewFile ->
                let operation = CreateFile prompt.Path

                { state with
                    FilePrompt = None
                    StatusMessage = "Creando archivo..." },
                [ fun dispatch ->
                      Commands.ProjectActions.applyFileOperation state.Project.RootPath operation
                      |> fun result -> dispatch (FileOperationCompleted(operation, result)) ]
            | Some prompt, None ->
                { state with
                    FilePrompt =
                        Some
                            { prompt with
                                Error = Some "Selecciona un archivo del explorador." } },
                Cmd.none
            | None, _ -> state, Cmd.none

        | FileOperationCompleted(operation, result) ->
            match result with
            | Result.Error message -> { state with StatusMessage = message }, Cmd.none
            | Result.Ok snapshot ->
                let files = mergeProjectSnapshot snapshot state.Project.Files

                let designDocumentPath =
                    snapshot.DesignDocument |> Option.defaultValue state.DesignDocumentPath

                let project =
                    { state.Project with
                        Name = snapshot.Name
                        RootPath = snapshot.RootPath
                        ProjectFilePath = Some snapshot.ProjectFilePath
                        Files = files }

                let next =
                    { state with
                        Project = project
                        DesignDocumentPath = designDocumentPath
                        StatusMessage = "Proyecto actualizado." }

                match operation with
                | FileOperation.CreateFile path -> updateWith executeCommand (OpenFile path) next
                | FileOperation.RenameFile(oldPath, newPath) ->
                    let documents =
                        match Map.tryFind oldPath state.Documents with
                        | Some document -> state.Documents |> Map.remove oldPath |> Map.add newPath document
                        | None -> state.Documents

                    let activeFile =
                        if state.ActiveDocumentId = Some oldPath then
                            Some newPath
                        else
                            state.ActiveDocumentId

                    let files =
                        next.Project.Files
                        |> List.map (fun file ->
                            if file.RelativePath = newPath then
                                { file with IsOpen = true }
                            else
                                file)

                    let updated =
                        { next with
                            Documents = documents
                            ActiveDocumentId = activeFile
                            Project =
                                { next.Project with
                                    Files = files
                                    ActiveFile = activeFile } }

                    updated, persistWorkspace updated
                | FileOperation.DeleteFile path ->
                    let documents = state.Documents |> Map.remove path

                    let activeFile =
                        if state.ActiveDocumentId = Some path then
                            next.Project.Files
                            |> List.filter (fun file -> file.IsOpen && file.RelativePath <> path)
                            |> List.tryHead
                            |> Option.map (fun file -> file.RelativePath)
                        else
                            state.ActiveDocumentId

                    let updated =
                        { next with
                            Documents = documents
                            ActiveDocumentId = activeFile
                            Project =
                                { next.Project with
                                    ActiveFile = activeFile } }

                    updated, persistWorkspace updated

        | PendingCloseSave ->
            match state.PendingClose with
            | None -> state, Cmd.none
            | Some pending ->
                let saving, command = updateWith executeCommand SaveProject state

                { saving with
                    StatusMessage = sprintf "Guardando %s antes de cerrar..." pending.FileId },
                command

        | PendingCloseDiscard ->
            match state.PendingClose with
            | None -> state, Cmd.none
            | Some pending ->
                let closed = { state with PendingClose = None } |> closeDocument pending.FileId

                closed, persistWorkspace closed

        | PendingCloseCancel ->
            let state = IdeModel.focusWorkspace state

            { state with
                PendingClose = None
                StatusMessage = "Cierre cancelado." },
            Cmd.none

        | OpenFile path when path = state.DesignDocumentPath ->
            IdeModel.focusWorkspace { state with Mode = DesignerView }, Cmd.none

        | OpenFile path ->
            if state.Documents.ContainsKey path then
                let files =
                    state.Project.Files
                    |> List.map (fun file ->
                        if file.RelativePath = path then
                            { file with IsOpen = true }
                        else
                            file)

                let opened =
                    { state with
                        Project =
                            { state.Project with
                                Files = files
                                ActiveFile = Some path }
                        ActiveDocumentId = Some path
                        Mode = CodeView
                        StatusMessage = sprintf "Archivo '%s' abierto" (System.IO.Path.GetFileName path) }

                let opened = IdeModel.focusWorkspace opened
                opened, persistWorkspace opened
            else
                let loadCmd: Cmd<IdeMsg> =
                    [ fun dispatch ->
                          ProjectSystem.loadFile path state.Project
                          |> fun result -> dispatch (DocumentLoaded(path, result)) ]

                { state with
                    StatusMessage = sprintf "Abriendo %s..." (System.IO.Path.GetFileName path) },
                loadCmd

        | InitialDocumentLoaded(path, result) ->
            match result with
            | Result.Ok content ->
                let documents =
                    if path = IdeModel.generatedDocumentPath then
                        state.Documents
                        |> Map.change path (Option.map (CodeEditorState.markSaved content))
                    else
                        state.Documents |> Map.add path (CodeEditorState.ofText content)

                let isDirty = documents |> Map.tryFind path |> Option.exists CodeEditorState.isDirty

                let files =
                    state.Project.Files
                    |> List.map (fun file ->
                        if file.RelativePath = path then
                            { file with IsDirty = isDirty }
                        else
                            file)

                { state with
                    Documents = documents
                    Project = { state.Project with Files = files }
                    StatusMessage = sprintf "%s restaurado." (System.IO.Path.GetFileName path) },
                Cmd.none
            | Result.Error _ ->
                { state with
                    StatusMessage =
                        sprintf "Proyecto nuevo: guarda %s para conservarlo." (System.IO.Path.GetFileName path) },
                Cmd.none

        | RestoredDocumentLoaded(path, result) ->
            let loaded, _ = updateWith executeCommand (DocumentLoaded(path, result)) state

            let restored =
                { loaded with
                    ActiveDocumentId = state.ActiveDocumentId
                    Project =
                        { loaded.Project with
                            ActiveFile = state.Project.ActiveFile }
                    UiFocusRequest = state.UiFocusRequest }

            restored, persistWorkspace restored

        | DocumentLoaded(path, result) ->
            match result with
            | Result.Ok content ->
                let existingFiles =
                    if state.Project.Files |> List.exists (fun file -> file.RelativePath = path) then
                        state.Project.Files
                    else
                        state.Project.Files @ [ IdeModel.projectFile path ]

                let files =
                    existingFiles
                    |> List.map (fun file ->
                        if file.RelativePath = path then
                            { file with
                                IsOpen = true
                                IsDirty = false }
                        else
                            file)

                let loaded =
                    { state with
                        Documents = state.Documents |> Map.add path (CodeEditorState.ofText content)
                        ActiveDocumentId = Some path
                        Mode = CodeView
                        Project =
                            { state.Project with
                                Files = files
                                ActiveFile = Some path }
                        StatusMessage = sprintf "Archivo '%s' abierto" (System.IO.Path.GetFileName path) }

                let loaded = IdeModel.focusWorkspace loaded

                match state.PendingNavigation with
                | Some(target, line, column) when target = path ->
                    updateWith executeCommand (NavigateTo(path, line, column)) loaded
                | _ -> loaded, persistWorkspace loaded
            | Result.Error message ->
                { state with
                    StatusMessage = sprintf "No se pudo abrir %s: %s" (System.IO.Path.GetFileName path) message },
                Cmd.none

        | CloseFile fileId ->
            let isDirty =
                state.Project.Files
                |> List.tryFind (fun file -> file.RelativePath = fileId)
                |> Option.exists (fun file -> file.IsDirty)

            if isDirty then
                { state with
                    PendingClose = Some { FileId = fileId }
                    StatusMessage = sprintf "Guarda %s antes de cerrarlo." fileId },
                Cmd.none
            else
                let closed = closeDocument fileId state

                closed, persistWorkspace closed

        | EditorChanged(fileId, editorState) when
            (fileId = IdeModel.generatedDocumentPath || fileId = state.DesignDocumentPath)
            && (state.Documents |> Map.tryFind fileId |> Option.map CodeEditorState.text)
               <> Some(CodeEditorState.text editorState)
            ->
            { state with
                StatusMessage = "La vista generada se edita desde el diseñador; escribe tu logica en MainForm.fs." },
            Cmd.none

        | EditorChanged(fileId, editorState) ->
            let newDocs = state.Documents |> Map.add fileId editorState
            let isDirty = CodeEditorState.isDirty editorState

            let newFiles =
                state.Project.Files
                |> List.map (fun f ->
                    if f.RelativePath = fileId then
                        { f with IsDirty = isDirty }
                    else
                        f)

            { state with
                Documents = newDocs
                Project = { state.Project with Files = newFiles }
                StatusMessage =
                    if isDirty then
                        sprintf "Cambios sin guardar en %s" (System.IO.Path.GetFileName fileId)
                    else
                        state.StatusMessage },
            Cmd.none

        | EditorKeyDown(key, modifiers) ->
            if state.Mode = DesignerView && modifiers.Ctrl && key = KeyZ then
                updateWith executeCommand (if modifiers.Shift then RedoDesigner else UndoDesigner) state
            elif state.Mode = DesignerView && modifiers.Ctrl && key = KeyY then
                updateWith executeCommand RedoDesigner state
            else
                match state.ActiveDocumentId with
                | None -> state, Cmd.none
                | Some docId ->
                    if modifiers.Ctrl && key = KeyS then
                        updateWith executeCommand (if modifiers.Shift then SaveProject else SaveDocument) state
                    elif modifiers.Ctrl && key = KeyW then
                        updateWith executeCommand (CloseFile docId) state
                    else
                        match state.Documents |> Map.tryFind docId with
                        | None -> state, Cmd.none
                        | Some editorState ->
                            let newState, action = CodeEditor.handleKeyDown key modifiers editorState

                            let changedState, _ =
                                updateWith executeCommand (EditorChanged(docId, newState)) state

                            let newState = changedState.Documents.[docId]
                            let newDocs = changedState.Documents

                            match action with
                            | Some(SelectMove pos) ->
                                let movedState = { newState with Cursor = pos }
                                let newDocs2 = newDocs |> Map.add docId movedState

                                { changedState with
                                    Documents = newDocs2
                                    CursorLine = pos.Line + 1
                                    CursorCol = pos.Column + 1 },
                                Cmd.none
                            | Some OpenSearch ->
                                { changedState with
                                    Documents = newDocs
                                    SearchState = { state.SearchState with IsOpen = true }
                                    BottomPanelTab = SearchTab },
                                Cmd.none
                            | None ->
                                { changedState with
                                    Documents = newDocs
                                    CursorLine = newState.Cursor.Line + 1
                                    CursorCol = newState.Cursor.Column + 1 },
                                Cmd.none

        | BuildProject -> beginProcess BuildOperation state

        | RunProject -> beginProcess RunOperation state

        | StopProject ->
            if ProcessState.canStop state.Process then
                { state with
                    Process =
                        { state.Process with
                            Status = ProcessStopping }
                    StatusMessage = "Deteniendo proceso..." },
                [ fun _ -> IdeRuntime.cancelRun () |> ignore ]
            else
                state, Cmd.none

        | ProcessOutputReceived(runId, timestamp, stream, text) when runId = state.Process.RunId ->
            let diagnostics =
                match FSharpCompiler.parseOutputLine text with
                | Some diagnostic -> (state.ErrorListState.Errors @ [ diagnostic ]) |> List.distinct
                | None -> state.ErrorListState.Errors

            let kind =
                match stream, state.Process.Operation with
                | StandardError, _ -> Error
                | StandardOutput, Some RunOperation -> Debug
                | StandardOutput, _ -> Build

            let message =
                { Timestamp = timestamp
                  Kind = kind
                  Text = sprintf "%s | %s" (ProcessRunner.streamName stream) text }

            { state with
                ReviewLines =
                    if state.LocalTask = Some LocalGitDiff && stream = StandardOutput then
                        (state.ReviewLines @ [ text ]) |> List.truncate 10000
                    else
                        state.ReviewLines
                ChangedFiles =
                    if
                        state.LocalTask = Some LocalGitStatus
                        && stream = StandardOutput
                        && text.Length > 3
                        && not (text.StartsWith "$ ")
                    then
                        state.ChangedFiles @ [ text ]
                    else
                        state.ChangedFiles
                ErrorListState =
                    { state.ErrorListState with
                        Errors = diagnostics }
                ErrorCount =
                    diagnostics
                    |> List.filter (fun item -> item.Severity = SeverityError)
                    |> List.length
                WarningCount =
                    diagnostics
                    |> List.filter (fun item -> item.Severity = SeverityWarning)
                    |> List.length
                BottomVisible = true
                BottomPanelTab = OutputTab
                OutputMessages = IdeModel.appendOutput message state.OutputMessages },
            Cmd.none

        | ProcessOutputReceived _ -> state, Cmd.none

        | ProcessCompleted(runId, timestamp, exitCode, cancelled, error) when runId = state.Process.RunId ->
            let kind =
                match state.Process.Operation with
                | Some RunOperation -> Debug
                | None
                | Some BuildOperation -> Build

            let nextProcess, outputKind, outputText, statusMessage =
                match error with
                | Some message ->
                    { state.Process with
                        Status = ProcessFailed message },
                    Error,
                    sprintf "error | %s" message,
                    "Error: " + message
                | None when cancelled ->
                    { state.Process with
                        Status = ProcessStopped },
                    Warning,
                    "stop | proceso cancelado",
                    "Proceso detenido."
                | None when exitCode = 0 ->
                    { state.Process with
                        Status = ProcessFinished 0 },
                    kind,
                    "exit | codigo 0",
                    "Finalizado (codigo 0)."
                | None ->
                    { state.Process with
                        Status = ProcessFinished exitCode },
                    Error,
                    sprintf "exit | codigo %d" exitCode,
                    sprintf "Fallo con codigo %d." exitCode

            let message =
                { Timestamp = timestamp
                  Kind = outputKind
                  Text = outputText }

            { state with
                Process = nextProcess
                BottomPanelTab = OutputTab
                OutputMessages = IdeModel.appendOutput message state.OutputMessages
                StatusMessage = statusMessage },
            Cmd.none

        | ProcessCompleted _ -> state, Cmd.none

        | ClearOutput -> { state with OutputMessages = [] }, Cmd.none

        | SaveProject when IdeModel.designExportError state |> Option.isSome ->
            { state with
                StatusMessage =
                    "El diseño no se puede cargar/exportar. Guardado bloqueado: "
                    + (IdeModel.designExportError state |> Option.defaultValue "") },
            Cmd.none

        | SaveProject when
            state.Project.ProjectFilePath.IsSome
            && not (state.Project.Files |> List.exists (fun file -> file.Kind = Designer))
            ->
            let documents =
                state.Documents
                |> Map.toList
                |> List.filter (fun (_, editor) -> CodeEditorState.isDirty editor)

            state,
            [ fun dispatch ->
                  let writes =
                      documents
                      |> List.map (fun (path, editor) ->
                          { Path = path
                            ExpectedText = editor.SavedText
                            Text = CodeEditorState.text editor })

                  let saved = writes |> List.map (fun write -> write.Path, write.Text) |> Map.ofList
                  let result = BufferProtection.saveBatch writes state.Project
                  dispatch (DocumentsSaved(saved, result)) ]

        | DocumentsSaved(documents, result) ->
            match result with
            | Result.Error message ->
                { state with
                    StatusMessage = "No se guardaron los documentos: " + message },
                Cmd.none
            | Ok() ->
                let saved =
                    documents
                    |> Map.fold
                        (fun current path text ->
                            updateWith executeCommand (SaveCompleted(path, text, Ok())) current |> fst)
                        state

                let saved =
                    match saved.PendingClose with
                    | Some pending when
                        saved.Project.Files
                        |> List.exists (fun file -> file.RelativePath = pending.FileId && not file.IsDirty)
                        ->
                        { saved with PendingClose = None } |> closeDocument pending.FileId
                    | _ -> saved

                saved, persistWorkspace saved

        | SaveProject ->
            match DesignerSerializer.serialize state.Designer.RootNode with
            | Result.Error message -> { state with StatusMessage = message }, Cmd.none
            | Ok design ->
                let documents =
                    state.Documents |> Map.map (fun _ editor -> CodeEditorState.text editor)

                let documents =
                    match CodeGenerator.generateViewModule "MainFormView" state.Designer.RootNode with
                    | Ok code -> Map.add IdeModel.generatedDocumentPath code documents
                    | Result.Error _ -> Map.remove IdeModel.generatedDocumentPath documents

                let command: Cmd<IdeMsg> =
                    [ fun dispatch ->
                          let result =
                              ProjectSystem.loadOptionalFile state.DesignDocumentPath state.Project
                              |> Result.bind (fun current ->
                                  let currentRoot = current |> Option.map DesignerSerializer.deserialize

                                  match currentRoot, state.SavedDesignerRoot with
                                  | None, None -> Ok current
                                  | Some(Ok root), Some expected when root = expected -> Ok current
                                  | _ ->
                                      Result.Error "Conflicto externo en el diseño; no se sobrescribio ningun archivo.")
                              |> Result.bind (fun currentDesign ->
                                  let writes =
                                      documents
                                      |> Map.toList
                                      |> List.map (fun (path, text) ->
                                          { Path = path
                                            ExpectedText =
                                              state.Documents
                                              |> Map.tryFind path
                                              |> Option.bind (fun editor -> editor.SavedText)
                                            Text = text })

                                  let projectWrite =
                                      if state.Project.ProjectFilePath.IsSome then
                                          []
                                      else
                                          [ { Path = state.Project.Name + ".fsproj"
                                              ExpectedText = None
                                              Text = ProjectSystem.generateFsproj state.Project } ]

                                  BufferProtection.saveBatch
                                      (writes
                                       @ [ { Path = state.DesignDocumentPath
                                             ExpectedText = currentDesign
                                             Text = design } ]
                                       @ projectWrite)
                                      state.Project)

                          dispatch (WorkspaceSaved(documents, state.Designer.RootNode, result)) ]

                { state with
                    StatusMessage = "Guardando proyecto y diseño..." },
                command

        | WorkspaceSaved(documents, savedDesign, result) ->
            match result with
            | Result.Error message ->
                { state with
                    StatusMessage = "No se pudo guardar el proyecto: " + message },
                Cmd.none
            | Ok() ->
                let saved =
                    documents
                    |> Map.fold
                        (fun current path content ->
                            updateWith executeCommand (SaveCompleted(path, content, Ok())) current |> fst)
                        state

                let saved =
                    { saved with
                        SavedDesignerRoot = Some savedDesign
                        Project =
                            { saved.Project with
                                ProjectFilePath =
                                    saved.Project.ProjectFilePath
                                    |> Option.orElse (
                                        Some(
                                            System.IO.Path.Combine(
                                                saved.Project.RootPath,
                                                saved.Project.Name + ".fsproj"
                                            )
                                        )
                                    ) }
                        StatusMessage = "Proyecto y diseño guardados." }

                let saved =
                    saved
                    |> IdeModel.setDesignerHistory saved.DesignerHistory
                    |> IdeModel.refreshGenerated

                let saved =
                    match saved.PendingClose with
                    | Some pending when
                        saved.Project.Files
                        |> List.exists (fun file -> file.RelativePath = pending.FileId && not file.IsDirty)
                        ->
                        { saved with PendingClose = None } |> closeDocument pending.FileId
                    | _ -> saved

                saved, persistWorkspace saved

        | SaveCompleted(fileId, savedText, result) ->
            match result with
            | Result.Ok() ->
                let newDocuments =
                    state.Documents
                    |> Map.change fileId (Option.map (CodeEditorState.markSaved savedText))

                let remainsDirty =
                    newDocuments |> Map.tryFind fileId |> Option.exists CodeEditorState.isDirty

                let newFiles =
                    state.Project.Files
                    |> List.map (fun f ->
                        if f.RelativePath = fileId then
                            { f with IsDirty = remainsDirty }
                        else
                            f)

                { state with
                    Documents = newDocuments
                    Project = { state.Project with Files = newFiles }
                    StatusMessage =
                        if remainsDirty then
                            sprintf "%s guardado; hay cambios posteriores." (System.IO.Path.GetFileName fileId)
                        else
                            sprintf "%s guardado." (System.IO.Path.GetFileName fileId)
                    OutputMessages =
                        state.OutputMessages
                        @ [ { Timestamp = ""
                              Kind = Info
                              Text = sprintf "%s guardado con exito." (System.IO.Path.GetFileName fileId) } ] },
                Cmd.none
            | Result.Error message ->
                { state with
                    StatusMessage = sprintf "No se pudo guardar %s: %s" (System.IO.Path.GetFileName fileId) message
                    OutputMessages =
                        state.OutputMessages
                        @ [ { Timestamp = ""
                              Kind = Error
                              Text = sprintf "Error al guardar %s: %s" (System.IO.Path.GetFileName fileId) message } ] },
                Cmd.none

        | ExportFSharpCode ->
            match DesignerSerializer.serialize state.Designer.RootNode with
            | Result.Error message -> { state with StatusMessage = message }, Cmd.none
            | Ok design ->
                let payload = JsonObject()
                payload.["design"] <- JsonNode.Parse design

                match executeCommand "export" (payload.ToJsonString()) with
                | Result.Error message -> { state with StatusMessage = message }, Cmd.none
                | Ok result ->
                    match result.TryGetProperty "code" with
                    | true, code when code.ValueKind = JsonValueKind.String ->
                        let newDocs, newProject = IdeModel.setGeneratedCode (code.GetString()) state

                        { state with
                            Documents = newDocs
                            Project =
                                { newProject with
                                    ActiveFile = Some IdeModel.generatedDocumentPath }
                            ActiveDocumentId = Some IdeModel.generatedDocumentPath
                            Mode = CodeView
                            StatusMessage = "Vista F# generada; MainForm.fs conserva tu logica." },
                        Cmd.none
                    | _ ->
                        { state with
                            StatusMessage = "El comando de exportacion no devolvio codigo." },
                        Cmd.none

        | ToggleErrorList ->
            let newVisible = not state.ErrorListState.IsVisible
            let newTab = if newVisible then ErrorsTab else state.BottomPanelTab

            { state with
                ErrorListState =
                    { state.ErrorListState with
                        IsVisible = newVisible }
                BottomPanelTab = newTab },
            Cmd.none

        | SearchQueryChanged query ->
            let matches =
                state.ActiveDocumentId
                |> Option.bind (fun fileId -> state.Documents |> Map.tryFind fileId)
                |> Option.map (IdeModel.findMatches query state.SearchState.CaseSensitive)
                |> Option.defaultValue []

            { state with
                SearchState =
                    { state.SearchState with
                        Query = query
                        Matches = matches
                        CurrentMatchIndex = 0
                        IsOpen = true }
                BottomPanelTab = SearchTab },
            Cmd.none

        | SearchReplacementChanged replacement ->
            { state with
                SearchState =
                    { state.SearchState with
                        Replacement = replacement } },
            Cmd.none

        | NavigateSearch delta ->
            match state.SearchState.Matches, state.ActiveDocumentId with
            | [], _
            | _, None -> state, Cmd.none
            | matches, Some fileId ->
                let count = matches.Length
                let index = (state.SearchState.CurrentMatchIndex + delta % count + count) % count
                let position = matches.[index]

                let documents =
                    state.Documents
                    |> Map.change
                        fileId
                        (Option.map (fun editor ->
                            { editor with
                                Cursor = position
                                Selection = None }))

                { state with
                    Documents = documents
                    SearchState =
                        { state.SearchState with
                            CurrentMatchIndex = index }
                    CursorLine = position.Line + 1
                    CursorCol = position.Column + 1 },
                Cmd.none

        | ReplaceSearchMatch ->
            match state.ActiveDocumentId, state.SearchState.Matches with
            | Some fileId, matches when not matches.IsEmpty ->
                match state.Documents |> Map.tryFind fileId with
                | Some editor ->
                    let index = min state.SearchState.CurrentMatchIndex (matches.Length - 1)
                    let startPosition = matches.[index]

                    let endPosition =
                        { startPosition with
                            Column = startPosition.Column + state.SearchState.Query.Length }

                    let selected =
                        { editor with
                            Cursor = endPosition
                            Selection =
                                Some
                                    { Start = startPosition
                                      End = endPosition } }

                    let changed = CodeEditor.handleTextInput state.SearchState.Replacement selected

                    let changedState, _ =
                        updateWith executeCommand (EditorChanged(fileId, changed)) state

                    updateWith executeCommand (SearchQueryChanged state.SearchState.Query) changedState
                | None -> state, Cmd.none
            | _ -> state, Cmd.none

        | ReplaceAllSearchMatches ->
            match state.ActiveDocumentId with
            | Some fileId when not (System.String.IsNullOrEmpty state.SearchState.Query) ->
                match state.Documents |> Map.tryFind fileId with
                | Some editor ->
                    let currentText = CodeEditorState.text editor

                    let comparison =
                        if state.SearchState.CaseSensitive then
                            System.StringComparison.Ordinal
                        else
                            System.StringComparison.OrdinalIgnoreCase

                    let replaced =
                        currentText.Replace(state.SearchState.Query, state.SearchState.Replacement, comparison)

                    let changed =
                        { editor with
                            Buffer = TextBuffer.ofString replaced
                            Cursor = { Line = 0; Column = 0 }
                            Selection = None
                            UndoStack = currentText :: editor.UndoStack
                            RedoStack = [] }

                    let changedState, _ =
                        updateWith executeCommand (EditorChanged(fileId, changed)) state

                    updateWith executeCommand (SearchQueryChanged state.SearchState.Query) changedState
                | None -> state, Cmd.none
            | _ -> state, Cmd.none

        | CloseSearch ->
            let state = IdeModel.focusWorkspace state

            { state with
                SearchState =
                    { state.SearchState with
                        IsOpen = false } },
            Cmd.none

    let update msg state =
        updateWith Commands.Registry.execute msg state
