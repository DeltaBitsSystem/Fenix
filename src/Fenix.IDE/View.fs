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
    let private editModifiers shift : Fenix.Platform.KeyModifiers =
        { Ctrl = true
          Shift = shift
          Alt = false
          Meta = false }

    type private Command =
        { Menu: StudioMenu
          Title: string
          Shortcut: string option
          Message: IdeMsg }

    let private menuLabel menu =
        match menu with
        | FileMenu -> "Archivo"
        | EditMenu -> "Editar"
        | ViewMenu -> "Ver"
        | NavigateMenu -> "Navegar"
        | ProjectMenu -> "Proyecto"
        | BuildMenu -> "Compilar"
        | ToolsMenu -> "Herramientas"
        | CommandsMenu -> "Comandos"
        | HelpMenu -> "Ayuda"

    let private commands =
        [ { Menu = FileMenu
            Title = "Nuevo archivo"
            Shortcut = Some "Ctrl+N"
            Message = ShowFilePrompt NewFile }
          { Menu = FileMenu
            Title = "Nuevo proyecto"
            Shortcut = None
            Message = ShowProjectDialog CreateProject }
          { Menu = FileMenu
            Title = "Abrir proyecto"
            Shortcut = Some "Ctrl+O"
            Message = ShowProjectDialog OpenProject }
          { Menu = FileMenu
            Title = "Guardar documento"
            Shortcut = Some "Ctrl+S"
            Message = SaveDocument }
          { Menu = FileMenu
            Title = "Guardar todo"
            Shortcut = Some "Ctrl+Shift+S"
            Message = SaveProject }
          { Menu = EditMenu
            Title = "Deshacer"
            Shortcut = Some "Ctrl+Z"
            Message = EditorKeyDown(Fenix.Platform.KeyZ, editModifiers false) }
          { Menu = EditMenu
            Title = "Rehacer"
            Shortcut = Some "Ctrl+Shift+Z"
            Message = EditorKeyDown(Fenix.Platform.KeyZ, editModifiers true) }
          { Menu = EditMenu
            Title = "Buscar y reemplazar"
            Shortcut = Some "Ctrl+F"
            Message = SwitchBottomPanel SearchTab }
          { Menu = ViewMenu
            Title = "Código"
            Shortcut = Some "Alt+1"
            Message = SwitchMode CodeView }
          { Menu = ViewMenu
            Title = "Diseño"
            Shortcut = Some "Alt+2"
            Message = SwitchMode DesignerView }
          { Menu = ViewMenu
            Title = "Código + diseño"
            Shortcut = None
            Message = SwitchMode SplitView }
          { Menu = ViewMenu
            Title = "Panel inferior"
            Shortcut = Some "Ctrl+J"
            Message = ToggleBottomPanel }
          { Menu = NavigateMenu
            Title = "Documentos y archivos"
            Shortcut = Some "Ctrl+P"
            Message = OpenCommandPalette }
          { Menu = NavigateMenu
            Title = "Ir a línea"
            Shortcut = Some "Ctrl+G"
            Message = PaletteQueryChanged ":" }
          { Menu = NavigateMenu
            Title = "Símbolos locales"
            Shortcut = Some "Ctrl+Shift+O"
            Message = PaletteQueryChanged "@" }
          { Menu = NavigateMenu
            Title = "Volver"
            Shortcut = Some "Alt+Left"
            Message = NavigateBack }
          { Menu = NavigateMenu
            Title = "Buscar en el proyecto"
            Shortcut = Some "Ctrl+Shift+F"
            Message = SearchWorkspace }
          { Menu = ProjectMenu
            Title = "Explorador"
            Shortcut = None
            Message = SelectStudioPanel ExplorerPanel }
          { Menu = ProjectMenu
            Title = "Agregar documento de diseño"
            Shortcut = None
            Message = AddDesignerDocument }
          { Menu = ProjectMenu
            Title = "Cambios Git"
            Shortcut = None
            Message = SelectStudioPanel ChangesPanel }
          { Menu = ProjectMenu
            Title = "Paquetes NuGet"
            Shortcut = None
            Message = SelectStudioPanel PackagesPanel }
          { Menu = BuildMenu
            Title = "Build"
            Shortcut = Some "Ctrl+Shift+B"
            Message = BuildProject }
          { Menu = BuildMenu
            Title = "Run"
            Shortcut = Some "F5"
            Message = RunProject }
          { Menu = BuildMenu
            Title = "Stop"
            Shortcut = Some "Shift+F5"
            Message = StopProject }
          { Menu = ToolsMenu
            Title = "Tests"
            Shortcut = Some "Ctrl+Alt+T"
            Message = ExecuteLocalAction LocalTests }
          { Menu = ToolsMenu
            Title = "Formato F#"
            Shortcut = Some "Ctrl+Alt+F"
            Message = FormatDocument }
          { Menu = ToolsMenu
            Title = "Ajustes"
            Shortcut = None
            Message = SelectStudioPanel SettingsPanel }
          { Menu = ToolsMenu
            Title = "Abrir asistente DeepSeek"
            Shortcut = None
            Message = SelectStudioPanel AssistantPanel }
          { Menu = ToolsMenu
            Title = "Centro de tareas y worktrees"
            Shortcut = None
            Message = SelectStudioPanel TasksPanel }
          { Menu = CommandsMenu
            Title = "Abrir paleta de comandos"
            Shortcut = Some "Ctrl+Shift+P"
            Message = OpenCommandPalette }
          { Menu = CommandsMenu
            Title = "Buscar en el proyecto"
            Shortcut = Some "Ctrl+Shift+F"
            Message = SearchWorkspace }
          { Menu = CommandsMenu
            Title = "Ir a línea"
            Shortcut = Some "Ctrl+G"
            Message = PaletteQueryChanged ":" }
          { Menu = CommandsMenu
            Title = "Símbolos locales"
            Shortcut = Some "Ctrl+Shift+O"
            Message = PaletteQueryChanged "@" }
          { Menu = CommandsMenu
            Title = "Ajustes"
            Shortcut = None
            Message = SelectStudioPanel SettingsPanel }
          { Menu = HelpMenu
            Title = "Capacidades y limitaciones locales"
            Shortcut = None
            Message = SelectStudioPanel SettingsPanel } ]

    let private shortcutSuffix shortcut =
        match shortcut with
        | Some value -> " · " + value
        | None -> ""

    let private actions =
        commands
        |> List.map (fun command ->
            menuLabel command.Menu + ": " + command.Title + shortcutSuffix command.Shortcut, command.Message)

    let private menuTitleWidth = 112f
    let private menuBarPadding = 12f
    let private menuGap = 2f

    let private menuEntries =
        [ FileMenu, "Archivo", 66f
          EditMenu, "Editar", 58f
          ViewMenu, "Ver", 46f
          NavigateMenu, "Navegar", 76f
          ProjectMenu, "Proyecto", 74f
          BuildMenu, "Compilar", 72f
          ToolsMenu, "Herramientas", 102f
          HelpMenu, "Ayuda", 58f
          CommandsMenu, "Comandos", 84f ]

    let private menuAnchorX menu =
        let start = menuBarPadding + menuTitleWidth + menuGap

        menuEntries
        |> List.takeWhile (fun (id, _, _) -> id <> menu)
        |> List.sumBy (fun (_, _, width) -> width + menuGap)
        |> fun offset -> start + offset

    let private menuBar (state: IdeState) (dispatch: IdeMsg -> unit) : Element =
        let theme = state.Theme

        let menuButton (menu, label, itemWidth) =
            let active = state.OpenMenu = Some menu

            let message = if menu = FileMenu then ToggleFileMenu else ToggleMenu menu

            button
                label
                [ width itemWidth
                  height 26f
                  paddingVertical 2f
                  paddingHorizontal 6f
                  background
                      { Color =
                          if active then
                              theme.Accent.Primary
                          else
                              theme.Chrome.MenuBar }
                  textStyle (
                      toTextStyle
                          { theme.Text.Secondary with
                              Size = 13f
                              Color =
                                  if active then
                                      theme.Text.OnAccent.Color
                                  else
                                      theme.Text.Secondary.Color }
                  )
                  onClick (fun () -> dispatch message) ]

        let title =
            text
                "FENIX STUDIO"
                [ width menuTitleWidth
                  textAlign TextAlign.Left
                  textStyle (
                      toTextStyle
                          { theme.Text.Primary with
                              Size = 14f
                              Color = theme.Accent.Primary
                              Bold = true }
                  ) ]

        { hstack
              [ background { Color = theme.Chrome.MenuBar }
                border
                    { Width = theme.BorderWidth
                      Color = theme.Chrome.Border }
                align Align.Center
                paddingHorizontal menuBarPadding
                paddingVertical 5f
                gap menuGap
                height 36f
                shrink 0f
                widthFill
                onClick (fun () -> dispatch CloseMenu) ]
              ([ title ] @ (menuEntries |> List.map menuButton)) with
            Kind = ElementKind.MenuBar
            Semantics =
                { Semantics.Default with
                    Role = Some Role.MenuBar
                    Name = Some "Menu principal" } }

    let private menuSeparator (theme: Theme) : Element =
        vstack
            [ height 9f; shrink 0f; widthFill; justify Justify.Center ]
            [ vstack [ height 1f; widthFill; background { Color = theme.Chrome.Border } ] [] ]

    let private menuGroupLabel (theme: Theme) (label: string) : Element =
        hstack
            [ height 22f; shrink 0f; widthFill; paddingHorizontal 10f; align Align.Center ]
            [ text
                  label
                  [ textAlign TextAlign.Left
                    textStyle (
                        toTextStyle
                            { theme.Text.Secondary with
                                Size = 10f
                                Bold = true }
                    ) ] ]

    let private menuRow (theme: Theme) (command: Command) (dispatch: IdeMsg -> unit) : Element =
        let shortcut =
            match command.Shortcut with
            | Some value ->
                hstack
                    [ widthFill; justify Justify.End; align Align.Center ]
                    [ text
                          value
                          [ textStyle
                                { toTextStyle theme.Text.Secondary with
                                    Size = 10f
                                    Color = theme.Text.Muted.Color } ] ]
            | None -> vstack [] []

        { button
              command.Title
              [ widthFill
                height 28f
                paddingHorizontal 10f
                paddingVertical 0f
                textAlign TextAlign.Left
                textStyle (
                    toTextStyle
                        { theme.Text.Secondary with
                            Size = 12.5f
                            Color = theme.MenuItem.Normal.Foreground }
                )
                onClick (fun () ->
                    dispatch CloseMenu
                    dispatch command.Message) ] with
            Children = [ shortcut ]
            Semantics =
                { Semantics.Default with
                    Role = Some Role.MenuItem
                    Name = Some command.Title } }

    let private recentRows (state: IdeState) (dispatch: IdeMsg -> unit) : Element list =
        let theme = state.Theme

        if state.RecentProjects.IsEmpty then
            [ menuGroupLabel theme "Sin proyectos recientes" ]
        else
            menuSeparator theme
            :: menuGroupLabel theme "Recientes"
            :: (state.RecentProjects
                |> List.truncate 5
                |> List.map (fun path ->
                    { button
                          (System.IO.Path.GetFileName path)
                          [ widthFill
                            height 28f
                            paddingHorizontal 10f
                            paddingVertical 0f
                            textAlign TextAlign.Left
                            textStyle (
                                toTextStyle
                                    { theme.Text.Secondary with
                                        Size = 12.5f
                                        Color = theme.MenuItem.Normal.Foreground }
                            )
                            onClick (fun () ->
                                dispatch CloseMenu
                                dispatch (OpenProjectPath path)) ] with
                        Semantics =
                            { Semantics.Default with
                                Role = Some Role.MenuItem
                                Name = Some(System.IO.Path.GetFileName path) } }))

    let private menuPopup (menu: StudioMenu) (state: IdeState) (dispatch: IdeMsg -> unit) : Element =
        let theme = state.Theme

        let rows =
            commands
            |> List.filter (fun command -> command.Menu = menu)
            |> List.map (fun command -> menuRow theme command dispatch)

        let rows =
            if menu = FileMenu then
                rows @ recentRows state dispatch
            else
                rows

        vstack
            [ width 264f
              shrink 0f
              padding 4f
              gap 0f
              background { Color = theme.SurfaceRaised }
              border
                  { Width = 1f
                    Color = theme.Border.Default }
              cornerRadius 6f
              shadow (Shadow.Drop(0f, 6f, 16f, Color.rgba 0uy 0uy 0uy 120uy))
              key ("studio.menu." + menuLabel menu) ]
            rows

    let private menuLayer (state: IdeState) (dispatch: IdeMsg -> unit) : Element =
        let theme = state.Theme

        vstack
            [ widthFill; shrink 0f; gap 0f ]
            ([ menuBar state dispatch ]
             @ (match state.OpenMenu with
                | Some menu ->
                    [ hstack
                          [ widthFill
                            shrink 0f
                            align Align.Start
                            paddingVertical 4f
                            onClick (fun () -> dispatch CloseMenu) ]
                          [ vstack [ width (menuAnchorX menu); height 0f; shrink 0f ] []
                            menuPopup menu state dispatch ] ]
                | None -> []))

    let private toolBar (state: IdeState) (dispatch: IdeMsg -> unit) : Element =
        let theme = state.Theme

        let historyButton label message available =
            button
                label
                [ enabled available
                  height 24f
                  paddingHorizontal 6f
                  background { Color = theme.Chrome.Border }
                  textStyle (
                      toTextStyle
                          { theme.Text.Secondary with
                              Size = 11f
                              Color =
                                  if available then
                                      theme.Text.Dim.Color
                                  else
                                      theme.Text.Muted.Color }
                  )
                  onClick (fun () ->
                      if available then
                          dispatch message) ]

        let processActive = ProcessState.isActive state.Process
        let canStop = ProcessState.canStop state.Process
        let hasProject = not state.Project.Files.IsEmpty
        let dirty = state.Project.Files |> List.exists (fun file -> file.IsDirty)
        let canStart = hasProject && not dirty && not processActive

        let unavailableReason =
            if not hasProject then
                "Abri o crea un proyecto primero."
            elif dirty then
                "Guarda todos los cambios (Ctrl+Shift+S) antes de Build, Run o Tests."
            else
                "Hay un proceso activo; detenelo antes de iniciar otro."

        hstack
            [ background { Color = theme.Chrome.Toolbar }
              border
                  { Width = 1f
                    Color = theme.Chrome.Border }
              align Align.Center
              paddingHorizontal 8f
              paddingVertical 4f
              gap 6f
              height 32f
              shrink 0f ]
            [ text state.Project.Name [ textStyle (toTextStyle { theme.Text.Secondary with Size = 11f }) ]
              button
                  (state.BuildConfiguration + " / local")
                  [ height 24f
                    textStyle (toTextStyle theme.Text.Secondary)
                    onClick (fun () ->
                        if not processActive then
                            dispatch (
                                SetBuildConfiguration(
                                    if state.BuildConfiguration = "Debug" then
                                        "Release"
                                    else
                                        "Debug"
                                )
                            )) ]
              button
                  "Diseño"
                  [ height 24f
                    paddingHorizontal 6f
                    background
                        { Color =
                            if state.Mode = DesignerView then
                                theme.Accent.Primary
                            else
                                theme.Chrome.Border }
                    textStyle (toTextStyle { theme.Text.Secondary with Size = 11f })
                    onClick (fun () -> dispatch (SwitchMode DesignerView)) ]
              button
                  "Código"
                  [ height 24f
                    paddingHorizontal 6f
                    background
                        { Color =
                            if state.Mode = CodeView then
                                theme.Accent.Primary
                            else
                                theme.Chrome.Border }
                    textStyle (toTextStyle { theme.Text.Secondary with Size = 11f })
                    onClick (fun () -> dispatch (SwitchMode CodeView)) ]
              button
                  "Código + Diseño"
                  [ height 24f
                    paddingHorizontal 6f
                    background
                        { Color =
                            if state.Mode = SplitView then
                                theme.Accent.Primary
                            else
                                theme.Chrome.Border }
                    textStyle (toTextStyle { theme.Text.Secondary with Size = 11f })
                    onClick (fun () -> dispatch (SwitchMode SplitView)) ]
              historyButton
                  "Deshacer"
                  (if state.Mode = DesignerView then
                       UndoDesigner
                   else
                       EditorKeyDown(Fenix.Platform.KeyZ, editModifiers false))
                  (if state.Mode = DesignerView then
                       DocumentHistory.canUndo state.DesignerHistory
                   else
                       state.ActiveDocumentId
                       |> Option.bind (fun id -> Map.tryFind id state.Documents)
                       |> Option.exists (fun editor -> not editor.UndoStack.IsEmpty))
              historyButton
                  "Rehacer"
                  (if state.Mode = DesignerView then
                       RedoDesigner
                   else
                       EditorKeyDown(Fenix.Platform.KeyZ, editModifiers true))
                  (if state.Mode = DesignerView then
                       DocumentHistory.canRedo state.DesignerHistory
                   else
                       state.ActiveDocumentId
                       |> Option.bind (fun id -> Map.tryFind id state.Documents)
                       |> Option.exists (fun editor -> not editor.RedoStack.IsEmpty))
              historyButton "Tests" (ExecuteLocalAction LocalTests) canStart
              historyButton "Guardar" SaveDocument state.ActiveDocumentId.IsSome
              if state.Mode = DesignerView then
                  historyButton "Duplicar" DuplicateDesignerSelection state.Designer.Selection.SelectedId.IsSome
                  historyButton "Subir" (ReorderDesignerSelection -1) state.Designer.Selection.SelectedId.IsSome
                  historyButton "Bajar" (ReorderDesignerSelection 1) state.Designer.Selection.SelectedId.IsSome
              button
                  "Build"
                  [ enabled canStart
                    onMouseEnter (fun () ->
                        if not canStart then
                            dispatch (LocalFailure unavailableReason))
                    height 24f
                    paddingHorizontal 6f
                    background { Color = theme.Chrome.Border }
                    textStyle (
                        toTextStyle
                            { theme.Text.Secondary with
                                Size = 11f
                                Color =
                                    if processActive then
                                        theme.Text.Muted.Color
                                    else
                                        theme.Text.Dim.Color }
                    )
                    onClick (fun () ->
                        if canStart then
                            dispatch BuildProject) ]
              button
                  "Run"
                  [ enabled canStart
                    onMouseEnter (fun () ->
                        if not canStart then
                            dispatch (LocalFailure unavailableReason))
                    height 24f
                    paddingHorizontal 6f
                    background { Color = if processActive then theme.Chrome.Border else theme.Success }
                    textStyle (
                        toTextStyle
                            { theme.Text.OnAccent with
                                Size = 11f
                                Bold = true
                                Color =
                                    if processActive then
                                        theme.Text.Muted.Color
                                    else
                                        theme.Text.OnAccent.Color }
                    )
                    onClick (fun () ->
                        if canStart then
                            dispatch RunProject) ]
              button
                  "Stop"
                  [ enabled canStop
                    height 24f
                    paddingHorizontal 6f
                    background { Color = if canStop then theme.Danger else theme.Chrome.Border }
                    textStyle (
                        toTextStyle
                            { theme.Text.Primary with
                                Size = 11f
                                Color =
                                    if canStop then
                                        theme.Text.OnAccent.Color
                                    else
                                        theme.Text.Muted.Color }
                    )
                    onClick (fun () ->
                        if canStop then
                            dispatch StopProject) ]
              button
                  "Guardar todo"
                  [ height 24f
                    paddingHorizontal 6f
                    background { Color = theme.Chrome.Border }
                    textStyle (toTextStyle { theme.Text.Secondary with Size = 11f })
                    onClick (fun () -> dispatch SaveProject) ]
              button
                  "Ver generado"
                  [ height 24f
                    paddingHorizontal 6f
                    background { Color = theme.Chrome.Border }
                    textStyle (toTextStyle { theme.Text.Secondary with Size = 11f })
                    onClick (fun () -> dispatch ExportFSharpCode) ]
              button
                  (sprintf "Err:%d" state.ErrorCount)
                  [ height 24f
                    paddingHorizontal 6f
                    background
                        { Color =
                            if state.ErrorListState.IsVisible then
                                theme.Accent.Primary
                            else
                                theme.Chrome.Border }
                    textStyle (toTextStyle { theme.Text.Secondary with Size = 11f })
                    onClick (fun () -> dispatch ToggleErrorList) ] ]

    let private documentTabs (state: IdeState) (dispatch: IdeMsg -> unit) : Element =
        let theme = state.Theme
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
                      background { Color = if isActive then theme.Surface else theme.Chrome.Canvas }
                      border
                          { Width = 1f
                            Color =
                              if isActive then
                                  theme.Accent.Primary
                              else
                                  theme.Chrome.Border } ]
                    [ button
                          title
                          [ height 24f
                            paddingHorizontal 8f
                            textStyle (
                                toTextStyle
                                    { theme.Text.Primary with
                                        FontFamily = "Arial"
                                        Size = 12f
                                        Color =
                                            (if isActive then
                                                 theme.Text.Dim.Color
                                             else
                                                 theme.Text.Secondary.Color)
                                        Bold = isActive
                                        Italic = false }
                            )
                            onClick (fun () -> dispatch (OpenFile f.RelativePath)) ]
                      button
                          "x"
                          [ height 24f
                            width 20f
                            paddingHorizontal 2f
                            textStyle (toTextStyle theme.Text.Secondary)
                            onClick (fun () -> dispatch (CloseFile f.RelativePath)) ] ])

        if tabs.IsEmpty then
            vstack [] []
        else
            hstack
                [ background { Color = theme.Chrome.Canvas }
                  border
                      { Width = 1f
                        Color = theme.Chrome.Border }
                  align Align.Center
                  paddingHorizontal 4f
                  paddingVertical 2f
                  gap 2f
                  height 30f
                  shrink 0f ]
                [ hstack [ grow 1f; overflow Overflow.Hidden; gap 2f ] tabs
                  button
                      (sprintf "Documentos (%d)" openFiles.Length)
                      [ height 24f
                        shrink 0f
                        paddingHorizontal 6f
                        textStyle (toTextStyle theme.Text.Secondary)
                        onClick (fun () -> dispatch OpenCommandPalette) ] ]

    let private mainWorkspace (state: IdeState) (dispatch: IdeMsg -> unit) : Element =
        let theme = state.Theme

        let clipboard cut () =
            match DesignerEditing.copyJson state.Designer with
            | Result.Error message ->
                dispatch (LocalFailure message)
                ""
            | Ok json ->
                dispatch (if cut then CutDesignerSelection else CopyDesignerSelection)
                json

        let surfaceHandlers =
            { Select = fun id extend -> dispatch (SelectDesignerNodeExtended(id, extend))
              Apply = fun root operations -> dispatch (ApplyDesignerGesture(root, operations))
              Delete = fun () -> dispatch DeleteDesignerSelection
              Copy = clipboard false
              Cut = clipboard true
              Paste = fun json -> dispatch (PasteDesignerSelection json)
              Duplicate = fun () -> dispatch DuplicateDesignerSelection }

        let designerView =
            vstack
                [ grow 1f; heightFill; overflow Overflow.Hidden ]
                [ hstack
                      [ height 30f; shrink 0f; gap 4f; paddingHorizontal 8f ]
                      [ button
                            "-"
                            [ height 26f
                              width 28f
                              onClick (fun () -> dispatch (SetDesignerZoom(state.DesignerZoom - 0.25f))) ]
                        button
                            (sprintf "%.0f%%" (state.DesignerZoom * 100f))
                            [ height 26f; width 50f; onClick (fun () -> dispatch (SetDesignerZoom 1f)) ]
                        button
                            "+"
                            [ height 26f
                              width 28f
                              onClick (fun () -> dispatch (SetDesignerZoom(state.DesignerZoom + 0.25f))) ]
                        button
                            (if state.Designer.ShowGrid then
                                 "Grid / snap: si"
                             else
                                 "Grid / snap: no")
                            [ height 26f
                              width 120f
                              shrink 0f
                              textStyle (toTextStyle theme.Text.Secondary)
                              onClick (fun () -> dispatch ToggleDesignerGrid) ]
                        button
                            "Borrar seleccion"
                            [ height 26f
                              width 120f
                              shrink 0f
                              textStyle (toTextStyle theme.Text.Secondary)
                              onClick (fun () -> dispatch DeleteDesignerSelection) ]
                        text
                            (sprintf "%d seleccionados" (DesignerEditing.selected state.Designer |> List.length))
                            [ textStyle (toTextStyle theme.Text.Secondary) ] ]
                  DesignerSurface.create
                      theme
                      state.Designer
                      state.DesignerZoom
                      surfaceHandlers
                      [ key DesignerSurface.defaultKey; grow 1f ] ]

        let codeView =
            match state.ActiveDocumentId with
            | Some docId ->
                match state.Documents |> Map.tryFind docId with
                | Some editorState ->
                    CodeEditor.createConfigured
                        theme
                        state.EditorFontSize
                        editorState
                        (fun newState -> dispatch (EditorChanged(docId, newState)))
                        [ grow 1f ]
                | None -> text "Sin documento abierto" [ textStyle (toTextStyle theme.Text.Secondary) ]
            | None -> text "Sin documento abierto" [ textStyle (toTextStyle theme.Text.Secondary) ]

        match state.Mode with
        | ReviewView -> DiffViewer.create theme state.ReviewLines [ grow 1f ]
        | DesignerView -> designerView
        | CodeView -> codeView
        | SplitView ->
            Splitter.create
                theme
                Horizontal
                state.EditorRatio
                [ key "studio.editor"
                  grow 1f
                  onValueChanged (fun value -> dispatch (ResizeStudioPanel("editor", value))) ]
                designerView
                codeView

    let private bottomPanel (state: IdeState) (dispatch: IdeMsg -> unit) : Element =
        let theme = state.Theme

        let tabBtn label isActive action =
            button
                label
                [ height 28f
                  paddingHorizontal 8f
                  background
                      { Color =
                          if isActive then
                              theme.Accent.Primary
                          else
                              theme.Chrome.Border }
                  textStyle (toTextStyle theme.Text.Secondary)
                  onClick action ]

        let content =
            match state.BottomPanelTab with
            | OutputTab -> OutputPanel.create theme state.OutputMessages [ grow 1f ] (fun () -> dispatch ClearOutput)
            | ErrorsTab ->
                let errs = state.ErrorListState.Errors |> List.truncate 50

                ScrollContainer.create
                    theme
                    [ key "studio.problems"
                      direction Direction.Column
                      gap 2f
                      padding 4f
                      grow 1f
                      overflow Overflow.Scroll ]
                    [ for err in errs do
                          let color =
                              match err.Severity with
                              | SeverityError -> theme.Danger
                              | SeverityWarning -> theme.Warning
                              | SeverityInfo -> theme.Text.Muted.Color

                          button
                              (sprintf
                                  "%s(%d,%d): %s"
                                  (System.IO.Path.GetFileName err.FileName)
                                  err.Line
                                  err.Column
                                  err.Message)
                              [ textStyle
                                    { FontFamily = "Consolas, monospace"
                                      Size = 12f
                                      Color = color
                                      Bold = false
                                      Italic = false }
                                onClick (fun () ->
                                    if err.Line > 0 then
                                        dispatch (NavigateTo(err.FileName, err.Line, err.Column))) ] ]
            | SearchTab ->
                ScrollContainer.create
                    theme
                    [ key "studio.search"
                      direction Direction.Column
                      grow 1f
                      overflow Overflow.Scroll ]
                    [ SearchPanel.create
                          theme
                          state.SearchState
                          [ shrink 0f; height 60f ]
                          (fun query -> dispatch (SearchQueryChanged query))
                          (fun replacement -> dispatch (SearchReplacementChanged replacement))
                          (fun _ _ -> dispatch ReplaceSearchMatch)
                          (fun _ _ -> dispatch ReplaceAllSearchMatches)
                          (fun delta -> dispatch (NavigateSearch delta))
                          (fun () -> dispatch CloseSearch)
                      button
                          "Buscar en proyecto (incluye buffers)"
                          [ height 26f
                            textStyle (toTextStyle theme.Text.Secondary)
                            onClick (fun () -> dispatch SearchWorkspace) ]
                      for result in state.WorkspaceMatches do
                          button
                              (sprintf "%s:%d:%d  %s" result.Path result.Line result.Column result.Preview)
                              [ height 24f
                                textStyle (toTextStyle theme.Text.Secondary)
                                onClick (fun () -> dispatch (NavigateTo(result.Path, result.Line, result.Column))) ] ]

        vstack
            [ background { Color = theme.Surface }
              border
                  { Width = 1f
                    Color = theme.Chrome.Border }
              minHeight 100f
              grow 1f ]
            [ hstack
                  [ height 36f
                    shrink 0f
                    gap 2f
                    paddingHorizontal 8f
                    paddingVertical 4f
                    background { Color = theme.Surface } ]
                  [ tabBtn "Output" (state.BottomPanelTab = OutputTab) (fun () ->
                        dispatch (SwitchBottomPanel OutputTab))
                    tabBtn "Errores" (state.BottomPanelTab = ErrorsTab) (fun () ->
                        dispatch (SwitchBottomPanel ErrorsTab))
                    tabBtn "Buscar" (state.BottomPanelTab = SearchTab) (fun () ->
                        dispatch (SwitchBottomPanel SearchTab))
                    tabBtn "Ocultar  Ctrl+J" false (fun () -> dispatch ToggleBottomPanel) ]
              content ]

    type private ProjectTreeEntry =
        | ProjectFolder of name: string * children: ProjectTreeEntry list
        | ProjectFileEntry of file: ProjectFile

    let private projectTree (theme: Theme) (files: ProjectFile list) =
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
        let theme = state.Theme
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
                            Color = theme.Text.Muted.Color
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
                              Color =
                                (if isActive then
                                     theme.Text.Dim.Color
                                 else
                                     theme.Text.Secondary.Color)
                              Bold = isActive
                              Italic = false }
                        onClick (fun () -> dispatch (OpenFile file.RelativePath)) ] ]

        entries |> List.collect (render 0)

    let private leftSidebar (state: IdeState) (dispatch: IdeMsg -> unit) : Element =
        let theme = state.Theme

        let toolbox =
            ToolboxPalette.createInteractiveWithTheme
                theme
                state.ToolboxQuery
                { OnStart = DesignerSurface.startToolbox DesignerSurface.defaultKey
                  OnMove = DesignerSurface.moveToolbox DesignerSurface.defaultKey
                  OnFinish =
                    fun point ->
                        DesignerSurface.finishToolbox DesignerSurface.defaultKey point (fun kind ->
                            dispatch (AddControl kind)) }
                (fun kind -> dispatch (AddControl kind))
                (fun () -> DesignerSurface.cancel DesignerSurface.defaultKey)
                [ grow 1f; background { Color = theme.Chrome.Sidebar } ]

        let fileAction label message =
            button
                label
                [ height 22f
                  paddingHorizontal 6f
                  background { Color = theme.Chrome.Border }
                  textStyle (toTextStyle { theme.Text.Secondary with Size = 10f })
                  onClick (fun () -> dispatch message) ]

        let tree = projectTree theme state.Project.Files |> renderProjectTree state dispatch

        ScrollContainer.create
            theme
            [ key "studio.explorer"
              direction Direction.Column
              minWidth 160f
              heightFill
              background { Color = theme.Chrome.Sidebar }
              border
                  { Width = 1f
                    Color = theme.Chrome.Border }
              padding 8f
              gap 4f
              overflow Overflow.Scroll ]
            ([ text
                   "Explorador"
                   [ shrink 0f
                     textStyle (
                         toTextStyle
                             { theme.Text.Primary with
                                 Size = 13f
                                 Bold = true }
                     ) ]
               text
                   state.Project.Name
                   [ shrink 0f
                     textStyle
                         { FontFamily = "Arial"
                           Size = 12f
                           Color = theme.Accent.Primary
                           Bold = true
                           Italic = false } ]
               hstack
                   [ gap 4f; shrink 0f ]
                   [ fileAction "Nuevo" (ShowFilePrompt NewFile)
                     fileAction "Renombrar" (ShowFilePrompt RenameFile)
                     fileAction "Borrar" (ShowFilePrompt DeleteFile) ] ]
             @ tree
             @ (if state.Mode = CodeView || state.Mode = ReviewView then
                    []
                else
                    [ text
                          "Herramientas"
                          [ shrink 0f
                            textStyle (
                                toTextStyle
                                    { theme.Text.Primary with
                                        Size = 13f
                                        Bold = true }
                            ) ]
                      TextInput.create
                          theme
                          state.ToolboxQuery
                          "Buscar control..."
                          [ key "toolbox.search"; height 28f; shrink 0f ]
                          (fun query -> dispatch (SetToolboxQuery query))
                      toolbox ]))

    let private rightSidebar (state: IdeState) (dispatch: IdeMsg -> unit) : Element =
        let theme = state.Theme

        vstack
            [ minWidth 180f
              heightFill
              background { Color = theme.Chrome.Sidebar }
              border
                  { Width = 1f
                    Color = theme.Chrome.Border }
              padding 8f
              gap 4f ]
            [ ComponentTree.createWithTheme
                  theme
                  state.Designer
                  (fun id -> dispatch (SelectDesignerNode id))
                  [ height 200f; shrink 0f ]
              PropertyInspector.createWithTheme
                  theme
                  state.Designer
                  (fun id k v -> dispatch (UpdateProperty(id, k, v)))
                  (fun id -> dispatch (DeleteNode id))
                  [ grow 1f ] ]

    let private statusBar (state: IdeState) : Element =
        let theme = state.Theme

        let processColor =
            match state.Process.Status with
            | ProcessBuilding
            | ProcessRunning
            | ProcessFinished 0 -> theme.Success
            | ProcessStopping -> theme.Warning
            | ProcessFinished _
            | ProcessFailed _ -> theme.Danger
            | ProcessIdle
            | ProcessStopped -> theme.Text.Muted.Color

        hstack
            [ background { Color = theme.Chrome.StatusBar }
              border
                  { Width = theme.BorderWidth
                    Color = theme.Chrome.Border }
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
                            { theme.Text.Primary with
                                Size = 12f
                                Color = theme.Success
                                Bold = true }
                    ) ]
              text
                  (ProcessState.statusText state.Process)
                  [ textStyle (
                        toTextStyle
                            { theme.Text.Secondary with
                                Size = 11f
                                Color = processColor }
                    ) ]
              text
                  "WebGPU (SDL3) | .NET 10"
                  [ textStyle (
                        toTextStyle
                            { theme.Text.Secondary with
                                Size = 11f
                                Color = theme.Text.Muted.Color }
                    ) ] ]

    let private modalButton (theme: Theme) label action =
        button
            label
            [ height 28f
              shrink 0f
              paddingHorizontal 10f
              background { Color = theme.Chrome.Border }
              textStyle (toTextStyle theme.Text.Secondary)
              onClick action ]

    let private pendingCloseView (theme: Theme) (pending: PendingClose) (dispatch: IdeMsg -> unit) =
        let name = System.IO.Path.GetFileName pending.FileId

        Dialog.create
            theme
            "Cerrar archivo"
            true
            []
            (fun () -> dispatch PendingCloseCancel)
            (vstack
                [ gap 12f; padding 4f ]
                [ text
                      (sprintf "El archivo %s tiene cambios sin guardar." name)
                      [ textStyle (toTextStyle theme.Text.Primary) ]
                  hstack
                      [ gap 8f ]
                      [ modalButton theme "Guardar" (fun () -> dispatch PendingCloseSave)
                        modalButton theme "Descartar" (fun () -> dispatch PendingCloseDiscard)
                        modalButton theme "Cancelar" (fun () -> dispatch PendingCloseCancel) ] ])

    let private projectDialogView (theme: Theme) (dialog: ProjectDialog) (dispatch: IdeMsg -> unit) =
        let title =
            match dialog.Mode with
            | CreateProject -> "Nuevo proyecto"
            | OpenProject -> "Abrir proyecto"

        let submitLabel =
            match dialog.Mode with
            | CreateProject -> "Crear"
            | OpenProject -> "Abrir"

        Dialog.create
            theme
            title
            true
            []
            (fun () -> dispatch ProjectDialogCancel)
            (vstack
                [ gap 10f; padding 4f ]
                [ text "Ruta del proyecto" [ textStyle (toTextStyle theme.Text.Secondary) ]
                  TextInput.create theme dialog.Path "Ruta del proyecto" [ key "project.path"; height 28f ] (fun path ->
                      dispatch (ProjectDialogPathChanged path))
                  if dialog.Mode = CreateProject then
                      text "Nombre" [ textStyle (toTextStyle theme.Text.Secondary) ]

                      TextInput.create
                          theme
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
                                  Color = theme.Danger
                                  Bold = false
                                  Italic = false } ]
                  | None -> ()
                  hstack
                      [ gap 8f ]
                      [ modalButton theme submitLabel (fun () -> dispatch ProjectDialogSubmit)
                        modalButton theme "Cancelar" (fun () -> dispatch ProjectDialogCancel) ] ])

    let private filePromptView (theme: Theme) (prompt: FilePrompt) (dispatch: IdeMsg -> unit) =
        let title, submitLabel =
            match prompt.Mode with
            | NewFile -> "Nuevo archivo", "Crear"
            | RenameFile -> "Renombrar archivo", "Renombrar"
            | DeleteFile -> "Borrar archivo", "Borrar"

        Dialog.create
            theme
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
                          [ textStyle (toTextStyle theme.Text.Primary) ]
                  | NewFile
                  | RenameFile ->
                      text "Ruta relativa al proyecto" [ textStyle (toTextStyle theme.Text.Secondary) ]

                      TextInput.create theme prompt.Path "Ruta relativa" [ key "file.path"; height 28f ] (fun path ->
                          dispatch (FilePromptPathChanged path))
                  match prompt.Error with
                  | Some message ->
                      text
                          message
                          [ textStyle
                                { FontFamily = "Arial"
                                  Size = 12f
                                  Color = theme.Danger
                                  Bold = false
                                  Italic = false } ]
                  | None -> ()
                  hstack
                      [ gap 8f ]
                      [ modalButton theme submitLabel (fun () -> dispatch FilePromptSubmit)
                        modalButton theme "Cancelar" (fun () -> dispatch FilePromptCancel) ] ])

    let private palette (state: IdeState) query dispatch =
        let theme = state.Theme

        Dialog.create
            theme
            "Paleta de comandos"
            true
            []
            (fun () -> dispatch CloseCommandPalette)
            (ScrollContainer.create
                theme
                [ key "studio.palette.list"
                  direction Direction.Column
                  gap 6f
                  overflow Overflow.Scroll ]
                [ TextInput.create theme query "Buscar comando" [ key "studio.palette"; height 30f ] (fun value ->
                      dispatch (PaletteQueryChanged value))
                  for label, message in actions do
                      if label.Contains(query, System.StringComparison.OrdinalIgnoreCase) then
                          modalButton theme label (fun () ->
                              dispatch CloseCommandPalette
                              dispatch message)
                  for file in state.Project.Files do
                      if file.RelativePath.Contains(query, System.StringComparison.OrdinalIgnoreCase) then
                          modalButton theme file.RelativePath (fun () ->
                              dispatch CloseCommandPalette
                              dispatch (OpenFile file.RelativePath))
                  match
                      state.ActiveDocumentId
                      |> Option.bind (fun path ->
                          Map.tryFind path state.Documents |> Option.map (fun editor -> path, editor))
                  with
                  | Some(path, editor) when query.StartsWith ":" ->
                      match System.Int32.TryParse(query.Substring(1)) with
                      | true, line when line > 0 ->
                          modalButton theme (sprintf "Ir a linea %d" line) (fun () ->
                              dispatch CloseCommandPalette
                              dispatch (NavigateTo(path, line, 1)))
                      | _ ->
                          text "Escribi : seguido del numero de linea." [ textStyle (toTextStyle theme.Text.Secondary) ]
                  | Some(path, editor) when query.StartsWith "@" ->
                      for index = 0 to editor.Buffer.Lines.Length - 1 do
                          let line = editor.Buffer.Lines.[index].Trim()

                          if [ "let "; "type "; "module "; "member "; "and " ] |> List.exists line.StartsWith then
                              if line.Contains(query.Substring(1), System.StringComparison.OrdinalIgnoreCase) then
                                  modalButton theme (sprintf "%d  %s" (index + 1) line) (fun () ->
                                      dispatch CloseCommandPalette
                                      dispatch (NavigateTo(path, index + 1, 1)))
                  | _ -> ()
                  modalButton theme "Cerrar" (fun () -> dispatch CloseCommandPalette) ])

    let private assistantPanel (state: IdeState) dispatch =
        let theme = state.Theme
        let ai = state.Assistant

        let label value =
            text value [ textStyle (toTextStyle theme.Text.Secondary); textWrap true; shrink 0f ]

        let action caption available message =
            button
                caption
                [ enabled available
                  height 30f
                  shrink 0f
                  paddingHorizontal 8f
                  background { Color = theme.Chrome.Toolbar }
                  textStyle (toTextStyle theme.Text.Secondary)
                  onClick (fun () ->
                      if available then
                          dispatch message) ]

        let section title =
            text
                title
                [ textStyle
                      { toTextStyle theme.Text.Secondary with
                          Size = 11f
                          Bold = true }
                  height 22f
                  shrink 0f ]

        vstack
            [ heightFill; minWidth 300f; background { Color = theme.Surface } ]
            [ text
                  "Asistente IA"
                  [ textStyle (toTextStyle theme.Text.Primary)
                    height 34f
                    paddingHorizontal 10f
                    shrink 0f ]
              ScrollContainer.create
                  theme
                  [ key "assistant.content"
                    grow 1f
                    heightFill
                    direction Direction.Column
                    overflow Overflow.Scroll
                    padding 10f
                    gap 6f ]
                  [ section "CREDENCIAL"
                    TextInput.create
                        theme
                        ai.KeyDraft
                        "API key (keyring del sistema)"
                        [ key "assistant.key"; height 30f; masked true; enabled (not ai.Busy) ]
                        (AssistantKeyChanged >> dispatch)
                    hstack
                        [ gap 4f; shrink 0f ]
                        [ action "Guardar" (not ai.Busy && ai.KeyDraft.Trim() <> "") SaveAssistantKey
                          action "Borrar" (not ai.Busy) RemoveAssistantKey ]
                    hstack
                        [ gap 4f; shrink 0f ]
                        [ action "Comprobar" (not ai.Busy) CheckAssistantKey
                          action "Probar conexión" (not ai.Busy) TestAssistantConnection ]
                    match ai.KeyStatus with
                    | Some status -> label status
                    | None ->
                        label
                            "Se guarda cifrada por el sistema operativo. Nunca en el proyecto, logs ni transcript. Si existe, tiene prioridad sobre DEEPSEEK_API_KEY."
                    section "MODELO Y SESIÓN"
                    TextInput.create
                        theme
                        ai.Model
                        "Modelo"
                        [ key "assistant.model"; height 30f; enabled (not ai.Busy) ]
                        (AssistantModelChanged >> dispatch)
                    hstack
                        [ gap 4f; shrink 0f ]
                        [ action "Nueva sesión" (not ai.Busy) NewAssistantSession
                          action "Detener" ai.Busy CancelAssistant ]
                    label (
                        "Workspace: "
                        + (ai.Workspace
                           |> Option.defaultWith (fun () -> StudioAi.workspaceRoot state.Project.RootPath))
                    )
                    section "CONVERSACIÓN"
                    label (
                        if ai.Transcript = "" then
                            "Pedí una mejora del proyecto. La IA puede leer fuentes autorizadas del workspace y proponer archivos para tu revisión. Guardá primero tus cambios."
                        else
                            ai.Transcript
                    )
                    match ai.Error with
                    | Some error ->
                        text
                            error
                            [ textStyle
                                  { toTextStyle theme.Text.Secondary with
                                      Color = theme.Danger }
                              textWrap true ]
                    | None -> ()
                    for activity in ai.Activity |> List.truncate 8 |> List.rev do
                        label activity
                    section "PROPUESTAS"
                    if ai.Proposals.IsEmpty then
                        label "Todavía no hay propuestas. Ningún cambio se aplica sin tu confirmación."
                    for proposal in ai.Proposals do
                        vstack
                            [ gap 4f; paddingVertical 6f ]
                            [ label (
                                  proposal.Path
                                  + (if proposal.Applied then
                                         " · aplicado, sin validar"
                                     else
                                         " · pendiente")
                              )
                              label proposal.Reason
                              hstack
                                  [ gap 4f; shrink 0f ]
                                  [ action "Revisar diff" true (ReviewAssistantProposal proposal.Id)
                                    if proposal.Applied then
                                        action "Deshacer" (not ai.Busy) (ApplyAssistantProposal(proposal.Id, true))
                                    else
                                        action
                                            "Aplicar"
                                            (not ai.Busy && ai.Selected = Some proposal.Id && state.Mode = ReviewView)
                                            (ApplyAssistantProposal(proposal.Id, false))

                                        action "Rechazar" (not ai.Busy) (RejectAssistantProposal proposal.Id) ] ]
                    label (sprintf "Tokens reportados: entrada %d · salida %d" ai.InputTokens ai.OutputTokens)
                    label
                        "Límites de la edición rápida: 24 rondas, 40000 tokens de salida, 30 minutos. Build y Tests se ejecutan desde la toolbar; la IA no ejecuta comandos." ]
              vstack
                  [ padding 10f; gap 6f; shrink 0f; background { Color = theme.Surface } ]
                  [ TextInput.create
                        theme
                        ai.Prompt
                        "Pedile una mejora al IDE…"
                        [ key "assistant.prompt"; height 36f; enabled (not ai.Busy) ]
                        (AssistantPromptChanged >> dispatch)
                    action
                        (if ai.Busy then
                             "Trabajando…"
                         else
                             "Enviar contexto y petición")
                        (not ai.Busy && not (System.String.IsNullOrWhiteSpace ai.Prompt))
                        SendAssistantPrompt ] ]

    let private toolsPanel (state: IdeState) dispatch =
        let theme = state.Theme

        let action label message =
            modalButton theme label (fun () -> dispatch message)

        let label value =
            text value [ textStyle (toTextStyle theme.Text.Secondary) ]

        let content =
            match state.StudioPanel with
            | ExplorerPanel
            | AssistantPanel
            | TasksPanel -> leftSidebar state dispatch
            | ChangesPanel ->
                vstack
                    [ gap 8f; padding 12f ]
                    [ label "CAMBIOS / GIT"
                      label "Lectura local. Sin commit, push ni descarte."
                      action "Actualizar estado" (ExecuteLocalAction LocalGitStatus)
                      action "Revisar diff contra HEAD" (ExecuteLocalAction LocalGitDiff)
                      label "Archivos nuevos en estado; diff contra HEAD excluye contenido sin seguimiento."
                      for file in state.ChangedFiles do
                          action file (NavigateTo(file.Substring(3).Trim('"'), 1, 1)) ]
            | PackagesPanel ->
                vstack
                    [ gap 8f; padding 12f ]
                    [ label "NUGET"
                      label state.Project.Name
                      TextInput.create
                          theme
                          state.PackageQuery
                          "Paquete / consulta"
                          [ key "packages.query"; height 28f ]
                          (fun value -> dispatch (PackageQueryChanged value))
                      TextInput.create
                          theme
                          state.PackageVersion
                          "Version exacta"
                          [ key "packages.version"; height 28f ]
                          (fun value -> dispatch (PackageVersionChanged value))
                      action "Buscar en feeds" (ExecuteLocalAction LocalPackagesSearch)
                      action "Dependencias y versiones" (ExecuteLocalAction LocalPackagesList)
                      action "Instalar version..." (ExecuteLocalAction(LocalPackageChange "add"))
                      action "Actualizar version..." (ExecuteLocalAction(LocalPackageChange "update"))
                      action "Quitar paquete..." (ExecuteLocalAction(LocalPackageChange "remove"))
                      label "Modificar paquetes requiere confirmar. Puede ejecutar codigo de terceros." ]
            | SettingsPanel ->
                let updateTheme change =
                    dispatch (SetThemeSettings(change state.ThemeSettings))

                let choice caption selected message =
                    button
                        caption
                        [ height 26f
                          paddingHorizontal 8f
                          shrink 0f
                          background
                              { Color =
                                  if selected then
                                      theme.Accent.Primary
                                  else
                                      theme.Chrome.Toolbar }
                          textStyle (
                              toTextStyle
                                  { theme.Text.Secondary with
                                      Color =
                                          if selected then
                                              theme.Text.OnAccent.Color
                                          else
                                              theme.Text.Secondary.Color }
                          )
                          onClick (fun () -> dispatch message) ]

                let swatch (name: string, color: Color) =
                    let selected =
                        state.ThemeSettings.Accent.R = color.R
                        && state.ThemeSettings.Accent.G = color.G
                        && state.ThemeSettings.Accent.B = color.B

                    button
                        ""
                        [ width 24f
                          height 24f
                          shrink 0f
                          cornerRadius 4f
                          background { Color = color }
                          border
                              { Width = if selected then theme.Focus.Width else theme.BorderWidth
                                Color =
                                  if selected then
                                      theme.Text.Primary.Color
                                  else
                                      theme.Border.Default }
                          accessibleName name
                          onClick (fun () -> updateTheme (fun settings -> { settings with Accent = color })) ]

                vstack
                    [ gap 8f; padding 12f; overflow Overflow.Scroll ]
                    [ label "APARIENCIA"
                      label (
                          sprintf
                              "Tema %s · densidad %s"
                              (if theme.Variant = Light then "claro" else "oscuro")
                              (if theme.Density = Compact then "compacta" else "cómoda")
                      )
                      hstack
                          [ gap 4f; shrink 0f ]
                          [ choice
                                "Oscuro"
                                (state.ThemeSettings.Variant = Dark)
                                (SetThemeSettings
                                    { state.ThemeSettings with
                                        Variant = Dark })
                            choice
                                "Claro"
                                (state.ThemeSettings.Variant = Light)
                                (SetThemeSettings
                                    { state.ThemeSettings with
                                        Variant = Light }) ]
                      hstack
                          [ gap 4f; shrink 0f ]
                          [ choice
                                "Compacta"
                                (state.ThemeSettings.Density = Compact)
                                (SetThemeSettings
                                    { state.ThemeSettings with
                                        Density = Compact })
                            choice
                                "Cómoda"
                                (state.ThemeSettings.Density = Comfortable)
                                (SetThemeSettings
                                    { state.ThemeSettings with
                                        Density = Comfortable }) ]
                      hstack [ gap 6f; shrink 0f; align Align.Center ] (Themes.accentPresets |> List.map swatch)
                      label "STUDIO LOCAL"
                      label "Inter · JetBrains Mono"
                      label (sprintf "Codigo: %.0f pt" state.EditorFontSize)
                      action "Aumentar fuente" (SetEditorFontSize(state.EditorFontSize + 1f))
                      action "Reducir fuente" (SetEditorFontSize(state.EditorFontSize - 1f))
                      label "Arrastra los divisores para ajustar los paneles."
                      action "Paleta y atajos" OpenCommandPalette
                      action "Abrir asistente DeepSeek" (SelectStudioPanel AssistantPanel)
                      action "Abrir centro de tareas" (SelectStudioPanel TasksPanel)
                      label "API key: keyring del sistema o DEEPSEEK_API_KEY. Nunca se guarda en el proyecto."
                      label "Build/Run requieren guardar antes."
                      label "Tests: selecciona un proyecto con runner declarado."
                      TextInput.create
                          theme
                          state.TestProject
                          "Ruta .fsproj de tests (vacio = activo)"
                          [ key "settings.testProject"; height 28f ]
                          (fun path -> dispatch (SetTestProject path))
                      action "Ejecutar tests configurados" (ExecuteLocalAction LocalTests)
                      label "LÍMITES DE TAREAS"
                      label "Presupuesto de DeepSeek; se aplica a tareas nuevas y en curso."

                      let limitInput caption field value =
                          TextInput.create
                              theme
                              (string value)
                              caption
                              [ key ("settings.task." + field); height 28f ]
                              (fun text ->
                                  match System.Int32.TryParse text with
                                  | true, parsed -> dispatch (SetTaskLimit(field, parsed))
                                  | _ -> ())

                      limitInput "Rondas máximas" "rounds" state.TaskLimits.MaxRounds
                      limitInput "Tokens de salida" "tokens" state.TaskLimits.MaxOutputTokens
                      limitInput "Minutos máximos" "minutes" state.TaskLimits.MaxMinutes
                      limitInput "Patches máximos" "patches" state.TaskLimits.MaxPatches
                      label "No se ofrece IntelliSense ni definicion." ]

        vstack
            [ heightFill; minWidth 160f; background { Color = theme.Chrome.Sidebar } ]
            [ hstack
                  [ gap 2f; padding 4f; shrink 0f ]
                  [ action "Archivos" (SelectStudioPanel ExplorerPanel)
                    action "Git" (SelectStudioPanel ChangesPanel) ]
              hstack
                  [ gap 2f; padding 4f; shrink 0f ]
                  [ action "NuGet" (SelectStudioPanel PackagesPanel)
                    action "Ajustes" (SelectStudioPanel SettingsPanel) ]
              content ]

    let private shell (state: IdeState) (dispatch: IdeMsg -> unit) (body: Element) : Element =
        let theme = state.Theme

        let main =
            vstack
                [ widthFill
                  heightFill
                  background { Color = theme.Chrome.Canvas }
                  padding 0f
                  gap 0f ]
                [ vstack [ widthFill; height 36f; shrink 0f ] []; body ]

        let layers = [ main ]

        let layers =
            if state.OpenMenu.IsSome then
                layers
                @ [ vstack
                        [ widthFill
                          heightFill
                          key "studio.menu.backdrop"
                          onClick (fun () -> dispatch CloseMenu) ]
                        [] ]
            else
                layers

        overlay
            [ widthFill
              heightFill
              background { Color = theme.Chrome.Canvas }
              padding 0f
              gap 0f ]
            (layers @ [ menuLayer state dispatch ])

    let private render (state: IdeState) (dispatch: IdeMsg -> unit) : Element =
        let theme = state.Theme

        let rail =
            let item icon label message =
                vstack
                    [ align Align.Center; paddingVertical 8f; gap 4f ]
                    [ StudioIcon.create icon theme.Text.Secondary.Color [ onClick (fun () -> dispatch message) ]
                      button
                          label
                          [ height 22f
                            textStyle
                                { toTextStyle theme.Text.Secondary with
                                    Size = 9f }
                            onClick (fun () -> dispatch message) ] ]

            vstack
                [ width 58f; shrink 0f; heightFill; background { Color = theme.Chrome.Canvas } ]
                [ item FilesIcon "Proyecto" (SelectStudioPanel ExplorerPanel)
                  item SearchIcon "Buscar" (SwitchBottomPanel SearchTab)
                  item ChangesIcon "Cambios" (SelectStudioPanel ChangesPanel)
                  item PackagesIcon "NuGet" (SelectStudioPanel PackagesPanel)
                  item TaskIcon "Tareas" (SelectStudioPanel TasksPanel)
                  item AssistantIcon "IA" (SelectStudioPanel AssistantPanel)
                  item SettingsIcon "Ajustes" (SelectStudioPanel SettingsPanel) ]

        let split name direction ratio first second =
            Splitter.create
                theme
                direction
                ratio
                [ key ("studio." + name)
                  grow 1f
                  heightFill
                  onValueChanged (fun value -> dispatch (ResizeStudioPanel(name, value))) ]
                first
                second

        let center =
            vstack
                [ grow 1f; heightFill; overflow Overflow.Hidden ]
                [ documentTabs state dispatch
                  text
                      (state.Project.Name
                       + " / "
                       + (state.ActiveDocumentId |> Option.defaultValue "Sin documento"))
                      [ height 24f
                        shrink 0f
                        paddingHorizontal 10f
                        textStyle (toTextStyle theme.Text.Secondary) ]
                  if state.BottomVisible then
                      split
                          "bottom"
                          Vertical
                          state.BottomRatio
                          (mainWorkspace state dispatch)
                          (bottomPanel state dispatch)
                  else
                      mainWorkspace state dispatch ]

        let workspace =
            if state.StudioPanel = AssistantPanel then
                split "inspector" Horizontal (min 0.65f state.InspectorRatio) center (assistantPanel state dispatch)
            elif state.StudioPanel = TasksPanel then
                center
            elif state.Mode = CodeView || state.Mode = ReviewView then
                center
            else
                split "inspector" Horizontal state.InspectorRatio center (rightSidebar state dispatch)

        match state.ExternalChanges, state.PendingQuit, state.PaletteQuery, state.PendingLocalRequest with
        | (_ :: _), _, _, _ ->
            Dialog.create
                theme
                "Archivos modificados fuera de Studio"
                true
                []
                (fun () -> dispatch KeepExternalBuffers)
                (vstack
                    [ gap 10f; padding 8f ]
                    [ text (String.concat "\n" state.ExternalChanges) [ textStyle (toTextStyle theme.Text.Primary) ]
                      text
                          "Recargar reemplaza los buffers indicados, incluyendo cambios sin guardar. Conservar no sobrescribe el disco."
                          [ textStyle (toTextStyle theme.Text.Secondary) ]
                      modalButton theme "Conservar buffers" (fun () -> dispatch KeepExternalBuffers)
                      modalButton theme "Recargar desde disco (descartar buffers)" (fun () ->
                          dispatch ReloadExternalBuffers) ])
        | [], true, _, _ ->
            Dialog.create
                theme
                "Cerrar Studio"
                true
                []
                (fun () -> dispatch CancelQuit)
                (vstack
                    [ gap 10f; padding 8f ]
                    [ text
                          "Hay cambios sin guardar o un proceso activo. Salir descartara los buffers no guardados y detendra el proceso."
                          [ textStyle (toTextStyle theme.Text.Primary) ]
                      modalButton theme "Guardar todo y volver" (fun () ->
                          dispatch CancelQuit
                          dispatch SaveProject)
                      modalButton theme "Salir sin guardar / detener" (fun () -> dispatch ConfirmQuit)
                      modalButton theme "Cancelar" (fun () -> dispatch CancelQuit) ])
        | [], false, Some query, _ -> palette state query dispatch
        | [], false, _, Some request ->
            Dialog.create
                theme
                "Confirmar cambio NuGet"
                true
                []
                (fun () -> dispatch CancelLocalRequest)
                (vstack
                    [ gap 10f; padding 8f ]
                    [ text
                          (request.FileName + " " + String.concat " " request.Arguments)
                          [ textStyle (toTextStyle theme.Text.Primary) ]
                      text request.WorkingDirectory [ textStyle (toTextStyle theme.Text.Secondary) ]
                      text
                          "Puede modificar .fsproj y Directory.Packages.props y ejecutar codigo de terceros."
                          [ textStyle (toTextStyle theme.Text.Secondary) ]
                      modalButton theme "Confirmar" (fun () -> dispatch ConfirmLocalRequest)
                      modalButton theme "Cancelar" (fun () -> dispatch CancelLocalRequest) ])
        | [], false, None, None when state.TaskPending.IsSome ->
            let title, message, confirm =
                match state.TaskPending with
                | Some PendingApplyTask ->
                    "Aplicar tarea a main",
                    "Se aplicará el diff revisado al workspace principal. No se hace commit ni push. Si main cambió, la operación se rechaza.",
                    "Aplicar a main"
                | Some PendingDiscardTask ->
                    "Descartar tarea",
                    "Se elimina el worktree de la tarea. La rama se conserva para auditoría. No se toca main.",
                    "Descartar worktree"
                | Some PendingRevertTask ->
                    "Deshacer aplicación",
                    "Se aplicará el diff inverso en main. Si main cambió desde la aplicación, la operación se rechaza. El worktree se conserva.",
                    "Deshacer en main"
                | None -> "", "", ""

            Dialog.create
                theme
                title
                true
                []
                (fun () -> dispatch CancelTaskAction)
                (vstack
                    [ gap 10f; padding 8f ]
                    [ text message [ textStyle (toTextStyle theme.Text.Primary); textWrap true ]
                      modalButton theme confirm (fun () -> dispatch ConfirmTaskAction)
                      modalButton theme "Cancelar" (fun () -> dispatch CancelTaskAction) ])
        | [], false, None, None ->
            match state.PendingClose, state.ProjectDialog, state.FilePrompt with
            | Some pending, _, _ -> pendingCloseView theme pending dispatch
            | _, Some dialog, _ -> projectDialogView theme dialog dispatch
            | _, _, Some prompt -> filePromptView theme prompt dispatch
            | None, None, None ->
                let body =
                    vstack
                        [ grow 1f; heightFill; widthFill; gap 0f; padding 0f ]
                        [ toolBar state dispatch
                          hstack
                              [ grow 1f; heightFill; overflow Overflow.Hidden ]
                              [ rail
                                if state.StudioPanel = TasksPanel then
                                    TaskPanel.view state dispatch
                                else
                                    split "sidebar" Horizontal state.SidebarRatio (toolsPanel state dispatch) workspace ]
                          statusBar state ]

                shell state dispatch body

    let view state dispatch =
        let element = render state dispatch

        match state.UiFocusRequest with
        | Some request -> element |> requestFocus request.Key request.Revision
        | None -> element
