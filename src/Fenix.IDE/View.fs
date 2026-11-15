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
            Title = "Abrir UI de Studio en Diseño"
            Shortcut = None
            Message = OpenStudioProject }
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

    let private menuBarPadding = 10f
    let private logoWidth = 22f
    let private logoGap = 8f
    let private menuTitleWidth = 92f
    let private menuGap = 2f
    let private menuStartX = menuBarPadding + logoWidth + logoGap + menuTitleWidth + 10f

    let private menuEntries =
        [ FileMenu, "Archivo", 62f
          EditMenu, "Editar", 54f
          ViewMenu, "Ver", 42f
          NavigateMenu, "Navegar", 72f
          ProjectMenu, "Proyecto", 70f
          BuildMenu, "Compilar", 68f
          ToolsMenu, "Herramientas", 96f
          HelpMenu, "Ayuda", 54f
          CommandsMenu, "Comandos", 92f ]

    let private menuAnchorX menu =
        menuEntries
        |> List.takeWhile (fun (id, _, _) -> id <> menu)
        |> List.sumBy (fun (_, _, width) -> width + menuGap)
        |> fun offset -> menuStartX + offset

    let private iconButton
        (theme: Theme)
        (icon: StudioIcon)
        (label: string)
        (size: float32)
        (handler: unit -> unit)
        : Element =
        { button
              ""
              [ width (size + 12f)
                height (size + 12f)
                padding 0f
                accessibleName label
                onClick handler ] with
            Text = None
            Children = [ StudioIcon.create icon theme.Text.Secondary.Color [ width size; height size ] ] }

    let private commandPill (theme: Theme) (dispatch: IdeMsg -> unit) : Element =
        { button
              ""
              [ width 248f
                height 28f
                shrink 0f
                padding 0f
                background { Color = theme.SurfaceRaised }
                border
                    { Width = theme.BorderWidth
                      Color = theme.Border.Default }
                cornerRadius 7f
                accessibleName "Buscar comandos"
                onClick (fun () -> dispatch OpenCommandPalette) ] with
            Text = None
            Children =
                [ hstack
                      [ widthFill
                        heightFill
                        paddingHorizontal 9f
                        gap 7f
                        align Align.Center
                        justify Justify.Start ]
                      [ StudioIcon.create SearchIcon theme.Text.Muted.Color [ width 14f; height 14f; shrink 0f ]
                        text
                            "Buscar comandos"
                            [ grow 1f
                              textAlign TextAlign.Left
                              textStyle
                                  { toTextStyle theme.Text.Secondary with
                                      Size = 11.5f } ]
                        text
                            "Ctrl+Shift+P"
                            [ textStyle
                                  { toTextStyle theme.Text.Muted with
                                      Size = 9.5f } ] ] ] }

    let private menuBar (state: IdeState) (dispatch: IdeMsg -> unit) : Element =
        let theme = state.Theme

        let logo =
            vstack
                [ width logoWidth
                  height logoWidth
                  shrink 0f
                  background { Color = theme.Accent.Primary }
                  cornerRadius 6f
                  align Align.Center
                  justify Justify.Center ]
                [ text
                      "F"
                      [ textStyle
                            { toTextStyle theme.Text.OnAccent with
                                Size = 11f
                                Bold = true } ] ]

        let title =
            text
                "Fenix Studio"
                [ width menuTitleWidth
                  shrink 0f
                  textAlign TextAlign.Left
                  textStyle
                      { toTextStyle theme.Text.Primary with
                          Size = 13f
                          Bold = true } ]

        let menuButton (menu, label, itemWidth) =
            let active = state.OpenMenu = Some menu

            let message = if menu = FileMenu then ToggleFileMenu else ToggleMenu menu

            button
                label
                ([ width itemWidth
                   height 24f
                   shrink 0f
                   paddingVertical 2f
                   paddingHorizontal 6f
                   textStyle
                       { toTextStyle theme.Text.Secondary with
                           Size = 12.5f
                           Color =
                               if active then
                                   theme.Text.OnAccent.Color
                               else
                                   theme.Text.Secondary.Color }
                   onClick (fun () -> dispatch message) ]
                 @ (if active then
                        [ background { Color = theme.Accent.Primary } ]
                    else
                        []))

        let themeToggle =
            iconButton
                theme
                (if state.ThemeSettings.Variant = Dark then
                     SunIcon
                 else
                     MoonIcon)
                "Cambiar tema"
                16f
                (fun () ->
                    dispatch (
                        SetThemeSettings
                            { state.ThemeSettings with
                                Variant = if state.ThemeSettings.Variant = Dark then Light else Dark }
                    ))

        let settingsButton =
            iconButton theme SettingsIcon "Ajustes" 16f (fun () -> dispatch (SelectStudioPanel SettingsPanel))

        { hstack
              [ background { Color = theme.Chrome.MenuBar }
                border
                    { Width = theme.BorderWidth
                      Color = theme.Chrome.Border }
                align Align.Center
                paddingHorizontal menuBarPadding
                paddingVertical 4f
                gap menuGap
                height theme.Metrics.MenuBarHeight
                shrink 0f
                widthFill
                onClick (fun () -> dispatch CloseMenu) ]
              ([ logo ]
               @ [ vstack [ width logoGap; height 1f; shrink 0f ] [] ]
               @ [ title ]
               @ (menuEntries |> List.map menuButton)
               @ [ vstack [ grow 1f; height 1f; shrink 1f ] []
                   commandPill theme dispatch
                   settingsButton
                   themeToggle ]) with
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
            [ widthFill; shrink 0f; gap 0f; paddingTop theme.Metrics.MenuBarHeight ]
            (match state.OpenMenu with
             | Some menu ->
                 [ hstack
                       [ widthFill
                         shrink 0f
                         align Align.Start
                         paddingVertical 4f
                         onClick (fun () -> dispatch CloseMenu) ]
                       [ vstack [ width (menuAnchorX menu); height 0f; shrink 0f ] []
                         menuPopup menu state dispatch ] ]
             | None -> [])

    let private toolButton
        (theme: Theme)
        (icon: StudioIcon)
        (label: string)
        (color: Color)
        (available: bool)
        (primary: bool)
        (action: unit -> unit)
        : Element =
        let foreground =
            if not available then theme.Text.Muted.Color
            elif primary then theme.Text.OnAccent.Color
            else color

        let props =
            [ height 28f
              shrink 0f
              paddingHorizontal 9f
              enabled available
              accessibleName label
              onClick action ]
            @ (if primary then
                   [ background { Color = if available then theme.Success else theme.Chrome.Border } ]
               else
                   [])

        { button "" props with
            Text = None
            Children =
                [ hstack
                      [ gap 6f; align Align.Center ]
                      [ StudioIcon.create icon foreground [ width 15f; height 15f; shrink 0f ]
                        text
                            label
                            [ textStyle
                                  { toTextStyle theme.Text.Secondary with
                                      Size = 11.5f
                                      Color = foreground } ] ] ] }

    let private iconAction
        (theme: Theme)
        (icon: StudioIcon)
        (label: string)
        (color: Color)
        (available: bool)
        (action: unit -> unit)
        : Element =
        { button
              ""
              [ width 28f
                height 28f
                shrink 0f
                padding 0f
                enabled available
                accessibleName label
                onClick action ] with
            Text = None
            Children =
                [ StudioIcon.create icon (if available then color else theme.Text.Muted.Color) [ width 16f; height 16f ] ] }

    let private toolbarDivider (theme: Theme) =
        vstack [ width 1f; height 18f; shrink 0f; background { Color = theme.Chrome.Border } ] []

    let private toolBar (state: IdeState) (dispatch: IdeMsg -> unit) : Element =
        let theme = state.Theme

        let processActive = ProcessState.isActive state.Process
        let canStop = ProcessState.canStop state.Process

        let modeButton icon label mode =
            let active = state.Mode = mode

            button
                ""
                ([ height 26f
                   shrink 0f
                   paddingHorizontal 9f
                   accessibleName label
                   onClick (fun () -> dispatch (SwitchMode mode)) ]
                 @ (if active then
                        [ background { Color = theme.Accent.Primary } ]
                    else
                        []))
            |> fun element ->
                { element with
                    Text = None
                    Children =
                        [ hstack
                              [ gap 5f; align Align.Center ]
                              [ StudioIcon.create
                                    icon
                                    (if active then
                                         theme.Text.OnAccent.Color
                                     else
                                         theme.Text.Secondary.Color)
                                    [ width 14f; height 14f; shrink 0f ]
                                text
                                    label
                                    [ textStyle
                                          { toTextStyle theme.Text.Secondary with
                                              Size = 11f
                                              Color =
                                                  if active then
                                                      theme.Text.OnAccent.Color
                                                  else
                                                      theme.Text.Secondary.Color } ] ] ] }

        let modeControl =
            hstack
                [ background { Color = theme.SurfaceRaised }
                  cornerRadius 8f
                  padding 2f
                  gap 2f
                  shrink 0f
                  align Align.Center ]
                [ modeButton LayoutIcon "Diseño" DesignerView
                  modeButton CodeIcon "Código" CodeView
                  modeButton SplitIcon "Split" SplitView ]

        let buildConfiguration =
            { button
                  ""
                  [ height 26f
                    shrink 0f
                    paddingHorizontal 8f
                    accessibleName "Configuración de build"
                    onClick (fun () ->
                        if not processActive then
                            dispatch (
                                SetBuildConfiguration(
                                    if state.BuildConfiguration = "Debug" then
                                        "Release"
                                    else
                                        "Debug"
                                )
                            )) ] with
                Text = None
                Children =
                    [ hstack
                          [ gap 4f; align Align.Center ]
                          [ text
                                state.BuildConfiguration
                                [ textStyle
                                      { toTextStyle theme.Text.Secondary with
                                          Size = 11f } ]
                            StudioIcon.create ChevronDownIcon theme.Text.Muted.Color [ width 12f; height 12f ] ] ] }

        let undoAvailable =
            if state.Mode = DesignerView then
                DocumentHistory.canUndo state.DesignerHistory
            else
                state.ActiveDocumentId
                |> Option.bind (fun id -> Map.tryFind id state.Documents)
                |> Option.exists (fun editor -> not editor.UndoStack.IsEmpty)

        let redoAvailable =
            if state.Mode = DesignerView then
                DocumentHistory.canRedo state.DesignerHistory
            else
                state.ActiveDocumentId
                |> Option.bind (fun id -> Map.tryFind id state.Documents)
                |> Option.exists (fun editor -> not editor.RedoStack.IsEmpty)

        let errorBadge =
            { button
                  ""
                  [ height 28f
                    shrink 0f
                    paddingHorizontal 8f
                    accessibleName "Errores"
                    onClick (fun () -> dispatch ToggleErrorList) ] with
                Text = None
                Children =
                    [ hstack
                          [ gap 5f; align Align.Center ]
                          [ StudioIcon.create
                                ErrorIcon
                                (if state.ErrorCount > 0 then
                                     theme.Danger
                                 else
                                     theme.Text.Muted.Color)
                                [ width 14f; height 14f ]
                            text
                                (string state.ErrorCount)
                                [ textStyle
                                      { toTextStyle theme.Text.Secondary with
                                          Size = 10.5f
                                          Color =
                                              if state.ErrorCount > 0 then
                                                  theme.Danger
                                              else
                                                  theme.Text.Muted.Color } ] ] ] }

        hstack
            [ background { Color = theme.Chrome.Toolbar }
              border
                  { Width = theme.BorderWidth
                    Color = theme.Chrome.Border }
              align Align.Center
              paddingHorizontal 10f
              paddingVertical 4f
              gap 6f
              height theme.Metrics.ToolbarHeight
              shrink 0f ]
            [ modeControl
              toolbarDivider theme
              buildConfiguration
              text
                  state.Project.Name
                  [ textStyle
                        { toTextStyle theme.Text.Muted with
                            Size = 10.5f } ]
              vstack [ grow 1f; height 1f; shrink 1f ] []
              iconAction theme UndoIcon "Deshacer" theme.Text.Secondary.Color undoAvailable (fun () ->
                  dispatch (
                      if state.Mode = DesignerView then
                          UndoDesigner
                      else
                          EditorKeyDown(Fenix.Platform.KeyZ, editModifiers false)
                  ))
              iconAction theme RedoIcon "Rehacer" theme.Text.Secondary.Color redoAvailable (fun () ->
                  dispatch (
                      if state.Mode = DesignerView then
                          RedoDesigner
                      else
                          EditorKeyDown(Fenix.Platform.KeyZ, editModifiers true)
                  ))
              iconAction theme SaveIcon "Guardar" theme.Text.Secondary.Color state.ActiveDocumentId.IsSome (fun () ->
                  dispatch SaveDocument)
              iconAction theme CheckIcon "Guardar todo" theme.Text.Secondary.Color true (fun () -> dispatch SaveProject)
              toolbarDivider theme
              toolButton theme BuildIcon "Build" theme.Accent.Primary true false (fun () -> dispatch BuildProject)
              toolButton theme RunIcon "Run" theme.Text.OnAccent.Color true true (fun () -> dispatch RunProject)
              iconAction theme StopIcon "Stop" theme.Danger canStop (fun () -> dispatch StopProject)
              toolButton theme TestIcon "Tests" theme.Success true false (fun () ->
                  dispatch (ExecuteLocalAction LocalTests))
              toolbarDivider theme
              iconAction theme ExternalIcon "Ver generado" theme.Text.Secondary.Color true (fun () ->
                  dispatch ExportFSharpCode)
              errorBadge
              iconAction theme SettingsIcon "Ajustes" theme.Text.Secondary.Color true (fun () ->
                  dispatch (SelectStudioPanel SettingsPanel)) ]

    let private fileAppearance (theme: Theme) (path: string) =
        match System.IO.Path.GetExtension(path).ToLowerInvariant() with
        | ".fs"
        | ".fsi" -> FileIcon, theme.Accent.Primary
        | ".json" -> FileIcon, theme.Warning
        | ".fsproj"
        | ".sln"
        | ".slnx" -> FileIcon, theme.Info
        | _ -> FileIcon, theme.Text.Secondary.Color

    let private documentTabs (state: IdeState) (dispatch: IdeMsg -> unit) : Element =
        let theme = state.Theme

        let openFiles = state.Project.Files |> List.filter (fun file -> file.IsOpen)

        let closeButton (path: string) active =
            { button
                  ""
                  [ width 18f
                    height 18f
                    padding 0f
                    accessibleName ("Cerrar " + System.IO.Path.GetFileName path)
                    onClick (fun () -> dispatch (CloseFile path)) ] with
                Text = None
                Children =
                    [ StudioIcon.create
                          CloseIcon
                          (if active then
                               theme.Text.Secondary.Color
                           else
                               theme.Text.Muted.Color)
                          [ width 11f; height 11f ] ] }

        let tab (file: ProjectFile) =
            let active = state.ActiveDocumentId = Some file.RelativePath
            let icon, iconColor = fileAppearance theme file.RelativePath

            hstack
                [ height 34f
                  shrink 0f
                  background
                      { Color =
                          if active then
                              theme.Editor.Background
                          else
                              theme.Chrome.Toolbar } ]
                [ vstack
                      [ width (if active then 2f else 0f)
                        heightFill
                        shrink 0f
                        background { Color = theme.Accent.Primary } ]
                      []
                  hstack
                      [ paddingHorizontal 9f
                        gap 6f
                        align Align.Center
                        onClick (fun () -> dispatch (OpenFile file.RelativePath)) ]
                      ([ StudioIcon.create icon iconColor [ width 13f; height 13f; shrink 0f ]
                         text
                             (System.IO.Path.GetFileName file.RelativePath)
                             [ maxWidth 180f
                               textAlign TextAlign.Left
                               textStyle
                                   { toTextStyle theme.Text.Primary with
                                       Size = 11.5f
                                       Bold = active
                                       Color =
                                           if active then
                                               theme.Text.Primary.Color
                                           else
                                               theme.Text.Secondary.Color } ] ]
                       @ (if file.IsDirty then
                              [ vstack
                                    [ width 6f
                                      height 6f
                                      cornerRadius 3f
                                      shrink 0f
                                      background { Color = theme.Warning } ]
                                    [] ]
                          else
                              [])
                       @ [ closeButton file.RelativePath active ]) ]

        if openFiles.IsEmpty then
            vstack [] []
        else
            hstack
                [ background { Color = theme.Chrome.Toolbar }
                  border
                      { Width = theme.BorderWidth
                        Color = theme.Chrome.Border }
                  align Align.End
                  paddingHorizontal 6f
                  gap 2f
                  height theme.Metrics.TabBarHeight
                  shrink 0f ]
                [ hstack [ grow 1f; overflow Overflow.Hidden; gap 2f; align Align.End ] (openFiles |> List.map tab)
                  { button
                        ""
                        [ height 24f
                          shrink 0f
                          paddingHorizontal 8f
                          margin 4f
                          accessibleName "Documentos abiertos"
                          onClick (fun () -> dispatch OpenCommandPalette) ] with
                      Text = None
                      Children =
                          [ hstack
                                [ gap 4f; align Align.Center ]
                                [ StudioIcon.create FileIcon theme.Text.Muted.Color [ width 12f; height 12f ]
                                  text
                                      (string openFiles.Length)
                                      [ textStyle
                                            { toTextStyle theme.Text.Muted with
                                                Size = 10f } ] ] ] } ]

    let private breadcrumb (state: IdeState) (dispatch: IdeMsg -> unit) : Element =
        let theme = state.Theme

        let activePath = state.ActiveDocumentId

        let activeName =
            activePath
            |> Option.map (fun path -> System.IO.Path.GetFileName path)
            |> Option.defaultValue "Sin documento"

        let icon, iconColor =
            activePath
            |> Option.map (fileAppearance theme)
            |> Option.defaultValue (FileIcon, theme.Text.Muted.Color)

        hstack
            [ height 28f
              shrink 0f
              paddingHorizontal 14f
              gap 6f
              align Align.Center
              background { Color = theme.Editor.Background }
              border
                  { Width = theme.BorderWidth
                    Color = theme.Chrome.Border } ]
            [ StudioIcon.create FolderIcon theme.Text.Muted.Color [ width 12f; height 12f; shrink 0f ]
              text
                  state.Project.Name
                  [ shrink 0f
                    textStyle
                        { toTextStyle theme.Text.Muted with
                            Size = 10.5f } ]
              StudioIcon.create ChevronRightIcon theme.Text.Muted.Color [ width 10f; height 10f; shrink 0f ]
              StudioIcon.create icon iconColor [ width 12f; height 12f; shrink 0f ]
              text
                  activeName
                  [ shrink 0f
                    textStyle
                        { toTextStyle theme.Text.Secondary with
                            Size = 10.5f } ]
              vstack [ grow 1f; height 1f; shrink 1f ] []
              iconAction theme MoreIcon "Más acciones" theme.Text.Muted.Color true (fun () ->
                  dispatch OpenCommandPalette) ]

    let private codeEditorView (state: IdeState) (dispatch: IdeMsg -> unit) : Element =
        let theme = state.Theme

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

    let private mainWorkspace
        (state: IdeState)
        (dispatch: IdeMsg -> unit)
        (previewSlots: Map<string, Element>)
        : Element =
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
                  DesignerSurface.createWithSlots
                      theme
                      state.Designer
                      state.DesignerZoom
                      previewSlots
                      surfaceHandlers
                      [ key DesignerSurface.defaultKey; grow 1f ] ]

        let codeView = codeEditorView state dispatch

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

        let tabBtn icon label isActive action =
            button
                ""
                ([ height 26f
                   shrink 0f
                   paddingHorizontal 9f
                   accessibleName label
                   onClick action ]
                 @ (if isActive then
                        [ background { Color = theme.SurfaceRaised } ]
                    else
                        []))
            |> fun element ->
                { element with
                    Text = None
                    Children =
                        [ hstack
                              [ gap 5f; align Align.Center ]
                              [ StudioIcon.create
                                    icon
                                    (if isActive then
                                         theme.Accent.Primary
                                     else
                                         theme.Text.Muted.Color)
                                    [ width 13f; height 13f; shrink 0f ]
                                text
                                    label
                                    [ textStyle
                                          { toTextStyle theme.Text.Secondary with
                                              Size = 11f
                                              Color =
                                                  if isActive then
                                                      theme.Text.Primary.Color
                                                  else
                                                      theme.Text.Muted.Color } ] ] ] }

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
                  [ height theme.Metrics.PanelHeaderHeight
                    shrink 0f
                    gap 2f
                    paddingHorizontal 8f
                    paddingVertical 4f
                    background { Color = theme.Chrome.Toolbar }
                    border
                        { Width = theme.BorderWidth
                          Color = theme.Chrome.Border } ]
                  [ tabBtn CommandIcon "Output" (state.BottomPanelTab = OutputTab) (fun () ->
                        dispatch (SwitchBottomPanel OutputTab))
                    tabBtn WarningIcon "Errores" (state.BottomPanelTab = ErrorsTab) (fun () ->
                        dispatch (SwitchBottomPanel ErrorsTab))
                    tabBtn SearchIcon "Buscar" (state.BottomPanelTab = SearchTab) (fun () ->
                        dispatch (SwitchBottomPanel SearchTab))
                    vstack [ grow 1f; height 1f; shrink 1f ] []
                    tabBtn PanelBottomIcon "Ocultar  Ctrl+J" false (fun () -> dispatch ToggleBottomPanel) ]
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

        let indent depth = 8f + float32 depth * 14f

        let rec render depth entry =
            match entry with
            | ProjectFolder(name, children) ->
                hstack
                    [ height 24f
                      widthFill
                      paddingLeft (indent depth)
                      gap 5f
                      align Align.Center ]
                    [ StudioIcon.create ChevronDownIcon theme.Text.Muted.Color [ width 11f; height 11f; shrink 0f ]
                      StudioIcon.create FolderIcon theme.Warning [ width 13f; height 13f; shrink 0f ]
                      text
                          name
                          [ textStyle
                                { toTextStyle theme.Text.Secondary with
                                    Size = 11.5f
                                    Bold = true } ] ]
                :: (children |> List.collect (render (depth + 1)))
            | ProjectFileEntry file ->
                let name = System.IO.Path.GetFileName file.RelativePath
                let active = state.ActiveDocumentId = Some file.RelativePath
                let icon, iconColor = fileAppearance theme file.RelativePath

                let props =
                    [ widthFill
                      height 24f
                      paddingLeft (indent depth)
                      paddingRight 8f
                      accessibleName name
                      onClick (fun () -> dispatch (OpenFile file.RelativePath)) ]
                    @ (if active then
                           [ background { Color = theme.Accent.Subtle } ]
                       else
                           [])

                [ { button "" props with
                      Text = None
                      Children =
                          [ hstack
                                [ widthFill; gap 6f; align Align.Center ]
                                ([ StudioIcon.create icon iconColor [ width 13f; height 13f; shrink 0f ]
                                   text
                                       name
                                       [ grow 1f
                                         textAlign TextAlign.Left
                                         textStyle
                                             { toTextStyle theme.Text.Secondary with
                                                 Size = 11.5f
                                                 Bold = active
                                                 Color =
                                                     if active then
                                                         theme.Text.Primary.Color
                                                     else
                                                         theme.Text.Secondary.Color } ] ]
                                 @ (if file.IsDirty then
                                        [ vstack
                                              [ width 6f
                                                height 6f
                                                cornerRadius 3f
                                                shrink 0f
                                                background { Color = theme.Warning } ]
                                              [] ]
                                    else
                                        [])) ] } ]

        if entries.IsEmpty then
            [ hstack
                  [ height 28f; paddingHorizontal 10f; align Align.Center ]
                  [ text
                        "Sin archivos"
                        [ textStyle
                              { toTextStyle theme.Text.Muted with
                                  Size = 11f
                                  Italic = true } ] ] ]
        else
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
                [ background { Color = theme.Chrome.Sidebar } ]

        let header =
            hstack
                [ height theme.Metrics.PanelHeaderHeight
                  shrink 0f
                  paddingHorizontal 10f
                  gap 2f
                  align Align.Center
                  border
                      { Width = theme.BorderWidth
                        Color = theme.Chrome.Border } ]
                [ text
                      "EXPLORADOR"
                      [ shrink 0f
                        textStyle
                            { toTextStyle theme.Text.Muted with
                                Size = 10f
                                Bold = true } ]
                  vstack [ grow 1f; height 1f; shrink 1f ] []
                  iconAction theme PlusIcon "Nuevo archivo" theme.Text.Secondary.Color true (fun () ->
                      dispatch (ShowFilePrompt NewFile))
                  iconAction theme EditIcon "Renombrar archivo" theme.Text.Secondary.Color true (fun () ->
                      dispatch (ShowFilePrompt RenameFile))
                  iconAction theme TrashIcon "Borrar archivo" theme.Danger true (fun () ->
                      dispatch (ShowFilePrompt DeleteFile)) ]

        let projectRow =
            hstack
                [ height 30f; shrink 0f; paddingHorizontal 10f; gap 6f; align Align.Center ]
                [ StudioIcon.create ChevronDownIcon theme.Text.Muted.Color [ width 11f; height 11f; shrink 0f ]
                  StudioIcon.create FolderIcon theme.Warning [ width 14f; height 14f; shrink 0f ]
                  text
                      state.Project.Name
                      [ grow 1f
                        textAlign TextAlign.Left
                        textStyle
                            { toTextStyle theme.Text.Primary with
                                Size = 12f
                                Bold = true } ]
                  text
                      (string state.Project.Files.Length)
                      [ textStyle
                            { toTextStyle theme.Text.Muted with
                                Size = 10f } ] ]

        let tree = projectTree theme state.Project.Files |> renderProjectTree state dispatch

        let designerSection =
            if state.Mode = CodeView || state.Mode = ReviewView then
                []
            else
                [ vstack [ height 8f ] []
                  text
                      "HERRAMIENTAS"
                      [ textStyle
                            { toTextStyle theme.Text.Muted with
                                Size = 10f
                                Bold = true } ]
                  TextInput.create
                      theme
                      state.ToolboxQuery
                      "Buscar control..."
                      [ key "toolbox.search"; height 28f; shrink 0f ]
                      (fun query -> dispatch (SetToolboxQuery query))
                  toolbox ]

        vstack
            [ heightFill
              minWidth 160f
              background { Color = theme.Chrome.Sidebar }
              border
                  { Width = theme.BorderWidth
                    Color = theme.Chrome.Border } ]
            [ header
              ScrollContainer.create
                  theme
                  [ key "studio.explorer"
                    direction Direction.Column
                    grow 1f
                    widthFill
                    padding 6f
                    gap 2f
                    overflow Overflow.Scroll ]
                  ([ projectRow ] @ tree @ designerSection) ]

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

        let separator =
            text
                "·"
                [ textStyle
                      { toTextStyle theme.Text.Muted with
                          Size = 10f } ]

        let statusDot =
            vstack
                [ width 6f
                  height 6f
                  shrink 0f
                  cornerRadius 3f
                  background { Color = processColor } ]
                []

        let language =
            state.ActiveDocumentId
            |> Option.map (fun path ->
                match System.IO.Path.GetExtension(path).ToLowerInvariant() with
                | ".fs"
                | ".fsi" -> "F#"
                | ".json" -> "JSON"
                | ".fsproj" -> "MSBuild"
                | ".md" -> "Markdown"
                | _ -> "Texto")
            |> Option.defaultValue "Sin documento"

        hstack
            [ background { Color = theme.Chrome.StatusBar }
              border
                  { Width = theme.BorderWidth
                    Color = theme.Chrome.Border }
              align Align.Center
              height theme.Metrics.StatusBarHeight
              shrink 0f
              paddingHorizontal 10f
              gap 7f ]
            [ statusDot
              text
                  state.StatusMessage
                  [ textStyle
                        { toTextStyle theme.Text.Primary with
                            Size = 10.5f } ]
              separator
              text
                  state.Project.Name
                  [ textStyle
                        { toTextStyle theme.Text.Muted with
                            Size = 10f } ]
              vstack [ grow 1f; height 1f; shrink 1f ] []
              text
                  (sprintf "Ln %d, Col %d" state.CursorLine state.CursorCol)
                  [ textStyle
                        { toTextStyle theme.Text.Secondary with
                            Size = 10f } ]
              separator
              text
                  language
                  [ textStyle
                        { toTextStyle theme.Text.Secondary with
                            Size = 10f } ]
              separator
              text
                  "UTF-8"
                  [ textStyle
                        { toTextStyle theme.Text.Muted with
                            Size = 10f } ]
              separator
              text
                  (ProcessState.statusText state.Process)
                  [ textStyle
                        { toTextStyle theme.Text.Secondary with
                            Size = 10f
                            Color = processColor } ]
              separator
              text
                  "WebGPU · .NET 10"
                  [ textStyle
                        { toTextStyle theme.Text.Muted with
                            Size = 10f } ] ]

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

    let private modePromptView (theme: Theme) (mode: WorkspaceMode) (hasProject: bool) (dispatch: IdeMsg -> unit) =
        let modeName =
            match mode with
            | SplitView -> "Diseño + Código"
            | DesignerView -> "Diseño"
            | CodeView -> "Código"
            | ReviewView -> "Revisión"

        Dialog.createCompact
            theme
            ("Modo " + modeName)
            true
            []
            (fun () -> dispatch CancelPendingMode)
            (vstack
                [ gap 12f; padding 8f ]
                [ text
                      (if hasProject then
                           "Este proyecto todavía no tiene un documento de diseño (.fenix.json)."
                       else
                           "Todavía no hay un proyecto abierto.")
                      [ textStyle (toTextStyle theme.Text.Primary)
                        textAlign TextAlign.Left
                        textWrap true ]
                  text
                      (if hasProject then
                           "El modo Diseño usa un documento propio; no convierte código F# existente. Podés crear uno ahora y se abrirá en el modo elegido."
                       else
                           "Abrí o creá un proyecto Fenix para usar el Diseño visual.")
                      [ textStyle (toTextStyle theme.Text.Secondary)
                        textAlign TextAlign.Left
                        textWrap true ]
                  hstack
                      [ gap 8f ]
                      [ if hasProject then
                            modalButton theme "Crear documento de diseño" (fun () -> dispatch CreateDesignerDocument)
                        else
                            modalButton theme "Abrir proyecto" (fun () -> dispatch (ShowProjectDialog OpenProject))
                        modalButton theme "Cancelar" (fun () -> dispatch CancelPendingMode) ] ])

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
        let credential = CredentialState.ofStatus ai.KeyStatus

        let credentialTone =
            match credential with
            | CredentialPresent -> theme.Success
            | CredentialMissing -> theme.Danger
            | CredentialWorking -> theme.Warning
            | CredentialUnchecked -> theme.Text.Muted.Color

        let label value =
            text
                value
                [ widthFill
                  textStyle (toTextStyle theme.Text.Secondary)
                  textWrap true
                  textAlign TextAlign.Left
                  shrink 0f ]

        let caption value =
            text
                value
                [ widthFill
                  textStyle
                      { toTextStyle theme.Text.Muted with
                          Size = 9.5f }
                  textWrap true
                  textAlign TextAlign.Left
                  shrink 0f ]

        let mono value =
            text
                value
                [ widthFill
                  textStyle
                      { FontFamily = theme.Typography.MonoFamily
                        Size = 10f
                        Color = theme.Text.Secondary.Color
                        Bold = false
                        Italic = false }
                  textWrap true
                  textAlign TextAlign.Left
                  shrink 0f ]

        let dot color =
            vstack
                [ width 6f
                  height 6f
                  shrink 0f
                  cornerRadius 3f
                  background { Color = color } ]
                []

        let pill value color backgroundColor =
            hstack
                [ height 18f
                  shrink 0f
                  paddingHorizontal 6f
                  align Align.Center
                  cornerRadius theme.CornerRadius
                  background { Color = backgroundColor } ]
                [ text
                      value
                      [ textStyle
                            { toTextStyle theme.Text.Secondary with
                                Color = color
                                Size = 9.5f
                                Bold = true }
                        shrink 0f ] ]

        let card (children: Element list) =
            vstack
                [ widthFill
                  shrink 0f
                  gap 7f
                  padding 10f
                  cornerRadius theme.CornerRadius
                  background { Color = theme.SurfaceRaised }
                  align Align.Start ]
                children

        let action captionValue available message =
            button
                captionValue
                [ enabled available
                  height theme.Metrics.ButtonHeight
                  shrink 0f
                  paddingHorizontal 8f
                  cornerRadius theme.Metrics.ControlRadius
                  textStyle (toTextStyle theme.Text.Secondary)
                  onClick (fun () ->
                      if available then
                          dispatch message) ]

        let primary captionValue available message =
            button
                captionValue
                [ enabled available
                  height theme.Metrics.ButtonHeight
                  shrink 0f
                  paddingHorizontal 10f
                  cornerRadius theme.Metrics.ControlRadius
                  background { Color = theme.Accent.Primary }
                  textStyle (toTextStyle theme.Text.OnAccent)
                  onClick (fun () ->
                      if available then
                          dispatch message) ]

        let danger captionValue available message =
            button
                captionValue
                [ enabled available
                  height theme.Metrics.ButtonHeight
                  shrink 0f
                  paddingHorizontal 8f
                  cornerRadius theme.Metrics.ControlRadius
                  textStyle
                      { toTextStyle theme.Text.Secondary with
                          Color = theme.Danger }
                  onClick (fun () ->
                      if available then
                          dispatch message) ]

        let textAction captionValue available message =
            button
                captionValue
                [ enabled available
                  height 22f
                  shrink 0f
                  paddingHorizontal 6f
                  cornerRadius theme.CornerRadius
                  textStyle
                      { toTextStyle theme.Text.Secondary with
                          Size = 10.5f
                          Color = theme.Accent.Primary }
                  onClick (fun () ->
                      if available then
                          dispatch message) ]

        let section (title: string) detail =
            hstack
                [ gap 6f; widthFill; align Align.Center; shrink 0f ]
                [ text
                      (title.ToUpperInvariant())
                      [ textStyle
                            { toTextStyle theme.Text.Muted with
                                Size = 10f
                                Bold = true }
                        shrink 0f ]
                  vstack [ grow 1f; height 1f; shrink 1f; background { Color = theme.Chrome.Border } ] []
                  match detail with
                  | Some value ->
                      text
                          value
                          [ textStyle
                                { toTextStyle theme.Text.Muted with
                                    Size = 9.5f }
                            shrink 0f ]
                  | None -> () ]

        let activityColor kind =
            match kind with
            | ActivityCommandFailed -> theme.Danger
            | ActivityCommandSucceeded -> theme.Success
            | ActivityInspection -> theme.Accent.Primary
            | ActivityEdit -> theme.Warning
            | ActivityRead -> theme.Text.Muted.Color
            | _ -> theme.Text.Secondary.Color

        let activityRow value =
            let info = TaskTypes.activityInfo value

            hstack
                [ gap 8f; widthFill; align Align.Start; shrink 0f ]
                [ vstack [ width 6f; shrink 0f; paddingTop 4f ] [ dot (activityColor info.Kind) ]
                  vstack
                      [ grow 1f; gap 1f; align Align.Start; shrink 0f ]
                      [ text
                            info.Label
                            [ textStyle
                                  { toTextStyle theme.Text.Secondary with
                                      Color = activityColor info.Kind
                                      Size = 10f
                                      Bold = true }
                              shrink 0f ]
                        if not (System.String.IsNullOrWhiteSpace info.Detail) then
                            text
                                info.Detail
                                [ textStyle
                                      { toTextStyle theme.Text.Secondary with
                                          Size = 10.5f }
                                  textWrap true
                                  textAlign TextAlign.Left
                                  shrink 0f ] ] ]

        let credentialCard =
            card
                [ hstack
                      [ gap 6f; widthFill; align Align.Center; shrink 0f ]
                      [ dot credentialTone
                        text
                            ("Estado · " + CredentialState.text credential)
                            [ textStyle
                                  { toTextStyle theme.Text.Secondary with
                                      Color = credentialTone
                                      Size = 10.5f
                                      Bold = true }
                              shrink 0f ]
                        vstack [ grow 1f; height 1f; shrink 1f ] []
                        action "Comprobar" (not ai.Busy) CheckAssistantKey ]
                  text
                      (ai.KeyStatus
                       |> Option.defaultValue
                           "Guardá la API key en el keyring o definí DEEPSEEK_API_KEY. Si existe, el keyring tiene prioridad.")
                      [ textStyle
                            { toTextStyle theme.Text.Secondary with
                                Size = 10f }
                        textWrap true
                        textAlign TextAlign.Left
                        shrink 0f ]
                  TextInput.create
                      theme
                      ai.KeyDraft
                      "API key de DeepSeek"
                      [ key "assistant.key"; height 30f; masked true; enabled (not ai.Busy) ]
                      (AssistantKeyChanged >> dispatch)
                  hstack
                      [ gap 4f; wrap Wrap.Wrap; shrink 0f ]
                      [ primary "Guardar" (not ai.Busy && ai.KeyDraft.Trim() <> "") SaveAssistantKey
                        danger "Borrar" (not ai.Busy) RemoveAssistantKey
                        action "Probar conexión" (not ai.Busy) TestAssistantConnection ]
                  caption "La credencial nunca se guarda en el proyecto, los logs ni el transcript." ]

        let sessionCard =
            card
                [ hstack
                      [ gap 6f; widthFill; align Align.Center; shrink 0f ]
                      [ text
                            "MODELO"
                            [ textStyle
                                  { toTextStyle theme.Text.Muted with
                                      Size = 9.5f
                                      Bold = true }
                              shrink 0f ]
                        vstack [ grow 1f; height 1f; shrink 1f ] []
                        action "Nueva sesión" (not ai.Busy) NewAssistantSession ]
                  TextInput.create
                      theme
                      ai.Model
                      "Modelo"
                      [ key "assistant.model"; height 30f; enabled (not ai.Busy) ]
                      (AssistantModelChanged >> dispatch)
                  caption "Chat sin worktree: lee fuentes autorizadas y propone archivos. No ejecuta build ni tests."
                  text
                      "WORKSPACE"
                      [ textStyle
                            { toTextStyle theme.Text.Muted with
                                Size = 9.5f
                                Bold = true }
                        shrink 0f ]
                  mono (
                      ai.Workspace
                      |> Option.defaultWith (fun () -> StudioAi.workspaceRoot state.Project.RootPath)
                  ) ]

        let conversationCard =
            card
                [ if ai.Transcript = "" then
                      label
                          "Pedí una mejora del proyecto. El asistente puede leer fuentes autorizadas del workspace y proponer archivos para tu revisión. Guardá primero tus cambios."

                      caption "Para un agente con worktree, build, tests e inspección semántica, usá Tareas."
                      textAction "Abrir centro de tareas" true (SelectStudioPanel TasksPanel)
                  else
                      text
                          ai.Transcript
                          [ textStyle (toTextStyle theme.Text.Secondary)
                            textWrap true
                            textAlign TextAlign.Left
                            shrink 0f ] ]

        let proposals =
            if ai.Proposals.IsEmpty then
                card
                    [ caption
                          "Todavía no hay propuestas. Ningún cambio se aplica sin tu confirmación y sin revisar el diff." ]
            else
                vstack
                    [ widthFill; gap 6f; shrink 0f ]
                    [ for proposal in ai.Proposals do
                          let selected = ai.Selected = Some proposal.Id

                          vstack
                              [ widthFill
                                shrink 0f
                                gap 5f
                                padding 9f
                                cornerRadius theme.CornerRadius
                                background { Color = theme.SurfaceRaised }
                                border
                                    { Width = if selected then theme.Focus.Width else theme.BorderWidth
                                      Color =
                                        if selected then
                                            theme.Accent.Primary
                                        else
                                            theme.Chrome.Border }
                                align Align.Start ]
                              [ mono proposal.Path
                                hstack
                                    [ gap 6f; widthFill; align Align.Center; shrink 0f ]
                                    [ pill
                                          (if proposal.Applied then
                                               "aplicado sin validar"
                                           else
                                               "pendiente")
                                          (if proposal.Applied then theme.Warning else theme.Info)
                                          theme.Surface
                                      vstack [ grow 1f; height 1f; shrink 1f ] [] ]
                                if not (System.String.IsNullOrWhiteSpace proposal.Reason) then
                                    label proposal.Reason
                                hstack
                                    [ gap 4f; wrap Wrap.Wrap; shrink 0f ]
                                    [ action "Revisar diff" true (ReviewAssistantProposal proposal.Id)
                                      if proposal.Applied then
                                          action "Deshacer" (not ai.Busy) (ApplyAssistantProposal(proposal.Id, true))
                                      else
                                          primary
                                              "Aplicar"
                                              (not ai.Busy && ai.Selected = Some proposal.Id && state.Mode = ReviewView)
                                              (ApplyAssistantProposal(proposal.Id, false))

                                          danger "Rechazar" (not ai.Busy) (RejectAssistantProposal proposal.Id) ]
                                if not proposal.Applied && ai.Selected <> Some proposal.Id then
                                    caption "Revisá el diff antes de aplicar: evita confirmar cambios a ciegas." ] ]

        let activity = ai.Activity |> List.rev |> List.truncate 12 |> List.rev

        vstack
            [ heightFill; minWidth 300f; background { Color = theme.Surface } ]
            [ hstack
                  [ height theme.Metrics.PanelHeaderHeight
                    shrink 0f
                    paddingHorizontal 10f
                    gap 6f
                    align Align.Center
                    border
                        { Width = theme.BorderWidth
                          Color = theme.Chrome.Border } ]
                  [ text
                        "Asistente"
                        [ textStyle
                              { toTextStyle theme.Text.Primary with
                                  Size = 14f
                                  Bold = true }
                          shrink 0f ]
                    pill "Chat" theme.Text.Primary.Color theme.Accent.Subtle
                    vstack [ grow 1f; height 1f; shrink 1f ] []
                    textAction "Tareas" true (SelectStudioPanel TasksPanel) ]
              ScrollContainer.create
                  theme
                  [ key "assistant.content"
                    grow 1f
                    heightFill
                    direction Direction.Column
                    overflow Overflow.Scroll
                    padding 10f
                    gap 10f ]
                  [ section "Credencial" None
                    credentialCard
                    section "Sesión" None
                    sessionCard
                    section
                        "Conversación"
                        (Some(
                            if ai.Busy then
                                "en curso"
                            else
                                sprintf "salida %s" (TaskTypes.formatTokens ai.OutputTokens)
                        ))
                    conversationCard
                    match ai.Error with
                    | Some error ->
                        text
                            error
                            [ widthFill
                              shrink 0f
                              padding 8f
                              cornerRadius theme.CornerRadius
                              background { Color = theme.SurfaceRaised }
                              border
                                  { Width = theme.BorderWidth
                                    Color = theme.Danger }
                              textStyle
                                  { toTextStyle theme.Text.Secondary with
                                      Color = theme.Danger
                                      Size = 10.5f }
                              textWrap true
                              textAlign TextAlign.Left ]
                    | None -> ()
                    if not activity.IsEmpty then
                        section "Actividad" (Some(sprintf "%d eventos" activity.Length))

                        card
                            [ for item in activity do
                                  activityRow item ]
                    section "Propuestas" (Some(sprintf "%d" ai.Proposals.Length))
                    proposals
                    caption (
                        sprintf
                            "Tokens reportados: entrada %s · salida %s. Límites: 24 rondas, 40000 tokens de salida, 30 minutos."
                            (TaskTypes.formatTokens ai.InputTokens)
                            (TaskTypes.formatTokens ai.OutputTokens)
                    )
                    caption "Build y Tests se ejecutan desde la toolbar; el asistente no ejecuta comandos." ]
              vstack
                  [ padding 10f
                    gap 6f
                    shrink 0f
                    background { Color = theme.Surface }
                    border
                        { Width = theme.BorderWidth
                          Color = theme.Chrome.Border } ]
                  [ TextInput.create
                        theme
                        ai.Prompt
                        "Pedile una mejora al IDE…"
                        [ key "assistant.prompt"; height 36f; enabled (not ai.Busy) ]
                        (AssistantPromptChanged >> dispatch)
                    hstack
                        [ gap 4f; wrap Wrap.Wrap; shrink 0f ]
                        [ primary
                              (if ai.Busy then
                                   "Trabajando…"
                               elif System.String.IsNullOrWhiteSpace ai.Prompt then
                                   "Escribí una petición"
                               else
                                   "Enviar contexto y petición")
                              (not ai.Busy && not (System.String.IsNullOrWhiteSpace ai.Prompt))
                              SendAssistantPrompt
                          if ai.Busy then
                              danger "Detener" true CancelAssistant ]
                    vstack
                        [ gap 2f; widthFill; align Align.Start; shrink 0f ]
                        [ caption "Chat sin worktree. Para trabajo aislado con evidencia, usá Tareas."
                          textAction "Abrir centro de tareas" true (SelectStudioPanel TasksPanel) ] ] ]

    let private toolsPanel (state: IdeState) dispatch =
        let theme = state.Theme

        let action label message =
            modalButton theme label (fun () -> dispatch message)

        let label value =
            text value [ textStyle (toTextStyle theme.Text.Secondary); textWrap true; shrink 0f ]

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

        vstack [ heightFill; minWidth 160f; background { Color = theme.Chrome.Sidebar } ] [ content ]

    let private shell
        (state: IdeState)
        (dispatch: IdeMsg -> unit)
        (slots: Map<string, Element>)
        (fallback: Element)
        : Element =
        let theme = state.Theme

        let liveDesign =
            if state.Project.ProjectFilePath.IsSome && state.DesignerLoadError.IsNone then
                let path = System.IO.Path.Combine(state.Project.RootPath, state.DesignDocumentPath)

                if StudioDesign.isStudioPath path then
                    Some state.Designer.RootNode
                else
                    None
            else
                None

        let design =
            match liveDesign with
            | Some root -> Some root
            | None ->
                match StudioDesign.document.Value with
                | Result.Ok root -> Some root
                | Result.Error _ -> None

        let content =
            match design with
            | Some root when (DesignerDocument.validate root |> Result.isOk) ->
                DesignRuntime.renderWith
                    { DesignRuntime.context theme with
                        Slots = slots }
                    root
            | _ -> fallback

        let backdrop =
            vstack
                [ widthFill; heightFill; paddingTop theme.Metrics.MenuBarHeight ]
                [ hstack
                      [ widthFill
                        heightFill
                        key "studio.menu.backdrop"
                        onClick (fun () -> dispatch CloseMenu) ]
                      [] ]

        let layers =
            if state.OpenMenu.IsSome then
                [ content; backdrop; menuLayer state dispatch ]
            else
                [ content; menuLayer state dispatch ]

        overlay
            [ widthFill
              heightFill
              background { Color = theme.Chrome.Canvas }
              padding 0f
              gap 0f ]
            layers

    let private render (state: IdeState) (dispatch: IdeMsg -> unit) : Element =
        let theme = state.Theme

        let rail =
            let item icon label active message =
                let iconColor =
                    if active then
                        theme.Accent.Primary
                    else
                        theme.Text.Secondary.Color

                let labelColor =
                    if active then
                        theme.Text.Primary.Color
                    else
                        theme.Text.Muted.Color

                { button
                      ""
                      ([ width theme.Metrics.RailWidth
                         height 56f
                         padding 0f
                         accessibleName label
                         onClick (fun () -> dispatch message) ]
                       @ (if active then
                              [ background { Color = theme.Accent.Subtle } ]
                          else
                              [])) with
                    Text = None
                    Children =
                        [ hstack
                              [ widthFill; heightFill; align Align.Center; justify Justify.Start ]
                              [ vstack
                                    [ width 2f
                                      height (if active then 26f else 0f)
                                      shrink 0f
                                      cornerRadius 1f
                                      background { Color = theme.Accent.Primary } ]
                                    []
                                vstack
                                    [ grow 1f; heightFill; align Align.Center; justify Justify.Center; gap 4f ]
                                    [ StudioIcon.create icon iconColor [ width 22f; height 22f; shrink 0f ]
                                      text
                                          label
                                          [ textStyle
                                                { toTextStyle theme.Text.Secondary with
                                                    Size = 9.5f
                                                    Color = labelColor } ] ] ] ] }

            vstack
                [ width theme.Metrics.RailWidth
                  shrink 0f
                  heightFill
                  background { Color = theme.Chrome.Canvas }
                  border
                      { Width = theme.BorderWidth
                        Color = theme.Chrome.Border }
                  paddingVertical 4f ]
                [ item FilesIcon "Proyecto" (state.StudioPanel = ExplorerPanel) (SelectStudioPanel ExplorerPanel)
                  item
                      SearchIcon
                      "Buscar"
                      (state.BottomVisible && state.BottomPanelTab = SearchTab)
                      (SwitchBottomPanel SearchTab)
                  item ChangesIcon "Cambios" (state.StudioPanel = ChangesPanel) (SelectStudioPanel ChangesPanel)
                  item PackagesIcon "NuGet" (state.StudioPanel = PackagesPanel) (SelectStudioPanel PackagesPanel)
                  item TaskIcon "Tareas" (state.StudioPanel = TasksPanel) (SelectStudioPanel TasksPanel)
                  item AssistantIcon "IA" (state.StudioPanel = AssistantPanel) (SelectStudioPanel AssistantPanel)
                  item SettingsIcon "Ajustes" (state.StudioPanel = SettingsPanel) (SelectStudioPanel SettingsPanel) ]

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

        let previewCenter =
            vstack
                [ grow 1f; heightFill; overflow Overflow.Hidden ]
                [ documentTabs state dispatch
                  breadcrumb state dispatch
                  codeEditorView state dispatch ]

        let previewWorkspace =
            if state.StudioPanel = TasksPanel then
                previewCenter
            else
                split "sidebar" Horizontal state.SidebarRatio (toolsPanel state dispatch) previewCenter

        let previewSlots =
            Map.ofList
                [ "menubar", menuBar state dispatch
                  "toolbar", toolBar state dispatch
                  "rail", rail
                  "workspace", previewWorkspace
                  "status", statusBar state ]

        let center =
            vstack
                [ grow 1f; heightFill; overflow Overflow.Hidden ]
                [ documentTabs state dispatch
                  breadcrumb state dispatch
                  if state.BottomVisible then
                      split
                          "bottom"
                          Vertical
                          state.BottomRatio
                          (mainWorkspace state dispatch previewSlots)
                          (bottomPanel state dispatch)
                  else
                      mainWorkspace state dispatch previewSlots ]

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
            match state.PendingMode with
            | Some mode -> modePromptView theme mode state.Project.ProjectFilePath.IsSome dispatch
            | None ->

                match state.PendingClose, state.ProjectDialog, state.FilePrompt with
                | Some pending, _, _ -> pendingCloseView theme pending dispatch
                | _, Some dialog, _ -> projectDialogView theme dialog dispatch
                | _, _, Some prompt -> filePromptView theme prompt dispatch
                | None, None, None ->
                    let workspaceContent =
                        if state.StudioPanel = TasksPanel then
                            TaskPanel.view state dispatch
                        else
                            split "sidebar" Horizontal state.SidebarRatio (toolsPanel state dispatch) workspace

                    let slots =
                        Map.ofList
                            [ "menubar", menuBar state dispatch
                              "toolbar", toolBar state dispatch
                              "rail", rail
                              "workspace", workspaceContent
                              "status", statusBar state ]

                    let fallback =
                        vstack
                            [ grow 1f; heightFill; widthFill; gap 0f; padding 0f ]
                            [ toolBar state dispatch
                              hstack [ grow 1f; heightFill; overflow Overflow.Hidden ] [ rail; workspaceContent ]
                              statusBar state ]

                    shell state dispatch slots fallback

    let view state dispatch =
        let element = render state dispatch

        match state.UiFocusRequest with
        | Some request -> element |> requestFocus request.Key request.Revision
        | None -> element
