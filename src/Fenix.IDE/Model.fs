namespace Fenix.IDE

open System.IO
open Fenix.Core
open Fenix.Controls
open Fenix.Controls.Editor
open Fenix.Designer
open Fenix.Dsl
open Fenix.Terminal

type WorkspaceMode =
    | DesignerView
    | CodeView
    | SplitView
    | ReviewView

type BottomPanelTab =
    | OutputTab
    | ErrorsTab
    | SearchTab
    | TerminalTab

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
        | None when project.Files.IsEmpty -> Result.Error(Loc.t "Abrí o creá un proyecto primero.")
        | Some path -> Ok path
        | None -> Result.Error(Loc.t "El proyecto no tiene un archivo .fsproj; guardalo antes de compilar.")

    let statusText state =
        match state.Status with
        | ProcessIdle -> (Loc.t "Proceso inactivo")
        | ProcessBuilding -> (Loc.t "Compilando…")
        | ProcessRunning -> (Loc.t "Ejecutando…")
        | ProcessStopping -> (Loc.t "Deteniendo…")
        | ProcessFinished 0 -> (Loc.t "Finalizado (código 0)")
        | ProcessFinished exitCode -> sprintf (Loc.fmt "Falló con código %d") exitCode
        | ProcessStopped -> (Loc.t "Proceso detenido")
        | ProcessFailed error -> sprintf (Loc.fmt "Error: %s") error

type TerminalSessionId = TerminalSessionId of int

type TerminalStatus =
    | TerminalSessionStarting
    | TerminalSessionRunning
    | TerminalSessionExited of TerminalExit
    | TerminalSessionFailed of string

type TerminalSessionInfo =
    { Id: TerminalSessionId
      Title: string
      Status: TerminalStatus
      ProcessId: int option
      Size: TerminalSize
      Revision: int64
      WorkingDirectory: string }

type TerminalPanelState =
    { Sessions: TerminalSessionInfo list
      Active: TerminalSessionId option
      Focused: bool
      ScrollOffset: int
      Selection: TerminalSelection option
      PendingSize: TerminalSize option
      NextId: int
      ViewStates: Map<TerminalSessionId, TerminalViewState> }

module TerminalPanelState =
    let empty =
        { Sessions = []
          Active = None
          Focused = false
          ScrollOffset = 0
          Selection = None
          PendingSize = None
          NextId = 1
          ViewStates = Map.empty }

    let session (id: TerminalSessionId) (state: TerminalPanelState) =
        state.Sessions |> List.tryFind (fun session -> session.Id = id)

    let update
        (id: TerminalSessionId)
        (change: TerminalSessionInfo -> TerminalSessionInfo)
        (state: TerminalPanelState)
        =
        { state with
            Sessions =
                state.Sessions
                |> List.map (fun session -> if session.Id = id then change session else session) }

    let remove (id: TerminalSessionId) (state: TerminalPanelState) =
        let sessions = state.Sessions |> List.filter (fun session -> session.Id <> id)

        { state with
            Sessions = sessions
            Active =
                match state.Active with
                | Some active when active = id -> sessions |> List.tryHead |> Option.map (fun session -> session.Id)
                | other -> other
            Selection = None
            ScrollOffset = 0
            ViewStates = state.ViewStates.Remove id }

module TerminalSessionId =
    let key (TerminalSessionId id) = sprintf "terminal.%d" id

type TerminalSettings =
    { Shell: string option
      Arguments: string list
      FontSize: float32
      ScrollbackLines: int
      CopyOnSelect: bool
      MiddleClickPaste: bool
      ConfirmMultilinePaste: bool }

module TerminalSettings =
    let defaults =
        { Shell = None
          Arguments = []
          FontSize = 13f
          ScrollbackLines = TerminalLimits.DefaultScrollbackLines
          CopyOnSelect = false
          MiddleClickPaste = false
          ConfirmMultilinePaste = true }

    let shell (settings: TerminalSettings) =
        match settings.Shell with
        | Some value when not (System.String.IsNullOrWhiteSpace value) -> Some value
        | _ ->
            let overrideValue = System.Environment.GetEnvironmentVariable "FENIX_SHELL"

            if System.String.IsNullOrWhiteSpace overrideValue then
                None
            else
                Some overrideValue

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

type StudioPanel =
    | ExplorerPanel
    | PackagesPanel
    | ChangesPanel
    | SettingsPanel
    | TasksPanel

type RightPanelTab =
    | AgentTab
    | InspectorTab

type LocalAction =
    | LocalTests
    | LocalGitStatus
    | LocalGitDiff
    | LocalPackagesList
    | LocalPackagesSearch
    | LocalPackageChange of action: string

type TaskDraft =
    { Title: string
      Objective: string
      Acceptance: string
      Model: string
      Mode: TaskMode
      CandidateProject: string
      CandidateArguments: string
      AutoStart: bool }

type TaskContextOptions =
    { IncludeValidations: bool
      IncludeDiff: bool
      IncludeActiveFile: bool }

type TaskPendingAction =
    | PendingApplyTask
    | PendingDiscardTask
    | PendingRevertTask

module TaskDraft =
    let initial =
        { Title = ""
          Objective = ""
          Acceptance = "Compila, los tests pasan y no hay regresiones"
          Model = "deepseek-chat"
          Mode = LiveTask
          CandidateProject = ""
          CandidateArguments = ""
          AutoStart = false }

    let contextDefaults =
        { IncludeValidations = true
          IncludeDiff = true
          IncludeActiveFile = true }

type StudioMenu =
    | FileMenu
    | EditMenu
    | ViewMenu
    | NavigateMenu
    | ProjectMenu
    | BuildMenu
    | CodeMenu
    | AgentMenu
    | HelpMenu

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
      Terminal: TerminalPanelState
      TerminalSettings: TerminalSettings
      DesignDocumentPath: string
      OpenMenu: StudioMenu option
      RecentProjects: string list
      ProjectDialog: ProjectDialog option
      FilePrompt: FilePrompt option
      PendingClose: PendingClose option
      StudioPanel: StudioPanel
      BottomVisible: bool
      AgentVisible: bool
      SidebarWidth: float32
      RightPanelWidth: float32
      BottomHeight: float32
      EditorRatio: float32
      RightPanelTab: RightPanelTab
      EditorFontSize: float32
      ThemeSettings: ThemeSettings
      Language: Language
      Theme: Theme
      TestProject: string
      ToolboxQuery: string
      UiFocusRequest: FocusRequest option
      DesignerZoom: float32
      DesignerInteractionRevision: int
      BuildConfiguration: string
      NavigationHistory: (string * int * int) list
      PackageQuery: string
      PackageVersion: string
      PaletteQuery: string option
      PendingNavigation: (string * int * int) option
      ProjectSearch: bool
      WorkspaceMatches: WorkspaceMatch list
      LocalTask: LocalAction option
      ReviewLines: string list
      ChangedFiles: string list
      PendingQuit: bool
      PendingMode: WorkspaceMode option
      PendingModeAfterReload: WorkspaceMode option
      ExternalChanges: string list
      PendingLocalRequest: ProcessRequest option
      Assistant: StudioAiState
      Tasks: StudioTask list
      SelectedTaskId: System.Guid option
      TaskDraft: TaskDraft
      TaskDraftOpen: bool
      TaskBusy: bool
      TaskMessage: string
      TaskError: string option
      TaskPending: TaskPendingAction option
      TaskContext: TaskContextOptions
      TaskLimits: TaskLimits }

    member this.FileMenuOpen = this.OpenMenu = Some FileMenu

type IdeMsg =
    | AssistantPromptChanged of string
    | AssistantModelChanged of string
    | AssistantKeyChanged of string
    | SaveAssistantKey
    | RemoveAssistantKey
    | TestAssistantConnection
    | AssistantKeySaved of Result<unit, string>
    | AssistantKeyRemoved of Result<unit, string>
    | AssistantConnectionTested of Result<Fenix.Ai.KeySource * int, string>
    | SendAssistantPrompt
    | CancelAssistant
    | NewAssistantSession
    | AssistantEventReceived of runId: int * StudioAiEvent
    | AssistantFinished of runId: int * Result<Fenix.Ai.ChatMessage list, string>
    | ReviewAssistantProposal of System.Guid
    | RejectAssistantProposal of System.Guid
    | ApplyAssistantProposal of id: System.Guid * undo: bool
    | AssistantProposalApplied of runId: int * id: System.Guid * undo: bool * Result<unit, string>
    | OpenTaskDraft
    | CloseTaskDraft
    | TaskDraftTitleChanged of string
    | TaskDraftObjectiveChanged of string
    | TaskDraftAcceptanceChanged of string
    | TaskDraftAutoStartChanged of bool
    | TaskDraftModelChanged of string
    | TaskDraftModeChanged of TaskMode
    | TaskDraftCandidateChanged of string
    | TaskDraftArgumentsChanged of string
    | CreateTask
    | TasksLoaded of StudioTask list
    | TaskCreated of Result<StudioTask, string> * autoStart: bool
    | SelectTask of System.Guid
    | StartTask of System.Guid
    | TaskFollowUpPrompt of System.Guid * string
    | StopTask of System.Guid
    | TaskPrepared of StudioTask
    | TaskEventReceived of System.Guid * TaskEvent
    | TaskFinished of System.Guid * Result<TaskRunResult, string>
    | ValidateTask of System.Guid
    | TaskValidated of System.Guid * TaskValidation list
    | ApplyTaskPatch of taskId: System.Guid * patchId: System.Guid
    | TaskPatchApplied of taskId: System.Guid * patchId: System.Guid * Result<unit, string>
    | TaskCandidateOutput of System.Guid * ProcessOutputLine
    | ReviewTaskDiff of System.Guid
    | TaskDiffReady of System.Guid * Result<string, string>
    | ApplyTask of System.Guid
    | DiscardTask of System.Guid
    | RevertTask of System.Guid
    | ConfirmTaskAction
    | CancelTaskAction
    | TaskActionCompleted of System.Guid * TaskPendingAction * Result<unit, string>
    | RunTaskCandidate of System.Guid
    | StopTaskCandidate of System.Guid
    | TaskCandidateStarted of System.Guid * Result<unit, string>
    | TaskCandidateExited of System.Guid * ProcessResult
    | CaptureTask of System.Guid
    | TaskCaptureCompleted of System.Guid * Result<string, string>
    | ToggleTaskContext of string
    | SetTaskLimit of field: string * value: int
    | TaskPersistFailed of string
    | SelectStudioPanel of StudioPanel
    | ToggleBottomPanel
    | ToggleAgentPanel
    | ResizeStudioPanel of string * float32
    | SelectRightPanelTab of RightPanelTab
    | PackageQueryChanged of string
    | PackageVersionChanged of string
    | ExecuteLocalAction of LocalAction
    | LocalRequestPrepared of projectRoot: string * Result<ProcessRequest, string>
    | ConfirmLocalRequest
    | CancelLocalRequest
    | OpenCommandPalette
    | PaletteQueryChanged of string
    | CloseCommandPalette
    | StudioLayoutLoaded of StudioLayout
    | LocalFailure of string
    | DesignerHistoryKey of redo: bool
    | NavigateTo of path: string * line: int * column: int
    | SearchWorkspace
    | WorkspaceSearchCompleted of Result<WorkspaceMatch list, string>
    | FormatDocument
    | DocumentFormatted of projectRoot: string * path: string * original: string * Result<string, string>
    | DuplicateDesignerSelection
    | ReorderDesignerSelection of delta: int
    | SetEditorFontSize of float32
    | SetThemeSettings of ThemeSettings
    | SetLanguage of Language
    | SetTestProject of string
    | SetToolboxQuery of string
    | SetBuildConfiguration of string
    | NavigateBack
    | AddDesignerDocument
    | RequestQuit
    | CancelQuit
    | CreateDesignerDocument
    | CancelPendingMode
    | ConfirmQuit
    | CheckExternalChanges
    | ExternalChangesDetected of string list
    | KeepExternalBuffers
    | ReloadExternalBuffers
    | SelectDesignerNode of id: string
    | SelectDesignerNodeExtended of id: string * extend: bool
    | ApplyDesignerGesture of DesignerNode * DocumentOperation list
    | DeleteDesignerSelection
    | CopyDesignerSelection
    | CutDesignerSelection
    | PasteDesignerSelection of string
    | SetDesignerZoom of float32
    | ToggleDesignerGrid
    | CancelDesignerGesture
    | AddControl of kind: ControlKind
    | DeleteNode of nodeId: string
    | ApplyDesignerOperations of DocumentOperation list
    | UndoDesigner
    | RedoDesigner
    | DesignerLoaded of Result<string option, string>
    | SwitchMode of mode: WorkspaceMode
    | SwitchBottomPanel of tab: BottomPanelTab
    | ToggleTerminal
    | NewTerminal
    | TerminalClose of TerminalSessionId
    | TerminalSelect of TerminalSessionId
    | TerminalRestart of TerminalSessionId
    | TerminalStarted of TerminalSessionId * Result<TerminalSessionInfo, string>
    | TerminalUpdated of TerminalSessionId * int64
    | TerminalExited of TerminalSessionId * TerminalExit
    | TerminalFailed of TerminalSessionId * string
    | TerminalGridChanged of TerminalSessionId * TerminalSize
    | TerminalResizeApplied of TerminalSessionId * TerminalSize
    | TerminalScrolled of TerminalSessionId * float32
    | TerminalSelectionChanged of TerminalSessionId * TerminalSelection option
    | TerminalInput of TerminalSessionId * byte[]
    | TerminalPaste of TerminalSessionId
    | TerminalCopy of TerminalSessionId
    | TerminalFocusChanged of bool
    | TerminalClipboardCompleted of string * Result<unit, string>
    | OpenFile of path: string
    | InitialDocumentLoaded of path: string * result: Result<string, string>
    | DocumentLoaded of path: string * result: Result<string, string>
    | RestoredDocumentLoaded of path: string * result: Result<string, string>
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
    | SaveDocument
    | DocumentsSaved of Map<string, string> * Result<unit, string>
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
    | ToggleMenu of StudioMenu
    | CloseMenu
    | ShowProjectDialog of mode: ProjectDialogMode
    | ProjectDialogPathChanged of path: string
    | ProjectDialogNameChanged of name: string
    | ProjectDialogSubmit
    | ProjectDialogCancel
    | ProjectDialogCompleted of result: Result<ProjectOpenResult, string>
    | OpenProjectPath of path: string
    | OpenStudioProject
    | RecentProjectsLoaded of projects: string list
    | ShowFilePrompt of mode: FilePromptMode
    | FilePromptPathChanged of path: string
    | FilePromptSubmit
    | FilePromptCancel
    | FileOperationCompleted of operation: FileOperation * result: Result<ProjectSnapshot, string>
    | PendingCloseSave
    | PendingCloseDiscard
    | PendingCloseCancel

module internal IdeModel =
    let accentHex (color: Color) =
        sprintf "#%02X%02X%02X" (int color.R) (int color.G) (int color.B)

    let themeSettingsFromLayout (layout: StudioLayout) : ThemeSettings =
        { Recipe = layout.ThemeRecipe
          Accent =
            Themes.tryAccent layout.ThemeAccent
            |> Option.defaultValue Themes.defaultSettings.Accent
          Density =
            if layout.ThemeDensity = "Compact" then
                Compact
            else
                Comfortable }

    let studioLayout (state: IdeState) =
        { SidebarWidth = state.SidebarWidth
          RightPanelWidth = state.RightPanelWidth
          BottomHeight = state.BottomHeight
          Editor = state.EditorRatio
          BottomVisible = state.BottomVisible
          AgentVisible = state.AgentVisible
          FontSize = state.EditorFontSize
          ThemeRecipe = state.ThemeSettings.Recipe
          ThemeAccent = accentHex state.ThemeSettings.Accent
          ThemeDensity =
            match state.ThemeSettings.Density with
            | Compact -> "Compact"
            | Comfortable -> "Comfortable"
          TestProject = state.TestProject
          Configuration = state.BuildConfiguration
          DesignerZoom = state.DesignerZoom
          ShowGrid = state.Designer.ShowGrid
          WorkspaceMode = state.Mode.ToString()
          SidePanel = state.StudioPanel.ToString()
          Language = Loc.code state.Language
          TaskRounds = state.TaskLimits.MaxRounds
          TaskOutputTokens = state.TaskLimits.MaxOutputTokens
          TaskMinutes = state.TaskLimits.MaxMinutes
          TaskPatches = state.TaskLimits.MaxPatches }

    let designExportError state = state.DesignerLoadError

    let requestFocus key state =
        let revision =
            state.UiFocusRequest
            |> Option.map (fun request -> request.Revision + 1L)
            |> Option.defaultValue 1L

        { state with
            UiFocusRequest = Some { Key = key; Revision = revision } }

    let focusWorkspace state =
        let key =
            if state.Mode = DesignerView then
                "property."
                + (state.Designer.Selection.SelectedId |> Option.defaultValue "root")
                + ".Name"
            else
                "codeEditor"

        requestFocus key state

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
                            SelectedId = Some selectedId
                            MultiSelectedIds =
                                state.Designer.Selection.MultiSelectedIds
                                |> List.filter (fun id -> DesignerNode.findById id root |> Option.isSome) } } }

    let refreshGenerated state =
        match CodeGenerator.generateViewModule "MainFormView" state.Designer.RootNode with
        | Result.Error _ ->
            { state with
                Documents = state.Documents |> Map.remove generatedDocumentPath
                Project =
                    { state.Project with
                        Files =
                            state.Project.Files
                            |> List.filter (fun file -> file.RelativePath <> generatedDocumentPath) } }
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
            snapshot.Files @ (snapshot.DesignDocument |> Option.toList) @ workspace.OpenTabs
            |> List.distinct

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
          Mode = CodeView
          BottomPanelTab = OutputTab
          ErrorListState = ErrorListState.empty
          SearchState = SearchState.empty
          OutputMessages = []
          StatusMessage = "Studio listo"
          ErrorCount = 0
          WarningCount = 0
          CursorLine = 1
          CursorCol = 1
          Process = ProcessState.initial
          Terminal = TerminalPanelState.empty
          TerminalSettings = TerminalSettings.defaults
          DesignDocumentPath = designerDocumentPath
          OpenMenu = None
          RecentProjects = []
          ProjectDialog = None
          FilePrompt = None
          PendingClose = None
          StudioPanel = TasksPanel
          BottomVisible = true
          AgentVisible = true
          SidebarWidth = StudioLayout.defaults.SidebarWidth
          RightPanelWidth = StudioLayout.defaults.RightPanelWidth
          BottomHeight = StudioLayout.defaults.BottomHeight
          EditorRatio = 0.5f
          RightPanelTab = AgentTab
          EditorFontSize = 14f
          ThemeSettings = Themes.defaultSettings
          Language = Spanish
          Theme = Themes.dark
          TestProject = ""
          ToolboxQuery = ""
          UiFocusRequest = None
          DesignerZoom = 1f
          DesignerInteractionRevision = 0
          BuildConfiguration = "Debug"
          NavigationHistory = []
          PackageQuery = ""
          PackageVersion = ""
          PaletteQuery = None
          PendingNavigation = None
          ProjectSearch = false
          WorkspaceMatches = []
          LocalTask = None
          ReviewLines = []
          ChangedFiles = []
          PendingQuit = false
          PendingMode = None
          PendingModeAfterReload = None
          ExternalChanges = []
          PendingLocalRequest = None
          Assistant = StudioAi.initial
          Tasks = []
          SelectedTaskId = None
          TaskDraft = TaskDraft.initial
          TaskDraftOpen = false
          TaskBusy = false
          TaskMessage = ""
          TaskError = None
          TaskPending = None
          TaskContext = TaskDraft.contextDefaults
          TaskLimits = TaskLimits.defaults }
