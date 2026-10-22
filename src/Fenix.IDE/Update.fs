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

        state, loadInitialDocument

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

        | OpenFile path when path = IdeModel.designerDocumentPath ->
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

                { state with
                    Project =
                        { state.Project with
                            Files = files
                            ActiveFile = Some path }
                    ActiveDocumentId = Some path
                    StatusMessage = sprintf "Archivo '%s' abierto" (System.IO.Path.GetFileName path) },
                Cmd.none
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

                { state with
                    Documents = state.Documents |> Map.add path (CodeEditorState.ofText content)
                    ActiveDocumentId = Some path
                    Project =
                        { state.Project with
                            Files = files
                            ActiveFile = Some path }
                    StatusMessage = sprintf "Archivo '%s' abierto" (System.IO.Path.GetFileName path) },
                Cmd.none
            | Result.Error message ->
                { state with
                    StatusMessage = sprintf "No se pudo abrir %s: %s" (System.IO.Path.GetFileName path) message },
                Cmd.none

        | CloseFile fileId ->
            let isDirty =
                state.Project.Files
                |> List.tryFind (fun f -> f.RelativePath = fileId)
                |> Option.exists (fun f -> f.IsDirty)

            if isDirty then
                { state with
                    StatusMessage = sprintf "Guarda %s antes de cerrarlo." fileId },
                Cmd.none
            else
                let newDocs = state.Documents |> Map.remove fileId

                let newActive =
                    if state.ActiveDocumentId = Some fileId then
                        newDocs |> Map.tryPick (fun k _ -> Some k)
                    else
                        state.ActiveDocumentId

                let newProject =
                    { state.Project with
                        Files =
                            state.Project.Files
                            |> List.map (fun f ->
                                if f.RelativePath = fileId then
                                    { f with IsOpen = false }
                                else
                                    f)
                        ActiveFile = newActive }

                { state with
                    Documents = newDocs
                    ActiveDocumentId = newActive
                    Project = newProject
                    StatusMessage = sprintf "Archivo '%s' cerrado" (System.IO.Path.GetFileName fileId) },
                Cmd.none

        | EditorChanged(fileId, editorState) when
            (fileId = IdeModel.generatedDocumentPath
             || fileId = IdeModel.designerDocumentPath)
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

        | Compile ->
            { state with
                IsCompiling = true
                StatusMessage = "Compilando..." },
            Cmd.none

        | CompilationDone result ->
            let errors = result.Errors @ result.Warnings
            let errCount = result.Errors |> List.length
            let warnCount = result.Warnings |> List.length
            let outputKind = if result.Success then Build else Error

            let outputText =
                if result.Success then
                    "Compilacion exitosa"
                else
                    sprintf "%d errores, %d advertencias" errCount warnCount

            { state with
                IsCompiling = false
                ErrorCount = errCount
                WarningCount = warnCount
                ErrorListState =
                    { state.ErrorListState with
                        Errors = errors }
                OutputMessages =
                    state.OutputMessages
                    @ [ { Timestamp = System.DateTime.Now.ToString("HH:mm:ss")
                          Kind = outputKind
                          Text = outputText } ]
                StatusMessage =
                    if result.Success then
                        "Compilacion exitosa"
                    else
                        sprintf "Compilacion fallida: %d errores" errCount },
            Cmd.none

        | RunProject ->
            { state with
                StatusMessage = "Ejecutando proyecto..."
                OutputMessages =
                    state.OutputMessages
                    @ [ { Timestamp = System.DateTime.Now.ToString("HH:mm:ss")
                          Kind = Debug
                          Text = "Ejecutando proyecto Fenix..." } ] },
            Cmd.none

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
                                  ProjectSystem.saveFile IdeModel.designerDocumentPath design state.Project)
                              |> Result.bind (fun () -> ProjectSystem.saveProject state.Project)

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

                saved
                |> IdeModel.setDesignerHistory saved.DesignerHistory
                |> IdeModel.refreshGenerated,
                Cmd.none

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
