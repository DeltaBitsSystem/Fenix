namespace Fenix.IDE

open Fenix.Core
open Fenix.Layout
open Fenix.Dsl
open Fenix.Dsl.Leaves
open Fenix.Dsl.Props
open Fenix.Controls
open Fenix.Controls.Editor
open Fenix.Designer

module IdeView =
    let private menuBar (state: IdeState) (dispatch: IdeMsg -> unit) : Element =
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
                    background
                        { Color =
                            if state.FileMenuOpen then
                                Theme.accentBlue
                            else
                                Theme.menuBar }
                    textStyle (toTextStyle Theme.dark.Text.Secondary)
                    onClick (fun () -> dispatch ToggleFileMenu) ]
              button
                  "Ejecutar"
                  [ height 24f
                    paddingVertical 2f
                    paddingHorizontal 8f
                    textStyle (toTextStyle Theme.dark.Text.Secondary)
                    onClick (fun () -> dispatch BuildProject) ] ]

    let private fileMenu (state: IdeState) (dispatch: IdeMsg -> unit) : Element =
        if not state.FileMenuOpen then
            vstack [] []
        else
            let recent =
                if state.RecentProjects.IsEmpty then
                    [ text
                          "Sin proyectos recientes"
                          [ textStyle
                                { FontFamily = "Arial"
                                  Size = 11f
                                  Color = Theme.textMuted
                                  Bold = false
                                  Italic = true } ] ]
                else
                    state.RecentProjects
                    |> List.truncate 5
                    |> List.map (fun path ->
                        button
                            (System.IO.Path.GetFileName path)
                            [ height 24f
                              paddingHorizontal 8f
                              background { Color = Theme.surfaceBorder }
                              textStyle (
                                  toTextStyle
                                      { Theme.dark.Text.Secondary with
                                          Size = 11f }
                              )
                              onClick (fun () -> dispatch (OpenProjectPath path)) ])

            hstack
                [ background { Color = Theme.surface }
                  border
                      { Width = 1f
                        Color = Theme.surfaceBorder }
                  align Align.Center
                  paddingHorizontal 8f
                  paddingVertical 4f
                  gap 6f
                  shrink 0f ]
                ([ button
                       "Nuevo proyecto"
                       [ height 24f
                         paddingHorizontal 8f
                         background { Color = Theme.surfaceBorder }
                         textStyle (toTextStyle Theme.dark.Text.Secondary)
                         onClick (fun () -> dispatch (ShowProjectDialog CreateProject)) ]
                   button
                       "Abrir proyecto"
                       [ height 24f
                         paddingHorizontal 8f
                         background { Color = Theme.surfaceBorder }
                         textStyle (toTextStyle Theme.dark.Text.Secondary)
                         onClick (fun () -> dispatch (ShowProjectDialog OpenProject)) ]
                   text
                       "Recientes:"
                       [ textStyle
                             { FontFamily = "Arial"
                               Size = 11f
                               Color = Theme.textMuted
                               Bold = false
                               Italic = false } ] ]
                 @ recent)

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

        let processActive = ProcessState.isActive state.Process
        let canStop = ProcessState.canStop state.Process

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
                                Size = 11f
                                Color = if processActive then Theme.textMuted else Theme.textDim }
                    )
                    onClick (fun () ->
                        if not processActive then
                            dispatch BuildProject) ]
              button
                  "Run"
                  [ height 24f
                    paddingHorizontal 6f
                    background
                        { Color =
                            if processActive then
                                Theme.surfaceBorder
                            else
                                Theme.accentGreen }
                    textStyle (
                        toTextStyle
                            { Theme.dark.Text.OnAccent with
                                Size = 11f
                                Bold = true
                                Color =
                                    if processActive then
                                        Theme.textMuted
                                    else
                                        Theme.dark.Text.OnAccent.Color }
                    )
                    onClick (fun () ->
                        if not processActive then
                            dispatch RunProject) ]
              button
                  "Stop"
                  [ height 24f
                    paddingHorizontal 6f
                    background { Color = if canStop then Theme.dangerRed else Theme.surfaceBorder }
                    textStyle (
                        toTextStyle
                            { Theme.dark.Text.Primary with
                                Size = 11f
                                Color =
                                    if canStop then
                                        Theme.dark.Text.OnAccent.Color
                                    else
                                        Theme.textMuted }
                    )
                    onClick (fun () ->
                        if canStop then
                            dispatch StopProject) ]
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
                OutputPanel.create Theme.dark state.OutputMessages [ grow 1f ] (fun () -> dispatch ClearOutput)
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

    type private ProjectTreeEntry =
        | ProjectFolder of name: string * children: ProjectTreeEntry list
        | ProjectFileEntry of file: ProjectFile

    let private projectTree (files: ProjectFile list) =
        let items =
            files
            |> List.map (fun file ->
                file.RelativePath.Split([| '/'; '\\' |], System.StringSplitOptions.RemoveEmptyEntries)
                |> List.ofArray,
                file)

        let rec build (prefix: string list) (entries: (string list * ProjectFile) list) =
            let filesHere =
                entries
                |> List.choose (fun (segments, file) ->
                    if segments.Length = prefix.Length + 1 then
                        Some file
                    else
                        None)
                |> List.map ProjectFileEntry

            let folders =
                entries
                |> List.choose (fun (segments, _) ->
                    if segments.Length > prefix.Length + 1 then
                        Some segments.[prefix.Length]
                    else
                        None)
                |> List.distinct
                |> List.map (fun name ->
                    let children =
                        entries
                        |> List.filter (fun (segments, _) ->
                            segments.Length > prefix.Length && segments.[prefix.Length] = name)

                    ProjectFolder(name, build (prefix @ [ name ]) children))

            folders @ filesHere

        build [] items

    let private renderProjectTree (state: IdeState) (dispatch: IdeMsg -> unit) (entries: ProjectTreeEntry list) =
        let indent depth = String.replicate depth "  "

        let rec render depth entry =
            match entry with
            | ProjectFolder(name, children) ->
                text
                    (sprintf "%s%s/" (indent depth) name)
                    [ shrink 0f
                      textStyle
                          { FontFamily = "Arial"
                            Size = 12f
                            Color = Theme.textMuted
                            Bold = true
                            Italic = false } ]
                :: (children |> List.collect (render (depth + 1)))
            | ProjectFileEntry file ->
                let name = System.IO.Path.GetFileName file.RelativePath
                let isActive = state.ActiveDocumentId = Some file.RelativePath
                let marker = if file.IsDirty then "* " else ""

                [ text
                      (sprintf "%s%s%s" (indent depth) marker name)
                      [ shrink 0f
                        textStyle
                            { FontFamily = "Arial"
                              Size = 12f
                              Color = (if isActive then Theme.textDim else Theme.textSecondary)
                              Bold = isActive
                              Italic = false }
                        onClick (fun () -> dispatch (OpenFile file.RelativePath)) ] ]

        entries |> List.collect (render 0)

    let private leftSidebar (state: IdeState) (dispatch: IdeMsg -> unit) : Element =
        let toolbox =
            ToolboxPalette.create
                (fun kind -> dispatch (AddControl kind))
                [ grow 1f; background { Color = Theme.sidebar } ]

        let fileAction label message =
            button
                label
                [ height 22f
                  paddingHorizontal 6f
                  background { Color = Theme.surfaceBorder }
                  textStyle (
                      toTextStyle
                          { Theme.dark.Text.Secondary with
                              Size = 10f }
                  )
                  onClick (fun () -> dispatch message) ]

        let tree = projectTree state.Project.Files |> renderProjectTree state dispatch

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
            ([ text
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
               hstack
                   [ gap 4f; shrink 0f ]
                   [ fileAction "Nuevo" (ShowFilePrompt NewFile)
                     fileAction "Renombrar" (ShowFilePrompt RenameFile)
                     fileAction "Borrar" (ShowFilePrompt DeleteFile) ] ]
             @ tree
             @ [ text
                     "Herramientas"
                     [ shrink 0f
                       textStyle (
                           toTextStyle
                               { Theme.dark.Text.Primary with
                                   Size = 13f
                                   Bold = true }
                       ) ]
                 toolbox ])

    let private rightSidebar (state: IdeState) (dispatch: IdeMsg -> unit) : Element =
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

    let private statusBar (state: IdeState) : Element =
        let processColor =
            match state.Process.Status with
            | ProcessBuilding
            | ProcessRunning
            | ProcessFinished 0 -> Theme.accentGreen
            | ProcessStopping -> Theme.dark.Warning
            | ProcessFinished _
            | ProcessFailed _ -> Theme.dangerRed
            | ProcessIdle
            | ProcessStopped -> Theme.textMuted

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
                  (ProcessState.statusText state.Process)
                  [ textStyle (
                        toTextStyle
                            { Theme.dark.Text.Secondary with
                                Size = 11f
                                Color = processColor }
                    ) ]
              text
                  "Skia raster (SDL3) | .NET 10"
                  [ textStyle (
                        toTextStyle
                            { Theme.dark.Text.Secondary with
                                Size = 11f
                                Color = Theme.textMuted }
                    ) ] ]

    let private modalButton label action =
        button
            label
            [ height 28f
              paddingHorizontal 10f
              background { Color = Theme.surfaceBorder }
              textStyle (toTextStyle Theme.dark.Text.Secondary)
              onClick action ]

    let private pendingCloseView (pending: PendingClose) (dispatch: IdeMsg -> unit) =
        let name = System.IO.Path.GetFileName pending.FileId

        Dialog.create
            Theme.dark
            "Cerrar archivo"
            true
            []
            (fun () -> dispatch PendingCloseCancel)
            (vstack
                [ gap 12f; padding 4f ]
                [ text
                      (sprintf "El archivo %s tiene cambios sin guardar." name)
                      [ textStyle (toTextStyle Theme.dark.Text.Primary) ]
                  hstack
                      [ gap 8f ]
                      [ modalButton "Guardar" (fun () -> dispatch PendingCloseSave)
                        modalButton "Descartar" (fun () -> dispatch PendingCloseDiscard)
                        modalButton "Cancelar" (fun () -> dispatch PendingCloseCancel) ] ])

    let private projectDialogView (dialog: ProjectDialog) (dispatch: IdeMsg -> unit) =
        let title =
            match dialog.Mode with
            | CreateProject -> "Nuevo proyecto"
            | OpenProject -> "Abrir proyecto"

        let submitLabel =
            match dialog.Mode with
            | CreateProject -> "Crear"
            | OpenProject -> "Abrir"

        Dialog.create
            Theme.dark
            title
            true
            []
            (fun () -> dispatch ProjectDialogCancel)
            (vstack
                [ gap 10f; padding 4f ]
                [ text "Ruta del proyecto" [ textStyle (toTextStyle Theme.dark.Text.Secondary) ]
                  TextInput.create
                      Theme.dark
                      dialog.Path
                      "Ruta del proyecto"
                      [ key "project.path"; height 28f ]
                      (fun path -> dispatch (ProjectDialogPathChanged path))
                  if dialog.Mode = CreateProject then
                      text "Nombre" [ textStyle (toTextStyle Theme.dark.Text.Secondary) ]

                      TextInput.create
                          Theme.dark
                          dialog.Name
                          "Nombre del proyecto"
                          [ key "project.name"; height 28f ]
                          (fun name -> dispatch (ProjectDialogNameChanged name))
                  match dialog.Error with
                  | Some message ->
                      text
                          message
                          [ textStyle
                                { FontFamily = "Arial"
                                  Size = 12f
                                  Color = Theme.dangerRed
                                  Bold = false
                                  Italic = false } ]
                  | None -> ()
                  hstack
                      [ gap 8f ]
                      [ modalButton submitLabel (fun () -> dispatch ProjectDialogSubmit)
                        modalButton "Cancelar" (fun () -> dispatch ProjectDialogCancel) ] ])

    let private filePromptView (prompt: FilePrompt) (dispatch: IdeMsg -> unit) =
        let title, submitLabel =
            match prompt.Mode with
            | NewFile -> "Nuevo archivo", "Crear"
            | RenameFile -> "Renombrar archivo", "Renombrar"
            | DeleteFile -> "Borrar archivo", "Borrar"

        Dialog.create
            Theme.dark
            title
            true
            []
            (fun () -> dispatch FilePromptCancel)
            (vstack
                [ gap 10f; padding 4f ]
                [ match prompt.Mode with
                  | DeleteFile ->
                      text
                          (sprintf "Se borrara %s del proyecto." prompt.Path)
                          [ textStyle (toTextStyle Theme.dark.Text.Primary) ]
                  | NewFile
                  | RenameFile ->
                      text "Ruta relativa al proyecto" [ textStyle (toTextStyle Theme.dark.Text.Secondary) ]

                      TextInput.create
                          Theme.dark
                          prompt.Path
                          "Ruta relativa"
                          [ key "file.path"; height 28f ]
                          (fun path -> dispatch (FilePromptPathChanged path))
                  match prompt.Error with
                  | Some message ->
                      text
                          message
                          [ textStyle
                                { FontFamily = "Arial"
                                  Size = 12f
                                  Color = Theme.dangerRed
                                  Bold = false
                                  Italic = false } ]
                  | None -> ()
                  hstack
                      [ gap 8f ]
                      [ modalButton submitLabel (fun () -> dispatch FilePromptSubmit)
                        modalButton "Cancelar" (fun () -> dispatch FilePromptCancel) ] ])

    let view (state: IdeState) (dispatch: IdeMsg -> unit) : Element =
        match state.PendingClose, state.ProjectDialog, state.FilePrompt with
        | Some pending, _, _ -> pendingCloseView pending dispatch
        | _, Some dialog, _ -> projectDialogView dialog dispatch
        | _, _, Some prompt -> filePromptView prompt dispatch
        | None, None, None ->
            vstack
                [ background { Color = Theme.canvas }; padding 0f; gap 0f ]
                [ menuBar state dispatch
                  fileMenu state dispatch
                  toolBar state dispatch
                  documentTabs state dispatch
                  hstack
                      [ gap 0f; grow 1f; heightFill; overflow Overflow.Hidden ]
                      [ leftSidebar state dispatch
                        vstack
                            [ grow 1f; gap 0f; heightFill; widthFill ]
                            [ mainWorkspace state dispatch; bottomPanel state dispatch ]
                        rightSidebar state dispatch ]
                  statusBar state ]
