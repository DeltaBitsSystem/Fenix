namespace Fenix.IDE

open System.Text.Json
open System.Text.Json.Nodes
open Fenix.Core
open Fenix.Render
open Fenix.Platform
open Fenix.Platform.Sdl
open Fenix.Presentation
open Fenix.Presentation.Skia.Sdl
open Fenix.Layout
open Fenix.Dsl
open Fenix.Dsl.Leaves
open Fenix.Dsl.Props
open Fenix.Controls
open Fenix.Controls.Editor
open Fenix.Elmish
open Fenix.Designer

type WorkspaceMode =
    | DesignerView
    | CodeView
    | SplitView

type BottomPanelTab =
    | OutputTab
    | ErrorsTab
    | SearchTab

type IdeState =
    { Project: FenixProject
      Designer: DesignerState
      DesignerHistory: DocumentHistory
      SavedDesignerRoot: DesignerNode option
      DesignerLoadError: string option
      Documents: Map<string, CodeEditorState>
      ActiveDocumentId: string option
      Mode: WorkspaceMode
      BottomPanelTab: BottomPanelTab
      ErrorListState: ErrorListState
      SearchState: SearchState
      OutputMessages: OutputMessage list
      StatusMessage: string
      ErrorCount: int
      WarningCount: int
      CursorLine: int
      CursorCol: int
      IsCompiling: bool
      FileTreeExpanded: Set<string> }

type IdeMsg =
    | SelectDesignerNode of id: string
    | UpdateProperty of nodeId: string * key: string * value: string
    | AddControl of kind: ControlKind
    | DeleteNode of nodeId: string
    | ApplyDesignerOperations of DocumentOperation list
    | UndoDesigner
    | RedoDesigner
    | DesignerLoaded of Result<string option, string>
    | SwitchMode of mode: WorkspaceMode
    | SwitchBottomPanel of tab: BottomPanelTab
    | OpenFile of path: string
    | InitialDocumentLoaded of path: string * result: Result<string, string>
    | DocumentLoaded of path: string * result: Result<string, string>
    | CloseFile of fileId: string
    | EditorChanged of fileId: string * CodeEditorState
    | EditorKeyDown of key: Fenix.Platform.Key * modifiers: Fenix.Platform.KeyModifiers
    | Compile
    | CompilationDone of CompileResult
    | RunProject
    | SaveProject
    | WorkspaceSaved of savedDocuments: Map<string, string> * savedDesign: DesignerNode * result: Result<unit, string>
    | SaveCompleted of fileId: string * savedText: string * result: Result<unit, string>
    | ExportFSharpCode
    | ToggleErrorList
    | Search
    | SearchQueryChanged of string
    | SearchReplacementChanged of string
    | NavigateSearch of int
    | ReplaceSearchMatch
    | ReplaceAllSearchMatches
    | CloseSearch
    | SetStatusMessage of string
    | ToggleFileTree of path: string

module Theme =
    let dark = ExtendedTheme.Default

    let menuBar = dark.Background
    let menuBarBorder = dark.Border.Default
    let toolbar = Color.rgb 24uy 24uy 27uy
    let surface = Color.rgb 24uy 24uy 27uy
    let surfaceBorder = Color.rgb 45uy 45uy 50uy
    let canvas = Color.rgb 18uy 18uy 20uy
    let canvasBorder = Color.rgb 63uy 63uy 70uy
    let sidebar = surface
    let sidebarBorder = surfaceBorder
    let statusBar = dark.Background
    let statusBarBorder = dark.Border.Default

    let textSecondary = Color.rgb 156uy 163uy 175uy
    let textMuted = Color.rgb 107uy 114uy 128uy
    let textDim = Color.rgb 200uy 200uy 200uy
    let accentBlue = dark.Accent.Primary
    let accentGreen = dark.Success
    let dangerRed = dark.Danger
    let selectedBg = Color.rgb 37uy 99uy 235uy

module Ide =
    let private generatedDocumentPath = "MainFormView.Generated.fs"
    let private designerDocumentPath = "MainForm.fenix.json"

    let private setGeneratedCode code state =
        let documents =
            match Map.tryFind generatedDocumentPath state.Documents with
            | Some editor when CodeEditorState.text editor = code -> state.Documents
            | Some editor ->
                state.Documents
                |> Map.add
                    generatedDocumentPath
                    { CodeEditorState.ofUnsavedText code with
                        SavedText = editor.SavedText }
            | None ->
                state.Documents
                |> Map.add generatedDocumentPath (CodeEditorState.ofUnsavedText code)

        let isDirty = documents.[generatedDocumentPath] |> CodeEditorState.isDirty

        let files =
            state.Project.Files
            |> List.map (fun file ->
                if file.RelativePath = generatedDocumentPath then
                    { file with IsDirty = isDirty }
                else
                    file)

        documents, { state.Project with Files = files }

    let private setDesignerHistory history state =
        let root = DocumentHistory.current history

        let selectedId =
            state.Designer.Selection.SelectedId
            |> Option.filter (fun id -> DesignerNode.findById id root |> Option.isSome)
            |> Option.defaultValue root.Id

        { state with
            DesignerHistory = history
            Project =
                { state.Project with
                    Files =
                        state.Project.Files
                        |> List.map (fun file ->
                            if file.RelativePath = designerDocumentPath then
                                { file with
                                    IsDirty = state.SavedDesignerRoot <> Some root }
                            else
                                file) }
            Designer =
                { state.Designer with
                    RootNode = root
                    Selection =
                        { SelectionState.empty with
                            SelectedId = Some selectedId } } }

    let private refreshGenerated state =
        match CodeGenerator.generateViewModule "MainFormView" state.Designer.RootNode with
        | Result.Error message -> { state with StatusMessage = message }
        | Ok code ->
            let documents, project = setGeneratedCode code state

            { state with
                Documents = documents
                Project = project }

    let private findMatches query caseSensitive (editorState: CodeEditorState) =
        TextSearch.findMatches query caseSensitive editorState.Buffer.Lines

    let init () =
        let designerState = DesignerState.initial

        let generatedCode =
            CodeGenerator.generateViewModule "MainFormView" designerState.RootNode
            |> function
                | Ok code -> code
                | Result.Error message -> invalidOp message

        let history =
            DocumentHistory.create designerState.RootNode
            |> function
                | Ok history -> history
                | Result.Error message -> invalidOp message

        let documentPath = "MainForm.fs"

        let project =
            { Name = "FenixDemoApp"
              ToolkitRootPath = Some(System.IO.Path.GetFullPath(System.IO.Path.Combine(__SOURCE_DIRECTORY__, "../..")))
              RootPath =
                System.IO.Path.Combine(
                    System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData),
                    "Fenix",
                    "Projects",
                    "FenixDemoApp"
                )
              Files =
                [ { RelativePath = generatedDocumentPath
                    Kind = FSharp
                    IsOpen = true
                    IsDirty = true }
                  { RelativePath = documentPath
                    Kind = FSharp
                    IsOpen = true
                    IsDirty = true }
                  { RelativePath = designerDocumentPath
                    Kind = Designer
                    IsOpen = false
                    IsDirty = true } ]
              ActiveFile = Some documentPath }

        let loadInitialDocument: Cmd<IdeMsg> =
            [ fun dispatch ->
                  ProjectSystem.loadFile documentPath project
                  |> fun result -> dispatch (InitialDocumentLoaded(documentPath, result))

                  ProjectSystem.loadFile generatedDocumentPath project
                  |> fun result -> dispatch (InitialDocumentLoaded(generatedDocumentPath, result))

                  ProjectSystem.loadOptionalFile designerDocumentPath project
                  |> fun result -> dispatch (DesignerLoaded result) ]

        { Project = project
          Designer = designerState
          DesignerHistory = history
          SavedDesignerRoot = None
          DesignerLoadError = None
          Documents =
            Map.ofList
                [ documentPath, CodeEditorState.ofUnsavedText CodeGenerator.applicationModule
                  generatedDocumentPath, CodeEditorState.ofUnsavedText generatedCode ]
          ActiveDocumentId = Some documentPath
          Mode = SplitView
          BottomPanelTab = OutputTab
          ErrorListState = ErrorListState.empty
          SearchState = SearchState.empty
          OutputMessages = []
          StatusMessage = "Fenix IDE v2.0 listo"
          ErrorCount = 0
          WarningCount = 0
          CursorLine = 1
          CursorCol = 1
          IsCompiling = false
          FileTreeExpanded = Set.empty },
        loadInitialDocument

    let rec update msg state =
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

            update (ApplyDesignerOperations [ operation ]) state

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
                update (ApplyDesignerOperations [ InsertNode(parent.Id, parent.Children.Length, newNode) ]) state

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

        | DeleteNode nodeId -> update (ApplyDesignerOperations [ RemoveNode nodeId ]) state

        | ApplyDesignerOperations operations ->
            match DocumentHistory.transact operations state.DesignerHistory with
            | Result.Error message -> { state with StatusMessage = message }, Cmd.none
            | Ok history ->
                state
                |> setDesignerHistory history
                |> fun state ->
                    { state with
                        StatusMessage = "Diseño actualizado." }
                    |> refreshGenerated,
                    Cmd.none

        | UndoDesigner ->
            state
            |> setDesignerHistory (DocumentHistory.undo state.DesignerHistory)
            |> refreshGenerated,
            Cmd.none

        | RedoDesigner ->
            state
            |> setDesignerHistory (DocumentHistory.redo state.DesignerHistory)
            |> refreshGenerated,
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
                    |> setDesignerHistory history
                    |> refreshGenerated,
                    Cmd.none
                | Result.Error message ->
                    { state with
                        DesignerLoadError = Some message
                        StatusMessage = "No se restauro el diseño; guardado bloqueado: " + message },
                    Cmd.none

        | SwitchMode mode -> { state with Mode = mode }, Cmd.none

        | SwitchBottomPanel tab -> { state with BottomPanelTab = tab }, Cmd.none

        | OpenFile path when path = designerDocumentPath ->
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
                    if path = generatedDocumentPath then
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
            (fileId = generatedDocumentPath || fileId = designerDocumentPath)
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
                update (if modifiers.Shift then RedoDesigner else UndoDesigner) state
            elif state.Mode = DesignerView && modifiers.Ctrl && key = KeyY then
                update RedoDesigner state
            else
                match state.ActiveDocumentId with
                | None -> state, Cmd.none
                | Some docId ->
                    if modifiers.Ctrl && key = KeyS then
                        update SaveProject state
                    elif modifiers.Ctrl && key = KeyW then
                        update (CloseFile docId) state
                    else
                        match state.Documents |> Map.tryFind docId with
                        | None -> state, Cmd.none
                        | Some editorState ->
                            let newState, action = CodeEditor.handleKeyDown key modifiers editorState
                            let changedState, _ = update (EditorChanged(docId, newState)) state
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
                    | Ok code -> Map.add generatedDocumentPath code documents
                    | Result.Error _ -> Map.remove generatedDocumentPath documents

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
                                  ProjectSystem.saveFile designerDocumentPath design state.Project)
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
                        (fun current path content -> update (SaveCompleted(path, content, Ok())) current |> fst)
                        state

                let saved =
                    { saved with
                        SavedDesignerRoot = Some savedDesign
                        StatusMessage = "Proyecto y diseño guardados." }

                saved |> setDesignerHistory saved.DesignerHistory |> refreshGenerated, Cmd.none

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

                match Commands.Registry.execute "export" (payload.ToJsonString()) with
                | Result.Error message -> { state with StatusMessage = message }, Cmd.none
                | Ok result ->
                    match result.TryGetProperty "code" with
                    | true, code when code.ValueKind = JsonValueKind.String ->
                        let newDocs, newProject = setGeneratedCode (code.GetString()) state

                        { state with
                            Documents = newDocs
                            Project =
                                { newProject with
                                    ActiveFile = Some generatedDocumentPath }
                            ActiveDocumentId = Some generatedDocumentPath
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

        | Search ->
            let newOpen = not state.SearchState.IsOpen

            { state with
                SearchState =
                    { state.SearchState with
                        IsOpen = newOpen }
                BottomPanelTab = if newOpen then SearchTab else state.BottomPanelTab },
            Cmd.none

        | SearchQueryChanged query ->
            let matches =
                state.ActiveDocumentId
                |> Option.bind (fun fileId -> state.Documents |> Map.tryFind fileId)
                |> Option.map (findMatches query state.SearchState.CaseSensitive)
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
                    let changedState, _ = update (EditorChanged(fileId, changed)) state
                    update (SearchQueryChanged state.SearchState.Query) changedState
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

                    let changedState, _ = update (EditorChanged(fileId, changed)) state
                    update (SearchQueryChanged state.SearchState.Query) changedState
                | None -> state, Cmd.none
            | _ -> state, Cmd.none

        | CloseSearch ->
            { state with
                SearchState =
                    { state.SearchState with
                        IsOpen = false } },
            Cmd.none

        | SetStatusMessage msg -> { state with StatusMessage = msg }, Cmd.none

        | ToggleFileTree path ->
            let newExpanded =
                if state.FileTreeExpanded.Contains path then
                    state.FileTreeExpanded |> Set.remove path
                else
                    state.FileTreeExpanded |> Set.add path

            { state with
                FileTreeExpanded = newExpanded },
            Cmd.none

    let private menuBar (dispatch: IdeMsg -> unit) : Element =
        hstack
            [ background { Color = Theme.menuBar }
              border
                  { Width = Theme.dark.BorderWidth
                    Color = Theme.menuBarBorder }
              align Align.Center
              paddingHorizontal 12f
              paddingVertical 6f
              gap 16f
              height 36f
              shrink 0f ]
            [ text
                  "Fenix IDE"
                  [ textStyle (
                        toTextStyle
                            { Theme.dark.Text.Primary with
                                Size = 14f
                                Color = Theme.accentBlue
                                Bold = true }
                    ) ]
              button
                  "Archivo"
                  [ height 24f
                    paddingVertical 2f
                    paddingHorizontal 8f
                    textStyle (toTextStyle Theme.dark.Text.Secondary)
                    onClick (fun () -> ()) ]
              button
                  "Editar"
                  [ height 24f
                    paddingVertical 2f
                    paddingHorizontal 8f
                    textStyle (toTextStyle Theme.dark.Text.Secondary)
                    onClick (fun () -> ()) ]
              button
                  "Ver"
                  [ height 24f
                    paddingVertical 2f
                    paddingHorizontal 8f
                    textStyle (toTextStyle Theme.dark.Text.Secondary)
                    onClick (fun () -> ()) ]
              button
                  "Ejecutar"
                  [ height 24f
                    paddingVertical 2f
                    paddingHorizontal 8f
                    textStyle (toTextStyle Theme.dark.Text.Secondary)
                    onClick (fun () -> dispatch Compile) ] ]

    let private toolBar (state: IdeState) (dispatch: IdeMsg -> unit) : Element =
        let historyButton label message available =
            button
                label
                [ height 24f
                  paddingHorizontal 6f
                  background { Color = Theme.surfaceBorder }
                  textStyle (
                      toTextStyle
                          { Theme.dark.Text.Secondary with
                              Size = 11f
                              Color = if available then Theme.textDim else Theme.textMuted }
                  )
                  onClick (fun () ->
                      if available then
                          dispatch message) ]

        hstack
            [ background { Color = Theme.toolbar }
              border
                  { Width = 1f
                    Color = Theme.surfaceBorder }
              align Align.Center
              paddingHorizontal 8f
              paddingVertical 4f
              gap 6f
              height 32f
              shrink 0f ]
            [ text
                  state.Project.Name
                  [ textStyle (
                        toTextStyle
                            { Theme.dark.Text.Secondary with
                                Size = 11f }
                    ) ]
              button
                  "Dis"
                  [ height 24f
                    paddingHorizontal 6f
                    background
                        { Color =
                            if state.Mode = DesignerView then
                                Theme.accentBlue
                            else
                                Theme.surfaceBorder }
                    textStyle (
                        toTextStyle
                            { Theme.dark.Text.Secondary with
                                Size = 11f }
                    )
                    onClick (fun () -> dispatch (SwitchMode DesignerView)) ]
              button
                  "Code"
                  [ height 24f
                    paddingHorizontal 6f
                    background
                        { Color =
                            if state.Mode = CodeView then
                                Theme.accentBlue
                            else
                                Theme.surfaceBorder }
                    textStyle (
                        toTextStyle
                            { Theme.dark.Text.Secondary with
                                Size = 11f }
                    )
                    onClick (fun () -> dispatch (SwitchMode CodeView)) ]
              button
                  "Split"
                  [ height 24f
                    paddingHorizontal 6f
                    background
                        { Color =
                            if state.Mode = SplitView then
                                Theme.accentBlue
                            else
                                Theme.surfaceBorder }
                    textStyle (
                        toTextStyle
                            { Theme.dark.Text.Secondary with
                                Size = 11f }
                    )
                    onClick (fun () -> dispatch (SwitchMode SplitView)) ]
              historyButton "Deshacer diseño" UndoDesigner (DocumentHistory.canUndo state.DesignerHistory)
              historyButton "Rehacer diseño" RedoDesigner (DocumentHistory.canRedo state.DesignerHistory)
              button
                  "Build"
                  [ height 24f
                    paddingHorizontal 6f
                    background { Color = Theme.surfaceBorder }
                    textStyle (
                        toTextStyle
                            { Theme.dark.Text.Secondary with
                                Size = 11f }
                    )
                    onClick (fun () -> dispatch Compile) ]
              button
                  "Run"
                  [ height 24f
                    paddingHorizontal 6f
                    background { Color = Theme.accentGreen }
                    textStyle (
                        toTextStyle
                            { Theme.dark.Text.OnAccent with
                                Size = 11f
                                Bold = true }
                    )
                    onClick (fun () -> dispatch RunProject) ]
              button
                  "Save"
                  [ height 24f
                    paddingHorizontal 6f
                    background { Color = Theme.surfaceBorder }
                    textStyle (
                        toTextStyle
                            { Theme.dark.Text.Secondary with
                                Size = 11f }
                    )
                    onClick (fun () -> dispatch SaveProject) ]
              button
                  "Export"
                  [ height 24f
                    paddingHorizontal 6f
                    background { Color = Theme.surfaceBorder }
                    textStyle (
                        toTextStyle
                            { Theme.dark.Text.Secondary with
                                Size = 11f }
                    )
                    onClick (fun () -> dispatch ExportFSharpCode) ]
              button
                  (sprintf "Err:%d" state.ErrorCount)
                  [ height 24f
                    paddingHorizontal 6f
                    background
                        { Color =
                            if state.ErrorListState.IsVisible then
                                Theme.accentBlue
                            else
                                Theme.surfaceBorder }
                    textStyle (
                        toTextStyle
                            { Theme.dark.Text.Secondary with
                                Size = 11f }
                    )
                    onClick (fun () -> dispatch ToggleErrorList) ] ]

    let private fileExplorer (state: IdeState) (dispatch: IdeMsg -> unit) : Element =
        vstack
            [ width 200f
              background { Color = Theme.sidebar }
              border
                  { Width = 1f
                    Color = Theme.sidebarBorder }
              cornerRadius 6f
              padding 8f
              gap 4f ]
            [ text
                  "Explorador"
                  [ textStyle (
                        toTextStyle
                            { Theme.dark.Text.Primary with
                                Size = 13f
                                Bold = true }
                    ) ]
              text
                  (sprintf "  %s" state.Project.Name)
                  [ textStyle
                        { FontFamily = "Arial"
                          Size = 12f
                          Color = Theme.accentBlue
                          Bold = true
                          Italic = false } ]
              for f in state.Project.Files do
                  let name = System.IO.Path.GetFileName f.RelativePath
                  let isActive = state.ActiveDocumentId = Some f.RelativePath

                  text
                      (sprintf "    %s" name)
                      [ textStyle
                            { FontFamily = "Arial"
                              Size = 12f
                              Color = (if isActive then Theme.textDim else Theme.textSecondary)
                              Bold = false
                              Italic = false }
                        onClick (fun () -> dispatch (OpenFile f.RelativePath)) ] ]

    let private documentTabs (state: IdeState) (dispatch: IdeMsg -> unit) : Element =
        let openFiles = state.Project.Files |> List.filter (fun f -> f.IsOpen)

        let tabs =
            openFiles
            |> List.map (fun f ->
                let name = System.IO.Path.GetFileName f.RelativePath
                let isActive = state.ActiveDocumentId = Some f.RelativePath
                let title = if f.IsDirty then sprintf "* %s" name else name

                hstack
                    [ height 26f
                      paddingHorizontal 4f
                      background { Color = if isActive then Theme.surface else Theme.canvas }
                      border
                          { Width = 1f
                            Color = if isActive then Theme.accentBlue else Theme.surfaceBorder } ]
                    [ button
                          title
                          [ height 24f
                            paddingHorizontal 8f
                            textStyle (
                                toTextStyle
                                    { Theme.dark.Text.Primary with
                                        FontFamily = "Arial"
                                        Size = 12f
                                        Color = (if isActive then Theme.textDim else Theme.textSecondary)
                                        Bold = isActive
                                        Italic = false }
                            )
                            onClick (fun () -> dispatch (OpenFile f.RelativePath)) ]
                      button
                          "x"
                          [ height 24f
                            width 20f
                            paddingHorizontal 2f
                            textStyle (toTextStyle Theme.dark.Text.Secondary)
                            onClick (fun () -> dispatch (CloseFile f.RelativePath)) ] ])

        if tabs.IsEmpty then
            vstack [] []
        else
            hstack
                [ background { Color = Theme.canvas }
                  border
                      { Width = 1f
                        Color = Theme.surfaceBorder }
                  align Align.Center
                  paddingHorizontal 4f
                  paddingVertical 2f
                  gap 2f
                  height 30f
                  shrink 0f ]
                tabs

    let private mainWorkspace (state: IdeState) (dispatch: IdeMsg -> unit) : Element =
        let designerView =
            DesignerCanvas.create state.Designer (fun id -> dispatch (SelectDesignerNode id)) [ grow 1f ]

        let codeView =
            match state.ActiveDocumentId with
            | Some docId ->
                match state.Documents |> Map.tryFind docId with
                | Some editorState ->
                    CodeEditor.create
                        editorState
                        (fun newState -> dispatch (EditorChanged(docId, newState)))
                        [ grow 1f ]
                | None -> text "Sin documento abierto" [ textStyle (toTextStyle Theme.dark.Text.Secondary) ]
            | None -> text "Sin documento abierto" [ textStyle (toTextStyle Theme.dark.Text.Secondary) ]

        match state.Mode with
        | DesignerView -> designerView
        | CodeView -> codeView
        | SplitView -> Splitter.create Theme.dark Horizontal 0.5f [ grow 1f ] designerView codeView

    let private bottomPanel (state: IdeState) (dispatch: IdeMsg -> unit) : Element =
        let tabBtn label isActive action =
            button
                label
                [ height 28f
                  paddingHorizontal 8f
                  background { Color = if isActive then Theme.accentBlue else Theme.surfaceBorder }
                  textStyle (toTextStyle Theme.dark.Text.Secondary)
                  onClick action ]

        let content =
            match state.BottomPanelTab with
            | OutputTab ->
                let msgs = state.OutputMessages |> List.rev |> List.truncate 50

                vstack
                    [ gap 2f; padding 4f; grow 1f; overflow Overflow.Scroll ]
                    [ for msg in msgs do
                          let color =
                              match msg.Kind with
                              | Info -> Theme.textMuted
                              | Warning -> Theme.dark.Warning
                              | Error -> Theme.dangerRed
                              | Build -> Theme.accentGreen
                              | Debug -> Theme.accentBlue

                          text
                              (sprintf "[%s] %s" msg.Timestamp msg.Text)
                              [ textStyle
                                    { FontFamily = "Consolas, monospace"
                                      Size = 12f
                                      Color = color
                                      Bold = false
                                      Italic = false } ] ]
            | ErrorsTab ->
                let errs = state.ErrorListState.Errors |> List.truncate 50

                vstack
                    [ gap 2f; padding 4f; grow 1f; overflow Overflow.Scroll ]
                    [ for err in errs do
                          let color =
                              match err.Severity with
                              | SeverityError -> Theme.dangerRed
                              | SeverityWarning -> Theme.dark.Warning
                              | SeverityInfo -> Theme.textMuted

                          text
                              err.Message
                              [ textStyle
                                    { FontFamily = "Consolas, monospace"
                                      Size = 12f
                                      Color = color
                                      Bold = false
                                      Italic = false } ] ]
            | SearchTab ->
                SearchPanel.create
                    Theme.dark
                    state.SearchState
                    [ grow 1f ]
                    (fun query -> dispatch (SearchQueryChanged query))
                    (fun replacement -> dispatch (SearchReplacementChanged replacement))
                    (fun _ _ -> dispatch ReplaceSearchMatch)
                    (fun _ _ -> dispatch ReplaceAllSearchMatches)
                    (fun delta -> dispatch (NavigateSearch delta))
                    (fun () -> dispatch CloseSearch)

        vstack
            [ background { Color = Theme.surface }
              border
                  { Width = 1f
                    Color = Theme.surfaceBorder }
              height 200f
              minHeight 100f
              shrink 0f ]
            [ hstack
                  [ gap 2f
                    paddingHorizontal 8f
                    paddingVertical 4f
                    background { Color = Theme.surface } ]
                  [ tabBtn "Output" (state.BottomPanelTab = OutputTab) (fun () ->
                        dispatch (SwitchBottomPanel OutputTab))
                    tabBtn "Errores" (state.BottomPanelTab = ErrorsTab) (fun () ->
                        dispatch (SwitchBottomPanel ErrorsTab))
                    tabBtn "Buscar" (state.BottomPanelTab = SearchTab) (fun () ->
                        dispatch (SwitchBottomPanel SearchTab)) ]
              content ]

    let private rightSidebar (state: IdeState) (dispatch: IdeMsg -> unit) : Element =
        vstack
            [ gap 8f; width 280f; heightFill ]
            [ ComponentTree.create state.Designer (fun id -> dispatch (SelectDesignerNode id)) [ height 200f ]
              PropertyInspector.create
                  state.Designer
                  (fun id k v -> dispatch (UpdateProperty(id, k, v)))
                  (fun id -> dispatch (DeleteNode id))
                  [ grow 1f ] ]

    let private statusBar (state: IdeState) : Element =
        hstack
            [ background { Color = Theme.statusBar }
              border
                  { Width = Theme.dark.BorderWidth
                    Color = Theme.statusBarBorder }
              align Align.Center
              height 32f
              shrink 0f
              paddingVertical 8f
              paddingHorizontal 12f
              justify Justify.SpaceBetween ]
            [ text
                  state.StatusMessage
                  [ textStyle (
                        toTextStyle
                            { Theme.dark.Text.Primary with
                                Size = 12f
                                Color = Theme.accentGreen
                                Bold = true }
                    ) ]
              text
                  "Skia raster (SDL3) | .NET 10"
                  [ textStyle (
                        toTextStyle
                            { Theme.dark.Text.Secondary with
                                Size = 11f
                                Color = Theme.textMuted }
                    ) ] ]

    let view (state: IdeState) (dispatch: IdeMsg -> unit) : Element =
        let leftSidebar =
            let toolbox =
                ToolboxPalette.create
                    (fun kind -> dispatch (AddControl kind))
                    [ grow 1f; background { Color = Theme.sidebar } ]

            vstack
                [ width 250f
                  minWidth 250f
                  shrink 0f
                  heightFill
                  background { Color = Theme.sidebar }
                  border
                      { Width = 1f
                        Color = Theme.sidebarBorder }
                  padding 8f
                  gap 4f
                  overflow Overflow.Scroll ]
                [ text
                      "Explorador"
                      [ shrink 0f
                        textStyle (
                            toTextStyle
                                { Theme.dark.Text.Primary with
                                    Size = 13f
                                    Bold = true }
                        ) ]
                  text
                      state.Project.Name
                      [ shrink 0f
                        textStyle
                            { FontFamily = "Arial"
                              Size = 12f
                              Color = Theme.accentBlue
                              Bold = true
                              Italic = false } ]
                  for f in state.Project.Files do
                      let name = System.IO.Path.GetFileName f.RelativePath
                      let isActive = state.ActiveDocumentId = Some f.RelativePath

                      text
                          (sprintf "  %s" name)
                          [ shrink 0f
                            textStyle
                                { FontFamily = "Arial"
                                  Size = 12f
                                  Color = (if isActive then Theme.textDim else Theme.textSecondary)
                                  Bold = false
                                  Italic = false }
                            onClick (fun () -> dispatch (OpenFile f.RelativePath)) ]
                  text
                      "Herramientas"
                      [ shrink 0f
                        textStyle (
                            toTextStyle
                                { Theme.dark.Text.Primary with
                                    Size = 13f
                                    Bold = true }
                        ) ]
                  toolbox ]

        let rightSidebar =
            vstack
                [ width 280f
                  minWidth 280f
                  shrink 0f
                  heightFill
                  background { Color = Theme.sidebar }
                  border
                      { Width = 1f
                        Color = Theme.sidebarBorder }
                  padding 8f
                  gap 4f ]
                [ ComponentTree.create
                      state.Designer
                      (fun id -> dispatch (SelectDesignerNode id))
                      [ height 200f; shrink 0f ]
                  PropertyInspector.create
                      state.Designer
                      (fun id k v -> dispatch (UpdateProperty(id, k, v)))
                      (fun id -> dispatch (DeleteNode id))
                      [ grow 1f ] ]

        vstack
            [ background { Color = Theme.canvas }; padding 0f; gap 0f ]
            [ menuBar dispatch
              toolBar state dispatch
              documentTabs state dispatch
              hstack
                  [ gap 0f; grow 1f; heightFill; overflow Overflow.Hidden ]
                  [ leftSidebar
                    vstack
                        [ grow 1f; gap 0f; heightFill; widthFill ]
                        [ mainWorkspace state dispatch; bottomPanel state dispatch ]
                    rightSidebar ]
              statusBar state ]

module Program =
    let private runStudio () =
        Logger.setSink (StdErrSink(LogLevel.Debug, []) :> ILogSink)
        Logger.info LogArea.Platform (obj ()) "Fenix IDE starting"
        let program = Program.mkProgram Ide.init Ide.update Ide.view
        use application = new SdlApplicationHost()

        let host =
            (application :> IApplicationHost)
                .CreateWindow("Fenix Studio IDE & GUI Designer", { Width = 1280f; Height = 800f })

        use presenter = new SkiaSdlPresenter(host)

        let mapInput evt =
            match evt with
            | Fenix.Platform.Key keyEvent when keyEvent.Modifiers.Ctrl && keyEvent.Key = KeyS ->
                Some(IdeMsg.EditorKeyDown(keyEvent.Key, keyEvent.Modifiers))
            | Fenix.Platform.Key keyEvent when keyEvent.Modifiers.Ctrl && keyEvent.Key = KeyW ->
                Some(IdeMsg.EditorKeyDown(keyEvent.Key, keyEvent.Modifiers))
            | Fenix.Platform.Key keyEvent when keyEvent.Modifiers.Ctrl && keyEvent.Key = KeyF ->
                Some(IdeMsg.EditorKeyDown(keyEvent.Key, keyEvent.Modifiers))
            | Fenix.Platform.Key keyEvent when keyEvent.Modifiers.Ctrl && (keyEvent.Key = KeyZ || keyEvent.Key = KeyY) ->
                Some(IdeMsg.EditorKeyDown(keyEvent.Key, keyEvent.Modifiers))
            | _ -> None

        Render.run host presenter Theme.canvas Theme.dark mapInput Ide.view program
        0

    [<EntryPoint>]
    let main args =
        match args with
        | [||] -> runStudio ()
        | [| "--help" |]
        | [| "-h" |] ->
            System.Console.Out.WriteLine Commands.CommandCli.usage
            0
        | args when args.Length > 0 && (args.[0] = "commands" || args.[0] = "command") ->
            Commands.CommandCli.run args System.Console.Out System.Console.Error
        | _ -> DesignCli.run args System.Console.Out
