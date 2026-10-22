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

    let private leftSidebar (state: IdeState) (dispatch: IdeMsg -> unit) : Element =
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
        vstack
            [ background { Color = Theme.canvas }; padding 0f; gap 0f ]
            [ menuBar dispatch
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
