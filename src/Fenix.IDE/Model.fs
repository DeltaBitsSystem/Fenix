namespace Fenix.IDE

open System.IO
open Fenix.Core
open Fenix.Controls
open Fenix.Controls.Editor
open Fenix.Designer
open Fenix.Dsl

type WorkspaceMode =
    | DesignerView
    | CodeView
    | SplitView

type BottomPanelTab =
    | OutputTab
    | ErrorsTab
    | SearchTab

type ProcessStatus =
    | ProcessIdle
    | ProcessBuilding
    | ProcessRunning
    | ProcessStopping
    | ProcessFinished of exitCode: int
    | ProcessStopped
    | ProcessFailed of error: string

type ProcessState =
    { RunId: int
      Status: ProcessStatus
      Operation: ProcessOperation option
      ProjectFile: string option
      ProjectDirectory: string option }

module ProcessState =
    let initial =
        { RunId = 0
          Status = ProcessIdle
          Operation = None
          ProjectFile = None
          ProjectDirectory = None }

    let isActive state =
        match state.Status with
        | ProcessBuilding
        | ProcessRunning
        | ProcessStopping -> true
        | ProcessIdle
        | ProcessFinished _
        | ProcessStopped
        | ProcessFailed _ -> false

    let canStop state =
        match state.Status with
        | ProcessBuilding
        | ProcessRunning -> true
        | ProcessIdle
        | ProcessStopping
        | ProcessFinished _
        | ProcessStopped
        | ProcessFailed _ -> false

    let projectFile (project: FenixProject) : Result<string, string> =
        match project.ProjectFilePath with
        | Some path when File.Exists path -> Ok path
        | _ ->
            try
                match Directory.GetFiles(project.RootPath, "*.fsproj") |> Array.sort with
                | [| projectFile |] -> Ok projectFile
                | [||] -> Result.Error "El proyecto no tiene un archivo .fsproj; guardalo antes de compilar."
                | _ -> Result.Error "Hay varios archivos .fsproj; guarda el proyecto para fijar uno."
            with ex ->
                Result.Error ex.Message

    let statusText state =
        match state.Status with
        | ProcessIdle -> "Proceso inactivo"
        | ProcessBuilding -> "Compilando..."
        | ProcessRunning -> "Ejecutando..."
        | ProcessStopping -> "Deteniendo..."
        | ProcessFinished 0 -> "Finalizado (codigo 0)"
        | ProcessFinished exitCode -> sprintf "Fallo con codigo %d" exitCode
        | ProcessStopped -> "Proceso detenido"
        | ProcessFailed error -> "Error: " + error


type ProjectDialogMode =
    | CreateProject
    | OpenProject

type ProjectDialog =
    { Mode: ProjectDialogMode
      Path: string
      Name: string
      Error: string option }

type FilePromptMode =
    | NewFile
    | RenameFile
    | DeleteFile

type FilePrompt =
    { Mode: FilePromptMode
      Path: string
      Error: string option }

type PendingClose = { FileId: string }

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
      Process: ProcessState
      DesignDocumentPath: string
      FileMenuOpen: bool
      RecentProjects: string list
      ProjectDialog: ProjectDialog option
      FilePrompt: FilePrompt option
      PendingClose: PendingClose option }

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
    | RunProject
    | StopProject
    | BuildProject
    | ProcessOutputReceived of runId: int * timestamp: string * stream: ProcessStream * text: string
    | ProcessCompleted of runId: int * timestamp: string * exitCode: int * cancelled: bool * error: string option
    | ClearOutput
    | SaveProject
    | WorkspaceSaved of savedDocuments: Map<string, string> * savedDesign: DesignerNode * result: Result<unit, string>
    | SaveCompleted of fileId: string * savedText: string * result: Result<unit, string>
    | ExportFSharpCode
    | ToggleErrorList
    | SearchQueryChanged of string
    | SearchReplacementChanged of string
    | NavigateSearch of int
    | ReplaceSearchMatch
    | ReplaceAllSearchMatches
    | CloseSearch
    | ToggleFileMenu
    | ShowProjectDialog of mode: ProjectDialogMode
    | ProjectDialogPathChanged of path: string
    | ProjectDialogNameChanged of name: string
    | ProjectDialogSubmit
    | ProjectDialogCancel
    | ProjectDialogCompleted of result: Result<ProjectOpenResult, string>
    | OpenProjectPath of path: string
    | RecentProjectsLoaded of projects: string list
    | ShowFilePrompt of mode: FilePromptMode
    | FilePromptPathChanged of path: string
    | FilePromptSubmit
    | FilePromptCancel
    | FileOperationCompleted of operation: FileOperation * result: Result<ProjectSnapshot, string>
    | PendingCloseSave
    | PendingCloseDiscard
    | PendingCloseCancel

module internal Theme =
    let dark = ExtendedTheme.Default

    let menuBar = dark.Background
    let menuBarBorder = dark.Border.Default
    let toolbar = Color.rgb 24uy 24uy 27uy
    let surface = Color.rgb 24uy 24uy 27uy
    let surfaceBorder = Color.rgb 45uy 45uy 50uy
    let canvas = Color.rgb 18uy 18uy 20uy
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

module internal IdeModel =
    let generatedDocumentPath = "MainFormView.Generated.fs"
    let designerDocumentPath = "MainForm.fenix.json"
    let documentPath = "MainForm.fs"
    let maxOutputMessages = 1000

    let appendOutput message messages =
        let next = messages @ [ message ]

        if next.Length > maxOutputMessages then
            next |> List.skip (next.Length - maxOutputMessages)
        else
            next

    let setGeneratedCode code state =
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

        let files =
            if files |> List.exists (fun file -> file.RelativePath = generatedDocumentPath) then
                files
            else
                files
                @ [ { RelativePath = generatedDocumentPath
                      Kind = FSharp
                      IsOpen = false
                      IsDirty = isDirty } ]

        documents, { state.Project with Files = files }

    let setDesignerHistory history state =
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
                            if file.RelativePath = state.DesignDocumentPath then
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

    let refreshGenerated state =
        match CodeGenerator.generateViewModule "MainFormView" state.Designer.RootNode with
        | Result.Error message -> { state with StatusMessage = message }
        | Ok code ->
            let documents, project = setGeneratedCode code state

            { state with
                Documents = documents
                Project = project }

    let findMatches query caseSensitive (editorState: CodeEditorState) =
        TextSearch.findMatches query caseSensitive editorState.Buffer.Lines

    let projectFile (relativePath: string) =
        { RelativePath = relativePath
          Kind = ProjectSystem.fileKind relativePath
          IsOpen = false
          IsDirty = false }

    let workspaceState state =
        { Version = ProjectSystem.workspaceVersion
          OpenTabs =
            state.Project.Files
            |> List.filter (fun file -> file.IsOpen)
            |> List.map (fun file -> file.RelativePath)
          ActiveFile = state.ActiveDocumentId }

    let projectFromSnapshot (snapshot: ProjectSnapshot) (workspace: WorkspaceState) =
        let paths =
            snapshot.Files @ (snapshot.DesignDocument |> Option.toList) |> List.distinct

        let openTabs = Set.ofList workspace.OpenTabs

        let activeFile =
            workspace.ActiveFile
            |> Option.filter (fun path -> paths |> List.contains path)
            |> Option.orElse (paths |> List.tryHead)

        let files =
            paths
            |> List.map (fun path ->
                { projectFile path with
                    IsOpen = openTabs.Contains path || Some path = activeFile })

        { Name = snapshot.Name
          RootPath = snapshot.RootPath
          ProjectFilePath = Some snapshot.ProjectFilePath
          ToolkitRootPath = None
          Files = files
          ActiveFile = activeFile },
        activeFile

    let private initialProject () =
        { Name = "FenixDemoApp"
          ProjectFilePath = None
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

    let initialState () =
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

        { Project = initialProject ()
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
          Process = ProcessState.initial
          DesignDocumentPath = designerDocumentPath
          FileMenuOpen = false
          RecentProjects = []
          ProjectDialog = None
          FilePrompt = None
          PendingClose = None }
