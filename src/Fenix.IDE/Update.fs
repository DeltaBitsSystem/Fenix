namespace Fenix.IDE

open System.Text.Json
open System.Text.Json.Nodes
open Fenix.Controls
open Fenix.Controls.Editor
open Fenix.Designer
open Fenix.Elmish
open Fenix.Platform

module Ide =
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

        state, loadInitialDocument @ loadRecentProjects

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

    let private persistWorkspace (state: IdeState) : Cmd<IdeMsg> =
        [ fun _ ->
              ProjectSystem.Workspace.save state.Project.RootPath (IdeModel.workspaceState state)
              |> ignore ]

    let private startProcess (operation: ProcessOperation) (runId: int) (projectFile: string) : Cmd<IdeMsg> =
        [ fun dispatch ->
              let token = IdeRuntime.beginRun ()
              let request = ProcessRunner.request operation projectFile

              let timestamp () =
                  System.DateTime.Now.ToString("HH:mm:ss")

              let post (line: ProcessOutputLine) =
                  let stamp = timestamp ()

                  IdeRuntime.post (fun () -> dispatch (ProcessOutputReceived(runId, stamp, line.Stream, line.Text)))

              System.Threading.Tasks.Task.Run(
                  System.Action(fun () ->
                      post
                          { Stream = StandardOutput
                            Text = sprintf "$ dotnet %s" (String.concat " " request.Arguments) }

                      let result =
                          try
                              ProcessRunner.run post token request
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
        if ProcessState.isActive state.Process then
            { state with
                StatusMessage = "Hay un proceso en ejecucion; detenlo antes de continuar." },
            Cmd.none
        else
            match ProcessState.projectFile state.Project with
            | Result.Error message ->
                { state with
                    Process =
                        { state.Process with
                            Status = ProcessFailed message
                            Operation = Some operation }
                    StatusMessage = message },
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
                    StatusMessage = message },
                startProcess operation runId projectFile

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

    let rec private updateWith (executeCommand: string -> string -> Result<JsonElement, string>) msg state =
        match msg with
        | SelectDesignerNode id ->
            let newSelection =
                { state.Designer.Selection with
                    SelectedId = Some id }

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

            updateWith executeCommand (ApplyDesignerOperations [ operation ]) state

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
                    Cmd.none
                | Result.Error message ->
                    { state with
                        DesignerLoadError = Some message
                        StatusMessage = "No se restauro el diseño; guardado bloqueado: " + message },
                    Cmd.none

        | SwitchMode mode -> { state with Mode = mode }, Cmd.none

        | SwitchBottomPanel tab -> { state with BottomPanelTab = tab }, Cmd.none

        | ToggleFileMenu ->
            { state with
                FileMenuOpen = not state.FileMenuOpen },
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

            { state with
                FileMenuOpen = false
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
                              Commands.ProjectActions.createProject path name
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

        | ProjectDialogCancel -> { state with ProjectDialog = None }, Cmd.none

        | ProjectDialogCompleted result ->
            match result with
            | Result.Error message ->
                match state.ProjectDialog with
                | Some dialog ->
                    { state with
                        ProjectDialog = Some { dialog with Error = Some message }
                        StatusMessage = message },
                    Cmd.none
                | None -> { state with StatusMessage = message }, Cmd.none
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
                                  |> fun result -> dispatch (DocumentLoaded(file.RelativePath, result))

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
                        Designer = designer
                        DesignerHistory = designerHistory
                        Documents = Map.empty
                        ActiveDocumentId = activeFile
                        DesignDocumentPath = designDocumentPath
                        DesignerLoadError = None
                        SavedDesignerRoot = None
                        FileMenuOpen = false
                        ProjectDialog = None
                        PendingClose = None
                        FilePrompt = None
                        Process =
                            { ProcessState.initial with
                                RunId = state.Process.RunId + 1 }
                        RecentProjects =
                            project.RootPath :: state.RecentProjects
                            |> List.distinct
                            |> List.truncate ProjectSystem.maxRecentProjects
                        StatusMessage = sprintf "Proyecto '%s' abierto." project.Name }

                next, loadTabs @ persistWorkspace next @ cancelProcess

        | OpenProjectPath path ->
            { state with
                FileMenuOpen = false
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

            { state with
                FileMenuOpen = false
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

        | FilePromptCancel -> { state with FilePrompt = None }, Cmd.none

        | FilePromptSubmit ->
            match state.FilePrompt, state.ActiveDocumentId with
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
            { state with
                PendingClose = None
                StatusMessage = "Cierre cancelado." },
            Cmd.none

        | OpenFile path when path = state.DesignDocumentPath ->
            state,
            [ fun dispatch ->
                  ProjectSystem.loadOptionalFile path state.Project
                  |> fun result -> dispatch (DesignerLoaded result) ]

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
                        StatusMessage = sprintf "Archivo '%s' abierto" (System.IO.Path.GetFileName path) }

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

        | DocumentLoaded(path, result) ->
            match result with
            | Result.Ok content ->
                let files =
                    state.Project.Files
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
                        Project =
                            { state.Project with
                                Files = files
                                ActiveFile = Some path }
                        StatusMessage = sprintf "Archivo '%s' abierto" (System.IO.Path.GetFileName path) }

                loaded, persistWorkspace loaded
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
                        updateWith executeCommand SaveProject state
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

        | SaveProject when state.DesignerLoadError.IsSome ->
            { state with
                StatusMessage =
                    "El diseño existente no se pudo cargar. Corrigelo antes de guardar para no sobrescribirlo." },
            Cmd.none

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
                              documents
                              |> Map.toList
                              |> List.fold
                                  (fun result (path, content) ->
                                      result
                                      |> Result.bind (fun () -> ProjectSystem.saveFile path content state.Project))
                                  (Ok())
                              |> Result.bind (fun () ->
                                  ProjectSystem.saveFile state.DesignDocumentPath design state.Project)
                              |> Result.bind (fun () -> ProjectSystem.saveProject state.Project)
                              |> Result.bind (fun () ->
                                  ProjectSystem.Workspace.save state.Project.RootPath (IdeModel.workspaceState state))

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
                        StatusMessage = "Proyecto y diseño guardados." }

                let saved =
                    saved
                    |> IdeModel.setDesignerHistory saved.DesignerHistory
                    |> IdeModel.refreshGenerated

                let saved =
                    match saved.PendingClose with
                    | Some pending -> { saved with PendingClose = None } |> closeDocument pending.FileId
                    | None -> saved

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
                        @ [ { Timestamp = System.DateTime.Now.ToString("HH:mm:ss")
                              Kind = Info
                              Text = sprintf "%s guardado con exito." (System.IO.Path.GetFileName fileId) } ] },
                Cmd.none
            | Result.Error message ->
                { state with
                    StatusMessage = sprintf "No se pudo guardar %s: %s" (System.IO.Path.GetFileName fileId) message
                    OutputMessages =
                        state.OutputMessages
                        @ [ { Timestamp = System.DateTime.Now.ToString("HH:mm:ss")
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
            { state with
                SearchState =
                    { state.SearchState with
                        IsOpen = false } },
            Cmd.none

    let update msg state =
        updateWith Commands.Registry.execute msg state
