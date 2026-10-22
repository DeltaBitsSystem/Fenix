namespace Fenix.IDE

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
      IsCompiling: bool }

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
    | SearchQueryChanged of string
    | SearchReplacementChanged of string
    | NavigateSearch of int
    | ReplaceSearchMatch
    | ReplaceAllSearchMatches
    | CloseSearch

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

    let private initialProject () =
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
          IsCompiling = false }
