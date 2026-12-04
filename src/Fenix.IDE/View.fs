namespace Fenix.IDE

open System
open Fenix.Core
open Fenix.Layout
open Fenix.Dsl
open Fenix.Dsl.Leaves
open Fenix.Dsl.Props
open Fenix.Controls
open Fenix.Controls.Editor
open Fenix.Designer
open Fenix.Platform
open Fenix.Terminal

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

    let private menuSource menu =
        match menu with
        | FileMenu -> "Archivo"
        | EditMenu -> "Editar"
        | ViewMenu -> "Ver"
        | NavigateMenu -> "Navegar"
        | ProjectMenu -> "Proyecto"
        | BuildMenu -> "Compilar"
        | CodeMenu -> "Código"
        | AgentMenu -> "Agente"
        | HelpMenu -> "Ayuda"

    let private menuLabel menu = Loc.t (menuSource menu)

    let private command menu title shortcut message =
        { Menu = menu
          Title = title
          Shortcut = shortcut
          Message = message }

    let private commands =
        [ command FileMenu "Nuevo archivo" (Some "Ctrl+N") (ShowFilePrompt NewFile)
          command FileMenu "Nuevo proyecto" None (ShowProjectDialog CreateProject)
          command FileMenu "Abrir proyecto" (Some "Ctrl+O") (ShowProjectDialog OpenProject)
          command FileMenu "Guardar" (Some "Ctrl+S") SaveDocument
          command FileMenu "Guardar todo" (Some "Ctrl+Shift+S") SaveProject
          command FileMenu "Ajustes" None (SelectStudioPanel SettingsPanel)
          command EditMenu "Deshacer" (Some "Ctrl+Z") (EditorKeyDown(Fenix.Platform.KeyZ, editModifiers false))
          command EditMenu "Rehacer" (Some "Ctrl+Shift+Z") (EditorKeyDown(Fenix.Platform.KeyZ, editModifiers true))
          command EditMenu "Buscar y reemplazar" (Some "Ctrl+F") (SwitchBottomPanel SearchTab)
          command ViewMenu "Código" (Some "Alt+1") (SwitchMode CodeView)
          command ViewMenu "Diseño" (Some "Alt+2") (SwitchMode DesignerView)
          command ViewMenu "Código y diseño" None (SwitchMode SplitView)
          command ViewMenu "Explorador" None (SelectStudioPanel ExplorerPanel)
          command ViewMenu "Cambios" None (SelectStudioPanel ChangesPanel)
          command ViewMenu "Paquetes NuGet" None (SelectStudioPanel PackagesPanel)
          command ViewMenu "Panel inferior" (Some "Ctrl+J") ToggleBottomPanel
          command ViewMenu "Errores" None ToggleErrorList
          command NavigateMenu "Ir a archivo" (Some "Ctrl+P") OpenCommandPalette
          command NavigateMenu "Ir a línea" (Some "Ctrl+G") (PaletteQueryChanged ":")
          command NavigateMenu "Símbolos del documento" (Some "Ctrl+Shift+O") (PaletteQueryChanged "@")
          command NavigateMenu "Buscar en el proyecto" (Some "Ctrl+Shift+F") SearchWorkspace
          command NavigateMenu "Volver" (Some "Alt+Left") NavigateBack
          command CodeMenu "Formatear documento" (Some "Ctrl+Alt+F") FormatDocument
          command CodeMenu "Ver código F# generado" None ExportFSharpCode
          command ProjectMenu "Agregar documento de diseño" None AddDesignerDocument
          command BuildMenu "Ejecutar" (Some "F5") RunProject
          command BuildMenu "Detener" (Some "Shift+F5") StopProject
          command BuildMenu "Compilar" (Some "Ctrl+Shift+B") BuildProject
          command BuildMenu "Ejecutar tests" (Some "Ctrl+Alt+T") (ExecuteLocalAction LocalTests)
          command AgentMenu "Mostrar u ocultar agente" (Some "Ctrl+Shift+A") ToggleAgentPanel
          command AgentMenu "Sesiones del agente" None (SelectStudioPanel TasksPanel)
          command AgentMenu "Paleta de comandos" (Some "Ctrl+Shift+P") OpenCommandPalette
          command HelpMenu "Abrir la UI de Studio en Diseño" None OpenStudioProject ]

    let private shortcutOf message =
        commands
        |> List.tryPick (fun command -> if command.Message = message then command.Shortcut else None)

    let private hint label message =
        match shortcutOf message with
        | Some shortcut -> label + "  " + shortcut
        | None -> label

    let private shortcutSuffix shortcut =
        match shortcut with
        | Some value -> " · " + value
        | None -> ""

    let private actions () =
        commands
        |> List.map (fun command ->
            menuLabel command.Menu
            + ": "
            + Loc.t command.Title
            + shortcutSuffix command.Shortcut,
            command.Message)

    let private menuBarPadding = 10f
    let private logoWidth = 22f
    let private logoGap = 8f
    let private menuTitleWidth = 92f
    let private menuGap = 2f
    let private menuStartX = menuBarPadding + logoWidth + logoGap + menuTitleWidth + 10f

    let private menuWidth (label: string) =
        System.MathF.Ceiling((16f + 7.5f * float32 label.Length) / 4f) * 4f

    let private menuEntries () =
        [ FileMenu
          EditMenu
          ViewMenu
          NavigateMenu
          CodeMenu
          ProjectMenu
          BuildMenu
          AgentMenu
          HelpMenu ]
        |> List.map (fun menu ->
            let label = menuLabel menu
            menu, label, menuWidth label)

    let private menuAnchorX menu =
        menuEntries ()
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
                ghost
                tooltip label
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
                cornerRadius 8f
                accessibleName (Loc.t "Comandos y archivos")
                tooltip (hint (Loc.t "Paleta de comandos") OpenCommandPalette)
                onClick (fun () -> dispatch OpenCommandPalette) ] with
            Text = None
            Children =
                [ hstack
                      [ widthFill
                        heightFill
                        paddingHorizontal 8f
                        gap 8f
                        align Align.Center
                        justify Justify.Start ]
                      [ StudioIcon.create SearchIcon theme.Text.Muted.Color [ width 16f; height 16f; shrink 0f ]
                        text
                            (Loc.t "Comandos y archivos")
                            [ grow 1f
                              textAlign TextAlign.Left
                              textStyle
                                  { toTextStyle theme.Text.Secondary with
                                      Size = StudioType.label } ]
                        StudioUi.keycap theme (shortcutOf OpenCommandPalette |> Option.defaultValue "") ] ] }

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
                                Size = StudioType.caption
                                Bold = true } ] ]

        let title =
            text
                "Fenix Studio"
                [ width menuTitleWidth
                  shrink 0f
                  textAlign TextAlign.Left
                  textStyle
                      { toTextStyle theme.Text.Primary with
                          Size = StudioType.body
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
                   ghost
                   textStyle
                       { toTextStyle theme.Text.Secondary with
                           Size = StudioType.body
                           Color =
                               if active then
                                   theme.Text.Primary.Color
                               else
                                   theme.Text.Secondary.Color }
                   onClick (fun () -> dispatch message) ]
                 @ (if active then
                        [ background { Color = theme.SurfaceRaised } ]
                    else
                        []))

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
               @ (menuEntries () |> List.map menuButton)
               @ [ vstack [ grow 1f; height 1f; shrink 1f ] []; commandPill theme dispatch ]) with
            Kind = ElementKind.MenuBar
            Semantics =
                { Semantics.Default with
                    Role = Some Role.MenuBar
                    Name = Some(Loc.t "Menú principal") } }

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
                                Size = StudioType.caption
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
                                    Size = StudioType.caption
                                    Color = theme.Text.Muted.Color } ] ]
            | None -> vstack [] []

        { button
              (Loc.t command.Title)
              [ widthFill
                height 28f
                paddingHorizontal 10f
                paddingVertical 0f
                textAlign TextAlign.Left
                textStyle (
                    toTextStyle
                        { theme.Text.Secondary with
                            Size = StudioType.body
                            Color = theme.MenuItem.Normal.Foreground }
                )
                onClick (fun () ->
                    dispatch CloseMenu
                    dispatch command.Message) ] with
            Children = [ shortcut ]
            Semantics =
                { Semantics.Default with
                    Role = Some Role.MenuItem
                    Name = Some(Loc.t command.Title) } }

    let private recentRows (state: IdeState) (dispatch: IdeMsg -> unit) : Element list =
        let theme = state.Theme

        if state.RecentProjects.IsEmpty then
            [ menuGroupLabel theme (Loc.t "Sin proyectos recientes") ]
        else
            menuSeparator theme
            :: menuGroupLabel theme (Loc.t "Recientes")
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
                                        Size = StudioType.body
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
                   [ background
                         { Color =
                             if available then
                                 theme.Accent.Primary
                             else
                                 theme.Chrome.Border } ]
               else
                   [ ghost ])

        { button "" props with
            Text = None
            Children =
                [ hstack
                      [ gap 6f; align Align.Center ]
                      [ StudioIcon.create icon foreground [ width 16f; height 16f; shrink 0f ]
                        text
                            label
                            [ textStyle
                                  { toTextStyle theme.Text.Secondary with
                                      Size = StudioType.label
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
                ghost
                enabled available
                tooltip label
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

        let runConfiguration =
            { button
                  ""
                  [ height 28f
                    shrink 0f
                    paddingHorizontal 8f
                    ghost
                    background { Color = theme.SurfaceRaised }
                    accessibleName (Loc.t "Configuración de build")
                    tooltip (Loc.t "Cambiar entre Debug y Release")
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
                          [ gap 6f; align Align.Center ]
                          [ text
                                (state.BuildConfiguration + " · " + state.Project.Name)
                                [ maxWidth 220f
                                  textStyle
                                      { toTextStyle theme.Text.Primary with
                                          Size = StudioType.label } ]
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

        let undoMessage =
            if state.Mode = DesignerView then
                UndoDesigner
            else
                EditorKeyDown(Fenix.Platform.KeyZ, editModifiers false)

        let redoMessage =
            if state.Mode = DesignerView then
                RedoDesigner
            else
                EditorKeyDown(Fenix.Platform.KeyZ, editModifiers true)

        let secondary = theme.Text.Secondary.Color

        hstack
            [ background { Color = theme.Chrome.Toolbar }
              border
                  { Width = theme.BorderWidth
                    Color = theme.Chrome.Border }
              align Align.Center
              paddingHorizontal 8f
              gap 4f
              height theme.Metrics.ToolbarHeight
              shrink 0f ]
            [ runConfiguration
              toolButton theme RunIcon (Loc.t "Ejecutar") theme.Text.OnAccent.Color true true (fun () ->
                  dispatch RunProject)
              |> tooltip (hint "Ejecutar" RunProject)
              iconAction theme StopIcon (Loc.t "Detener") theme.Danger canStop (fun () -> dispatch StopProject)
              |> tooltip (hint "Detener" StopProject)
              toolButton theme BuildIcon (Loc.t "Compilar") secondary true false (fun () -> dispatch BuildProject)
              |> tooltip (hint "Compilar" BuildProject)
              toolButton theme TestIcon (Loc.t "Tests") secondary true false (fun () ->
                  dispatch (ExecuteLocalAction LocalTests))
              |> tooltip (hint "Ejecutar tests" (ExecuteLocalAction LocalTests))
              toolbarDivider theme
              iconAction theme UndoIcon (Loc.t "Deshacer") secondary undoAvailable (fun () -> dispatch undoMessage)
              |> tooltip (hint "Deshacer" (EditorKeyDown(Fenix.Platform.KeyZ, editModifiers false)))
              iconAction theme RedoIcon (Loc.t "Rehacer") secondary redoAvailable (fun () -> dispatch redoMessage)
              |> tooltip (hint "Rehacer" (EditorKeyDown(Fenix.Platform.KeyZ, editModifiers true)))
              vstack [ grow 1f; height 1f; shrink 1f ] []
              iconAction
                  theme
                  AssistantIcon
                  (if state.AgentVisible then
                       (Loc.t "Ocultar agente")
                   else
                       (Loc.t "Mostrar agente"))
                  (if state.AgentVisible then
                       theme.Text.Primary.Color
                   else
                       secondary)
                  true
                  (fun () -> dispatch ToggleAgentPanel)
              |> tooltip (
                  hint
                      (if state.AgentVisible then
                           (Loc.t "Ocultar agente")
                       else
                           (Loc.t "Mostrar agente"))
                      ToggleAgentPanel
              ) ]

    let private fileAppearance (theme: Theme) (path: string) =
        match System.IO.Path.GetExtension(path).ToLowerInvariant() with
        | ".fs"
        | ".fsi"
        | ".json"
        | ".fsproj"
        | ".sln"
        | ".slnx"
        | _ -> FileIcon, theme.Text.Muted.Color

    let private modeSwitch (state: IdeState) (dispatch: IdeMsg -> unit) : Element =
        let theme = state.Theme

        let segment label mode =
            let active = state.Mode = mode

            button
                label
                ([ height 22f
                   shrink 0f
                   paddingHorizontal 9f
                   ghost
                   accessibleName label
                   tooltip (hint label (SwitchMode mode))
                   textStyle
                       { toTextStyle theme.Text.Secondary with
                           Size = StudioType.label
                           Bold = active
                           Color =
                               if active then
                                   theme.Text.Primary.Color
                               else
                                   theme.Text.Muted.Color }
                   onClick (fun () -> dispatch (SwitchMode mode)) ]
                 @ (if active then
                        [ background { Color = theme.Background } ]
                    else
                        []))

        hstack
            [ shrink 0f
              align Align.Center
              alignSelf Align.Center
              padding 2f
              gap 2f
              cornerRadius theme.Metrics.ControlRadius
              background { Color = theme.SurfaceRaised } ]
            [ segment (Loc.t "Código") CodeView
              segment (Loc.t "Diseño") DesignerView
              segment (Loc.t "Dividido") SplitView ]

    let private documentTabs (state: IdeState) (dispatch: IdeMsg -> unit) : Element =
        let theme = state.Theme

        let openFiles = state.Project.Files |> List.filter (fun file -> file.IsOpen)

        let closeButton (path: string) active =
            { button
                  ""
                  [ width 18f
                    height 18f
                    padding 0f
                    accessibleName (Loc.t "Cerrar" + " " + System.IO.Path.GetFileName path)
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
                        background { Color = theme.Text.Muted.Color } ]
                      []
                  hstack
                      [ paddingHorizontal 9f
                        gap 6f
                        align Align.Center
                        onClick (fun () -> dispatch (OpenFile file.RelativePath)) ]
                      ([ StudioIcon.create icon iconColor [ width 16f; height 16f; shrink 0f ]
                         text
                             (System.IO.Path.GetFileName file.RelativePath)
                             [ maxWidth 180f
                               textAlign TextAlign.Left
                               textStyle
                                   { toTextStyle theme.Text.Primary with
                                       Size = StudioType.label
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
                  modeSwitch state dispatch ]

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
                            Size = StudioType.caption } ]
              StudioIcon.create ChevronRightIcon theme.Text.Muted.Color [ width 12f; height 12f; shrink 0f ]
              StudioIcon.create icon iconColor [ width 12f; height 12f; shrink 0f ]
              text
                  activeName
                  [ shrink 0f
                    textStyle
                        { toTextStyle theme.Text.Secondary with
                            Size = StudioType.caption } ]
              vstack [ grow 1f; height 1f; shrink 1f ] []
              iconAction theme MoreIcon (Loc.t "Más acciones") theme.Text.Muted.Color true (fun () ->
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
            | None -> text (Loc.t "Sin documento abierto") [ textStyle (toTextStyle theme.Text.Secondary) ]
        | None -> text (Loc.t "Sin documento abierto") [ textStyle (toTextStyle theme.Text.Secondary) ]

    let private designerBar (state: IdeState) (dispatch: IdeMsg -> unit) : Element =
        let theme = state.Theme
        let selected = DesignerEditing.selected state.Designer |> List.length

        let small (label: string) (hintText: string) handler =
            button
                label
                [ height 24f
                  shrink 0f
                  paddingHorizontal 7f
                  ghost
                  tooltip hintText
                  textStyle
                      { toTextStyle theme.Text.Secondary with
                          Size = StudioType.label }
                  onClick handler ]

        hstack
            [ height theme.Metrics.TabBarHeight
              widthFill
              shrink 0f
              gap 2f
              paddingHorizontal 8f
              align Align.Center
              background { Color = theme.Chrome.Toolbar } ]
            [ small "−" (Loc.t "Alejar") (fun () -> dispatch (SetDesignerZoom(state.DesignerZoom - 0.25f)))
              small (sprintf "%.0f%%" (state.DesignerZoom * 100f)) (Loc.t "Restablecer zoom") (fun () ->
                  dispatch (SetDesignerZoom 1f))
              small "+" (Loc.t "Acercar") (fun () -> dispatch (SetDesignerZoom(state.DesignerZoom + 0.25f)))
              toolbarDivider theme
              StudioUi.segmented
                  theme
                  [ (Loc.t "Cuadrícula"), state.Designer.ShowGrid, (fun () -> dispatch ToggleDesignerGrid) ]
              StudioUi.spacer ()
              text
                  (match selected with
                   | 0 -> (Loc.t "Sin selección")
                   | 1 -> (Loc.t "1 seleccionado")
                   | count -> sprintf (Loc.fmt "%d seleccionados") count)
                  [ shrink 0f
                    textStyle
                        { toTextStyle theme.Text.Muted with
                            Size = StudioType.label } ]
              StudioUi.iconButton
                  theme
                  TrashIcon
                  (Loc.t "Eliminar selección" + "  " + Loc.t "Supr")
                  theme.Text.Secondary.Color
                  (selected > 0)
                  (fun () -> dispatch DeleteDesignerSelection) ]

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
                [ designerBar state dispatch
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

    let private terminalStatusText (status: TerminalStatus) =
        match status with
        | TerminalSessionStarting -> "iniciando"
        | TerminalSessionRunning -> ""
        | TerminalSessionExited exit -> sprintf (Loc.fmt "salida %d") exit.ExitCode
        | TerminalSessionFailed _ -> "error"

    let private terminalExited (status: TerminalStatus) =
        match status with
        | TerminalSessionExited _ -> true
        | _ -> false

    let private terminalPanel (state: IdeState) (dispatch: IdeMsg -> unit) : Element =
        let theme = state.Theme

        let sessionTab (session: TerminalSessionInfo) =
            let active = state.Terminal.Active = Some session.Id
            let status = terminalStatusText session.Status

            hstack
                [ gap 2f; shrink 0f ]
                [ button
                      (if String.IsNullOrEmpty status then
                           session.Title
                       else
                           sprintf "%s  %s" session.Title status)
                      ([ height 28f
                         paddingHorizontal 8f
                         textStyle
                             { toTextStyle theme.Text.Secondary with
                                 Size = StudioType.caption
                                 Color =
                                     if active then
                                         theme.Text.Primary.Color
                                     else
                                         theme.Text.Muted.Color }
                         background { Color = if active then theme.SurfaceRaised else theme.Surface }
                         onClick (fun () -> dispatch (TerminalSelect session.Id)) ])
                  button
                      "x"
                      [ width 20f
                        height 28f
                        paddingHorizontal 0f
                        textStyle (toTextStyle theme.Text.Muted)
                        onClick (fun () -> dispatch (TerminalClose session.Id)) ] ]

        let sessionBar =
            hstack
                [ height 28f
                  shrink 0f
                  gap 4f
                  paddingHorizontal 6f
                  background { Color = theme.Chrome.Toolbar } ]
                ([ for session in state.Terminal.Sessions do
                       sessionTab session
                   button
                       "+"
                       [ width 24f
                         height 28f
                         paddingHorizontal 0f
                         textStyle (toTextStyle theme.Text.Secondary)
                         onClick (fun () -> dispatch NewTerminal) ]
                   vstack [ grow 1f; height 1f; shrink 1f ] [] ]
                 @ (match state.Terminal.Active with
                    | Some id ->
                        match TerminalPanelState.session id state.Terminal with
                        | Some session when terminalExited session.Status ->
                            [ button
                                  (Loc.t "Reiniciar")
                                  [ height 24f
                                    textStyle (toTextStyle theme.Text.Secondary)
                                    onClick (fun () -> dispatch (TerminalRestart id)) ] ]
                        | _ -> []
                    | None -> []))

        let content =
            match state.Terminal.Active with
            | None ->
                vstack
                    [ grow 1f; heightFill; align Align.Center; justify Justify.Center; gap 6f ]
                    [ text (Loc.t "Sin terminal") [ textStyle (toTextStyle theme.Text.Muted) ]
                      button
                          (Loc.t "Nueva terminal")
                          [ height 28f
                            textStyle (toTextStyle theme.Text.Secondary)
                            onClick (fun () -> dispatch NewTerminal) ] ]
            | Some id ->
                match TerminalPanelState.session id state.Terminal with
                | None -> text (Loc.t "La terminal ya no existe") [ textStyle (toTextStyle theme.Text.Muted) ]
                | Some session ->
                    match TerminalRuntime.snapshot id state.Terminal.ScrollOffset with
                    | None ->
                        vstack
                            [ grow 1f; heightFill; align Align.Center; justify Justify.Center; gap 6f ]
                            [ text
                                  (match session.Status with
                                   | TerminalSessionStarting -> (Loc.t "Iniciando terminal…")
                                   | TerminalSessionFailed message -> message
                                   | _ -> (Loc.t "Terminal sin salida"))
                                  [ textStyle (toTextStyle theme.Text.Muted) ]
                              button
                                  (Loc.t "Reintentar")
                                  [ height 28f
                                    textStyle (toTextStyle theme.Text.Secondary)
                                    onClick (fun () -> dispatch (TerminalRestart id)) ] ]
                    | Some snapshot ->
                        let viewState =
                            state.Terminal.ViewStates
                            |> Map.tryFind id
                            |> Option.defaultValue TerminalViewState.Empty

                        let handlers =
                            { OnKey =
                                fun key modifiers ->
                                    if not (TerminalShortcuts.isReservedKey key modifiers) then
                                        if key = Unknown 75 && modifiers.Shift then
                                            dispatch (TerminalScrolled(id, float32 snapshot.Size.Rows))
                                        elif key = Unknown 78 && modifiers.Shift then
                                            dispatch (TerminalScrolled(id, float32 -snapshot.Size.Rows))
                                        elif key = Home && modifiers.Ctrl then
                                            dispatch (TerminalScrolled(id, float32 snapshot.ScrollbackCount))
                                        elif key = End && modifiers.Ctrl then
                                            dispatch (TerminalScrolled(id, float32 -snapshot.ScrollbackCount))
                                        else
                                            let context =
                                                { ApplicationCursorKeys = snapshot.Modes.ApplicationCursorKeys
                                                  BracketedPaste = snapshot.Modes.BracketedPaste }

                                            let payload = Keys.encodeKey context modifiers key

                                            if payload.Length > 0 then
                                                dispatch (TerminalInput(id, payload))
                              OnText =
                                fun text ->
                                    let payload = Keys.encodeText text

                                    if payload.Length > 0 then
                                        dispatch (TerminalInput(id, payload))
                              OnScroll = fun delta -> dispatch (TerminalScrolled(id, float32 delta))
                              OnSelectionChanged = fun selection -> dispatch (TerminalSelectionChanged(id, selection))
                              OnGridChanged =
                                fun size -> IdeRuntime.post (fun () -> dispatch (TerminalGridChanged(id, size)))
                              OnCopy = fun () -> dispatch (TerminalCopy id)
                              OnPaste = fun () -> dispatch (TerminalPaste id) }

                        TerminalView.create
                            theme
                            snapshot
                            viewState
                            state.Terminal.Focused
                            (Some state.TerminalSettings.FontSize)
                            handlers
                            [ key (TerminalSessionId.key id)
                              grow 1f
                              heightFill
                              onFocus (fun () -> dispatch (TerminalFocusChanged true))
                              onBlur (fun () -> dispatch (TerminalFocusChanged false)) ]

        vstack [ grow 1f; heightFill; overflow Overflow.Hidden ] [ sessionBar; content ]

    let private bottomPanel (state: IdeState) (dispatch: IdeMsg -> unit) : Element =
        let theme = state.Theme

        let tabBtn label isActive action =
            StudioUi.tab theme label isActive action

        let problemCount = state.ErrorListState.Errors.Length

        let content =
            match state.BottomPanelTab with
            | OutputTab ->
                OutputPanel.createWithLabels
                    theme
                    { Title = ""; Clear = Loc.t "Limpiar" }
                    state.OutputMessages
                    [ grow 1f ]
                    (fun () -> dispatch ClearOutput)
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
                    [ if errs.IsEmpty then
                          StudioUi.note theme (Loc.t "Sin problemas")
                      for err in errs do
                          let color =
                              match err.Severity with
                              | SeverityError -> theme.Danger
                              | SeverityWarning -> theme.Warning
                              | SeverityInfo -> theme.Text.Muted.Color

                          button
                              (sprintf
                                  "%s   %s %d:%d"
                                  err.Message
                                  (System.IO.Path.GetFileName err.FileName)
                                  err.Line
                                  err.Column)
                              [ widthFill
                                height 24f
                                shrink 0f
                                paddingHorizontal 8f
                                ghost
                                textAlign TextAlign.Left
                                textStyle
                                    { toTextStyle theme.Text.Secondary with
                                        Size = StudioType.label
                                        Color = color }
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
                      StudioUi.actions
                          [ StudioUi.action theme (Loc.t "Buscar en todo el proyecto") true (fun () ->
                                dispatch SearchWorkspace) ]
                      for result in state.WorkspaceMatches do
                          StudioUi.row
                              theme
                              (sprintf "%s:%d  %s" result.Path result.Line (result.Preview.Trim()))
                              (fun () -> dispatch (NavigateTo(result.Path, result.Line, result.Column))) ]
            | TerminalTab -> terminalPanel state dispatch

        vstack
            [ background { Color = theme.Surface }
              border
                  { Width = 1f
                    Color = theme.Chrome.Border }
              minHeight 100f
              grow 1f ]
            [ StudioUi.tabs
                  theme
                  [ hstack
                        [ heightFill; shrink 0f; align Align.Center ]
                        [ StudioUi.iconButton
                              theme
                              PanelBottomIcon
                              (hint (Loc.t "Ocultar panel") ToggleBottomPanel)
                              theme.Text.Secondary.Color
                              true
                              (fun () -> dispatch ToggleBottomPanel) ] ]
                  [ tabBtn
                        (if problemCount > 0 then
                             sprintf (Loc.fmt "Problemas %d") problemCount
                         else
                             (Loc.t "Problemas"))
                        (state.BottomPanelTab = ErrorsTab)
                        (fun () -> dispatch (SwitchBottomPanel ErrorsTab))
                    tabBtn (Loc.t "Salida") (state.BottomPanelTab = OutputTab) (fun () ->
                        dispatch (SwitchBottomPanel OutputTab))
                    tabBtn (Loc.t "Terminal") (state.BottomPanelTab = TerminalTab) (fun () ->
                        dispatch (SwitchBottomPanel TerminalTab))
                    tabBtn (Loc.t "Buscar") (state.BottomPanelTab = SearchTab) (fun () ->
                        dispatch (SwitchBottomPanel SearchTab)) ]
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
                    [ StudioIcon.create ChevronDownIcon theme.Text.Muted.Color [ width 12f; height 12f; shrink 0f ]
                      StudioIcon.create FolderIcon theme.Text.Muted.Color [ width 16f; height 16f; shrink 0f ]
                      text
                          name
                          [ textStyle
                                { toTextStyle theme.Text.Secondary with
                                    Size = StudioType.label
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
                           [ background { Color = theme.SurfaceRaised } ]
                       else
                           [])

                [ { button "" props with
                      Text = None
                      Children =
                          [ hstack
                                [ widthFill; gap 6f; align Align.Center ]
                                ([ StudioIcon.create icon iconColor [ width 16f; height 16f; shrink 0f ]
                                   text
                                       name
                                       [ grow 1f
                                         textAlign TextAlign.Left
                                         textStyle
                                             { toTextStyle theme.Text.Secondary with
                                                 Size = StudioType.label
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
                        (Loc.t "Sin archivos")
                        [ textStyle
                              { toTextStyle theme.Text.Muted with
                                  Size = StudioType.caption
                                  Italic = true } ] ] ]
        else
            entries |> List.collect (render 0)

    let private leftSidebar (state: IdeState) (dispatch: IdeMsg -> unit) : Element =
        let theme = state.Theme

        let toolbox =
            ToolboxPalette.createInteractiveTranslated
                theme
                Loc.t
                state.ToolboxQuery
                { OnStart = DesignerSurface.startToolbox DesignerSurface.defaultKey
                  OnMove = DesignerSurface.moveToolbox DesignerSurface.defaultKey
                  OnFinish =
                    fun point ->
                        DesignerSurface.finishToolbox DesignerSurface.defaultKey point (fun kind ->
                            dispatch (AddControl kind)) }
                (fun kind -> dispatch (AddControl kind))
                (fun () -> DesignerSurface.cancel DesignerSurface.defaultKey)
                []

        let header =
            StudioUi.header
                theme
                (Loc.t "Explorador")
                [ StudioUi.iconButton theme PlusIcon (Loc.t "Nuevo archivo") theme.Text.Secondary.Color true (fun () ->
                      dispatch (ShowFilePrompt NewFile))
                  StudioUi.iconButton
                      theme
                      EditIcon
                      (Loc.t "Renombrar archivo")
                      theme.Text.Secondary.Color
                      true
                      (fun () -> dispatch (ShowFilePrompt RenameFile))
                  StudioUi.iconButton
                      theme
                      TrashIcon
                      (Loc.t "Borrar archivo")
                      theme.Text.Secondary.Color
                      true
                      (fun () -> dispatch (ShowFilePrompt DeleteFile)) ]

        let projectRow =
            hstack
                [ height 30f; shrink 0f; paddingHorizontal 10f; gap 6f; align Align.Center ]
                [ StudioIcon.create ChevronDownIcon theme.Text.Muted.Color [ width 12f; height 12f; shrink 0f ]
                  StudioIcon.create FolderIcon theme.Text.Muted.Color [ width 16f; height 16f; shrink 0f ]
                  text
                      state.Project.Name
                      [ grow 1f
                        textAlign TextAlign.Left
                        textStyle
                            { toTextStyle theme.Text.Primary with
                                Size = StudioType.label
                                Bold = true } ]
                  text
                      (string state.Project.Files.Length)
                      [ textStyle
                            { toTextStyle theme.Text.Muted with
                                Size = StudioType.caption } ] ]

        let tree = projectTree theme state.Project.Files |> renderProjectTree state dispatch

        let designerSection =
            if state.Mode = CodeView || state.Mode = ReviewView then
                []
            else
                [ StudioUi.section theme (Loc.t "Insertar")
                  StudioUi.input
                      theme
                      state.ToolboxQuery
                      (Loc.t "Buscar control")
                      [ key "toolbox.search"; height 28f; shrink 0f ]
                      (fun query -> dispatch (SetToolboxQuery query))
                  toolbox ]

        vstack
            [ heightFill; widthFill; background { Color = theme.Chrome.Sidebar } ]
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
              PropertyInspector.createWith
                  theme
                  Loc.t
                  state.Designer
                  (fun operations -> dispatch (ApplyDesignerOperations operations))
                  (fun id -> dispatch (DeleteNode id))
                  [ grow 1f ] ]

    let private statusBar (state: IdeState) (dispatch: IdeMsg -> unit) : Element =
        let theme = state.Theme

        let errorCount, warningCount =
            state.ErrorListState.Errors
            |> List.fold
                (fun (errors, warnings) err ->
                    match err.Severity with
                    | SeverityError -> errors + 1, warnings
                    | SeverityWarning -> errors, warnings + 1
                    | SeverityInfo -> errors, warnings)
                (0, 0)

        let problems =
            let label =
                match errorCount, warningCount with
                | 0, 0 -> (Loc.t "Sin problemas")
                | 1, 0 -> sprintf (Loc.fmt "%d error") 1
                | errors, 0 -> sprintf (Loc.fmt "%d errores") errors
                | 0, 1 -> sprintf (Loc.fmt "%d advertencia") 1
                | 0, warnings -> sprintf (Loc.fmt "%d advertencias") warnings
                | errors, warnings -> sprintf (Loc.fmt "%d errores · %d advertencias") errors warnings

            let color =
                if errorCount > 0 then theme.Danger
                elif warningCount > 0 then theme.Warning
                else theme.Text.Muted.Color

            button
                label
                [ heightFill
                  shrink 0f
                  paddingHorizontal 6f
                  ghost
                  accessibleName (Loc.t "Problemas")
                  tooltip (Loc.t "Mostrar problemas")
                  textStyle
                      { toTextStyle theme.Text.Secondary with
                          Size = StudioType.caption
                          Color = color }
                  onClick (fun () -> dispatch (SwitchBottomPanel ErrorsTab)) ]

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
                          Size = StudioType.caption } ]

        let working =
            state.TaskBusy
            || state.Tasks |> List.exists (fun task -> TaskTypes.isActive task.Status)
            || (match state.Process.Status with
                | ProcessBuilding
                | ProcessRunning -> true
                | _ -> false)

        let ember =
            vstack
                [ width 8f
                  height 8f
                  shrink 0f
                  cornerRadius 4f
                  accessibleName (Loc.t "Trabajando")
                  background { Color = theme.Accent.Primary } ]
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
                | _ -> (Loc.t "Texto"))
            |> Option.defaultValue "Sin documento"

        hstack
            [ background { Color = theme.Chrome.StatusBar }
              border
                  { Width = theme.BorderWidth
                    Color = theme.Chrome.Border }
              align Align.Center
              height theme.Metrics.StatusBarHeight
              shrink 0f
              paddingHorizontal 12f
              gap 8f ]
            [ if working then
                  ember
              text
                  (state.StatusMessage.TrimEnd('.'))
                  [ textStyle
                        { toTextStyle theme.Text.Primary with
                            Size = StudioType.caption } ]
              separator
              text
                  state.Project.Name
                  [ textStyle
                        { toTextStyle theme.Text.Muted with
                            Size = StudioType.caption } ]
              separator
              problems
              vstack [ grow 1f; height 1f; shrink 1f ] []
              text
                  (sprintf "Ln %d, Col %d" state.CursorLine state.CursorCol)
                  [ textStyle
                        { toTextStyle theme.Text.Secondary with
                            Size = StudioType.caption } ]
              separator
              text
                  language
                  [ textStyle
                        { toTextStyle theme.Text.Secondary with
                            Size = StudioType.caption } ]
              separator
              text
                  (ProcessState.statusText state.Process)
                  [ textStyle
                        { toTextStyle theme.Text.Secondary with
                            Size = StudioType.caption
                            Color = processColor } ] ]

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
            (Loc.t "Cerrar archivo")
            true
            []
            (fun () -> dispatch PendingCloseCancel)
            (vstack
                [ gap 12f; padding 4f ]
                [ text
                      (sprintf (Loc.fmt "El archivo %s tiene cambios sin guardar.") name)
                      [ textStyle (toTextStyle theme.Text.Primary) ]
                  hstack
                      [ gap 8f ]
                      [ modalButton theme (Loc.t "Guardar") (fun () -> dispatch PendingCloseSave)
                        modalButton theme (Loc.t "Descartar") (fun () -> dispatch PendingCloseDiscard)
                        modalButton theme (Loc.t "Cancelar") (fun () -> dispatch PendingCloseCancel) ] ])

    let private projectDialogView (theme: Theme) (dialog: ProjectDialog) (dispatch: IdeMsg -> unit) =
        let title =
            match dialog.Mode with
            | CreateProject -> (Loc.t "Nuevo proyecto")
            | OpenProject -> (Loc.t "Abrir proyecto")

        let submitLabel =
            match dialog.Mode with
            | CreateProject -> (Loc.t "Crear")
            | OpenProject -> (Loc.t "Abrir")

        Dialog.create
            theme
            title
            true
            []
            (fun () -> dispatch ProjectDialogCancel)
            (vstack
                [ gap 10f; padding 4f ]
                [ text (Loc.t "Ruta del proyecto") [ textStyle (toTextStyle theme.Text.Secondary) ]
                  TextInput.create
                      theme
                      dialog.Path
                      (Loc.t "Ruta del proyecto")
                      [ key "project.path"; height 28f ]
                      (fun path -> dispatch (ProjectDialogPathChanged path))
                  if dialog.Mode = CreateProject then
                      text (Loc.t "Nombre") [ textStyle (toTextStyle theme.Text.Secondary) ]

                      TextInput.create
                          theme
                          dialog.Name
                          (Loc.t "Nombre del proyecto")
                          [ key "project.name"; height 28f ]
                          (fun name -> dispatch (ProjectDialogNameChanged name))
                  match dialog.Error with
                  | Some message ->
                      text
                          message
                          [ textStyle
                                { FontFamily = "Arial"
                                  Size = StudioType.label
                                  Color = theme.Danger
                                  Bold = false
                                  Italic = false } ]
                  | None -> ()
                  hstack
                      [ gap 8f ]
                      [ modalButton theme submitLabel (fun () -> dispatch ProjectDialogSubmit)
                        modalButton theme (Loc.t "Cancelar") (fun () -> dispatch ProjectDialogCancel) ] ])

    let private filePromptView (theme: Theme) (prompt: FilePrompt) (dispatch: IdeMsg -> unit) =
        let title, submitLabel =
            match prompt.Mode with
            | NewFile -> (Loc.t "Nuevo archivo"), (Loc.t "Crear")
            | RenameFile -> (Loc.t "Renombrar archivo"), (Loc.t "Renombrar")
            | DeleteFile -> (Loc.t "Borrar archivo"), (Loc.t "Borrar")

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
                          (sprintf (Loc.fmt "Se borrará %s del proyecto.") prompt.Path)
                          [ textStyle (toTextStyle theme.Text.Primary) ]
                  | NewFile
                  | RenameFile ->
                      text (Loc.t "Ruta relativa al proyecto") [ textStyle (toTextStyle theme.Text.Secondary) ]

                      TextInput.create
                          theme
                          prompt.Path
                          (Loc.t "Ruta relativa")
                          [ key "file.path"; height 28f ]
                          (fun path -> dispatch (FilePromptPathChanged path))
                  match prompt.Error with
                  | Some message ->
                      text
                          message
                          [ textStyle
                                { FontFamily = "Arial"
                                  Size = StudioType.label
                                  Color = theme.Danger
                                  Bold = false
                                  Italic = false } ]
                  | None -> ()
                  hstack
                      [ gap 8f ]
                      [ modalButton theme submitLabel (fun () -> dispatch FilePromptSubmit)
                        modalButton theme (Loc.t "Cancelar") (fun () -> dispatch FilePromptCancel) ] ])

    let private modePromptView (theme: Theme) (mode: WorkspaceMode) (hasProject: bool) (dispatch: IdeMsg -> unit) =
        let modeName =
            match mode with
            | SplitView -> (Loc.t "Diseño + Código")
            | DesignerView -> (Loc.t "Diseño")
            | CodeView -> (Loc.t "Código")
            | ReviewView -> (Loc.t "Revisión")

        Dialog.createCompact
            theme
            (sprintf (Loc.fmt "Modo %s") modeName)
            true
            []
            (fun () -> dispatch CancelPendingMode)
            (vstack
                [ gap 12f; padding 8f ]
                [ text
                      (if hasProject then
                           (Loc.t "Este proyecto todavía no tiene un documento de diseño (.fenix.json).")
                       else
                           (Loc.t "Todavía no hay un proyecto abierto."))
                      [ textStyle (toTextStyle theme.Text.Primary)
                        textAlign TextAlign.Left
                        textWrap true ]
                  text
                      (if hasProject then
                           (Loc.t
                               "El modo Diseño usa un documento propio; no convierte código F# existente. Podés crear uno ahora y se abrirá en el modo elegido.")
                       else
                           (Loc.t "Abrí o creá un proyecto Fenix para usar el Diseño visual."))
                      [ textStyle (toTextStyle theme.Text.Secondary)
                        textAlign TextAlign.Left
                        textWrap true ]
                  hstack
                      [ gap 8f ]
                      [ if hasProject then
                            modalButton theme (Loc.t "Crear documento de diseño") (fun () ->
                                dispatch CreateDesignerDocument)
                        else
                            modalButton theme (Loc.t "Abrir proyecto") (fun () ->
                                dispatch (ShowProjectDialog OpenProject))
                        modalButton theme (Loc.t "Cancelar") (fun () -> dispatch CancelPendingMode) ] ])

    let private palette (state: IdeState) query dispatch =
        let theme = state.Theme

        Dialog.create
            theme
            (Loc.t "Paleta de comandos")
            true
            []
            (fun () -> dispatch CloseCommandPalette)
            (ScrollContainer.create
                theme
                [ key "studio.palette.list"
                  direction Direction.Column
                  gap 6f
                  overflow Overflow.Scroll ]
                [ TextInput.create
                      theme
                      query
                      (Loc.t "Buscar comando")
                      [ key "studio.palette"; height 30f ]
                      (fun value -> dispatch (PaletteQueryChanged value))
                  for label, message in actions () do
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
                          modalButton theme (sprintf (Loc.fmt "Ir a la línea %d") line) (fun () ->
                              dispatch CloseCommandPalette
                              dispatch (NavigateTo(path, line, 1)))
                      | _ ->
                          text
                              (Loc.t "Escribí : seguido del número de línea.")
                              [ textStyle (toTextStyle theme.Text.Secondary) ]
                  | Some(path, editor) when query.StartsWith "@" ->
                      for index = 0 to editor.Buffer.Lines.Length - 1 do
                          let line = editor.Buffer.Lines.[index].Trim()

                          if [ "let "; "type "; "module "; "member "; "and " ] |> List.exists line.StartsWith then
                              if line.Contains(query.Substring(1), System.StringComparison.OrdinalIgnoreCase) then
                                  modalButton theme (sprintf "%d  %s" (index + 1) line) (fun () ->
                                      dispatch CloseCommandPalette
                                      dispatch (NavigateTo(path, index + 1, 1)))
                  | _ -> ()
                  modalButton theme (Loc.t "Cerrar") (fun () -> dispatch CloseCommandPalette) ])

    let private settingsPanel (state: IdeState) dispatch =
        let theme = state.Theme

        let updateTheme change =
            dispatch (SetThemeSettings(change state.ThemeSettings))

        let swatch (name: string, color: Color) =
            let selected =
                state.ThemeSettings.Accent.R = color.R
                && state.ThemeSettings.Accent.G = color.G
                && state.ThemeSettings.Accent.B = color.B

            button
                ""
                [ width 22f
                  height 22f
                  shrink 0f
                  cornerRadius 11f
                  background { Color = color }
                  border
                      { Width = if selected then theme.Focus.Width else 0f
                        Color = theme.Text.Primary.Color }
                  tooltip name
                  accessibleName name
                  onClick (fun () -> updateTheme (fun settings -> { settings with Accent = color })) ]

        let numberInput caption field value =
            StudioUi.field
                theme
                caption
                (StudioUi.input theme (string value) caption [ key ("settings.task." + field); height 28f ] (fun text ->
                    match System.Int32.TryParse text with
                    | true, parsed -> dispatch (SetTaskLimit(field, parsed))
                    | _ -> ()))

        StudioUi.panel
            theme
            (Loc.t "Ajustes")
            []
            (StudioUi.body
                theme
                "settings.body"
                [ StudioUi.section theme (Loc.t "Apariencia")
                  StudioUi.field
                      theme
                      (Loc.t "Idioma")
                      (StudioUi.segmented
                          theme
                          (Loc.languages
                           |> List.map (fun language ->
                               Loc.name language,
                               state.Language = language,
                               fun () -> dispatch (SetLanguage language))))
                  StudioUi.field
                      theme
                      (Loc.t "Tema")
                      (StudioUi.segmented
                          theme
                          (ThemeRecipe.stock
                           |> List.map (fun recipe ->
                               recipe.Name,
                               state.ThemeSettings.Recipe = recipe.Name,
                               fun () -> dispatch (SetThemeSettings(Themes.settingsFor recipe)))))
                  StudioUi.field
                      theme
                      (Loc.t "Acento")
                      (hstack [ gap 6f; shrink 0f; align Align.Center ] (Themes.accentPresets |> List.map swatch))
                  StudioUi.field
                      theme
                      (Loc.t "Densidad")
                      (StudioUi.segmented
                          theme
                          [ (Loc.t "Cómoda"),
                            state.ThemeSettings.Density = Comfortable,
                            fun () -> updateTheme (fun settings -> { settings with Density = Comfortable })
                            (Loc.t "Compacta"),
                            state.ThemeSettings.Density = Compact,
                            fun () -> updateTheme (fun settings -> { settings with Density = Compact }) ])
                  StudioUi.field
                      theme
                      (Loc.t "Tamaño del código")
                      (hstack
                          [ gap 6f; shrink 0f; align Align.Center ]
                          [ StudioUi.action theme "−" true (fun () ->
                                dispatch (SetEditorFontSize(state.EditorFontSize - 1f)))
                            text
                                (sprintf "%.0f pt" state.EditorFontSize)
                                [ width 44f
                                  textStyle
                                      { toTextStyle theme.Text.Primary with
                                          Size = StudioType.label } ]
                            StudioUi.action theme "+" true (fun () ->
                                dispatch (SetEditorFontSize(state.EditorFontSize + 1f))) ])
                  StudioUi.section theme (Loc.t "Agente")
                  TaskPanel.providerSettings state dispatch
                  StudioUi.note theme (Loc.t "Límites por sesión. Se aplican a sesiones nuevas y en curso.")
                  hstack
                      [ widthFill; shrink 0f; gap 8f ]
                      [ vstack
                            [ grow 1f; gap 6f ]
                            [ numberInput (Loc.t "Rondas") "rounds" state.TaskLimits.MaxRounds
                              numberInput (Loc.t "Minutos") "minutes" state.TaskLimits.MaxMinutes ]
                        vstack
                            [ grow 1f; gap 6f ]
                            [ numberInput (Loc.t "Tokens de salida") "tokens" state.TaskLimits.MaxOutputTokens
                              numberInput (Loc.t "Patches") "patches" state.TaskLimits.MaxPatches ] ]
                  StudioUi.section theme (Loc.t "Tests")
                  StudioUi.field
                      theme
                      (Loc.t "Proyecto de tests")
                      (StudioUi.input
                          theme
                          state.TestProject
                          (Loc.t "Vacío usa el proyecto activo")
                          [ key "settings.testProject"; height 28f ]
                          (fun path -> dispatch (SetTestProject path))) ])

    let private toolsPanel (state: IdeState) dispatch =
        let theme = state.Theme

        match state.StudioPanel with
        | ExplorerPanel
        | TasksPanel -> leftSidebar state dispatch
        | ChangesPanel ->
            StudioUi.panel
                theme
                (Loc.t "Cambios")
                [ StudioUi.iconButton
                      theme
                      RefreshIcon
                      (Loc.t "Actualizar estado")
                      theme.Text.Secondary.Color
                      true
                      (fun () -> dispatch (ExecuteLocalAction LocalGitStatus)) ]
                (StudioUi.body
                    theme
                    "changes.body"
                    [ StudioUi.actions
                          [ StudioUi.action theme (Loc.t "Ver diff contra HEAD") true (fun () ->
                                dispatch (ExecuteLocalAction LocalGitDiff)) ]
                      if state.ChangedFiles.IsEmpty then
                          StudioUi.note theme (Loc.t "Sin cambios detectados. Actualizá para leer el estado de Git.")
                      else
                          for file in state.ChangedFiles do
                              StudioUi.row theme file (fun () ->
                                  dispatch (NavigateTo(file.Substring(3).Trim('"'), 1, 1)))
                      StudioUi.note theme (Loc.t "Solo lectura: Studio no hace commit, push ni descarta cambios.") ])
        | PackagesPanel ->
            StudioUi.panel
                theme
                (Loc.t "Paquetes NuGet")
                []
                (StudioUi.body
                    theme
                    "packages.body"
                    [ StudioUi.field
                          theme
                          (Loc.t "Paquete")
                          (StudioUi.input
                              theme
                              state.PackageQuery
                              (Loc.t "Nombre o búsqueda")
                              [ key "packages.query"; height 28f ]
                              (fun value -> dispatch (PackageQueryChanged value)))
                      StudioUi.field
                          theme
                          (Loc.t "Versión")
                          (StudioUi.input
                              theme
                              state.PackageVersion
                              (Loc.t "Exacta, por ejemplo 8.0.1")
                              [ key "packages.version"; height 28f ]
                              (fun value -> dispatch (PackageVersionChanged value)))
                      StudioUi.actions
                          [ StudioUi.action theme (Loc.t "Buscar") true (fun () ->
                                dispatch (ExecuteLocalAction LocalPackagesSearch))
                            StudioUi.action theme (Loc.t "Instalar") true (fun () ->
                                dispatch (ExecuteLocalAction(LocalPackageChange "add")))
                            StudioUi.action theme (Loc.t "Actualizar") true (fun () ->
                                dispatch (ExecuteLocalAction(LocalPackageChange "update")))
                            StudioUi.action theme (Loc.t "Quitar") true (fun () ->
                                dispatch (ExecuteLocalAction(LocalPackageChange "remove"))) ]
                      StudioUi.row theme (Loc.t "Ver dependencias y versiones") (fun () ->
                          dispatch (ExecuteLocalAction LocalPackagesList))
                      StudioUi.note
                          theme
                          (sprintf
                              (Loc.fmt
                                  "Proyecto %s. Cambiar paquetes pide confirmación y puede ejecutar código de terceros.")
                              state.Project.Name) ])
        | SettingsPanel -> settingsPanel state dispatch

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
                        theme.Text.Primary.Color
                    else
                        theme.Text.Muted.Color

                { button
                      ""
                      [ width theme.Metrics.RailWidth
                        height theme.Metrics.RailWidth
                        padding 0f
                        background { Color = Color.Transparent }
                        border
                            { Width = 0f
                              Color = Color.Transparent }
                        accessibleName label
                        tooltip (hint label message)
                        onClick (fun () -> dispatch message) ] with
                    Text = None
                    Children =
                        [ hstack
                              [ widthFill; heightFill; align Align.Center ]
                              [ vstack
                                    [ width 2f
                                      heightFill
                                      shrink 0f
                                      background
                                          { Color =
                                              if active then
                                                  theme.Text.Primary.Color
                                              else
                                                  Color.Transparent } ]
                                    []
                                hstack
                                    [ grow 1f; heightFill; align Align.Center; justify Justify.Center ]
                                    [ StudioIcon.create icon iconColor [ width 18f; height 18f; shrink 0f ] ] ] ] }

            vstack
                [ width theme.Metrics.RailWidth
                  shrink 0f
                  heightFill
                  background { Color = theme.Chrome.Canvas }
                  border
                      { Width = theme.BorderWidth
                        Color = theme.Chrome.Border }
                  paddingVertical 4f ]
                [ item
                      FilesIcon
                      (Loc.t "Proyecto")
                      (state.StudioPanel = ExplorerPanel)
                      (SelectStudioPanel ExplorerPanel)
                  item
                      SearchIcon
                      (Loc.t "Buscar")
                      (state.BottomVisible && state.BottomPanelTab = SearchTab)
                      (SwitchBottomPanel SearchTab)
                  item ChangesIcon (Loc.t "Cambios") (state.StudioPanel = ChangesPanel) (SelectStudioPanel ChangesPanel)
                  item
                      PackagesIcon
                      (Loc.t "NuGet")
                      (state.StudioPanel = PackagesPanel)
                      (SelectStudioPanel PackagesPanel)
                  item AssistantIcon (Loc.t "Agente") (state.StudioPanel = TasksPanel) (SelectStudioPanel TasksPanel)
                  item
                      SettingsIcon
                      (Loc.t "Ajustes")
                      (state.StudioPanel = SettingsPanel)
                      (SelectStudioPanel SettingsPanel) ]

        let dock name direction side size first second =
            Splitter.docked
                theme
                direction
                side
                size
                [ key ("studio." + name)
                  grow 1f
                  heightFill
                  widthFill
                  onValueChanged (fun value -> dispatch (ResizeStudioPanel(name, value))) ]
                first
                second

        let leftPanel =
            if state.StudioPanel = TasksPanel then
                TaskPanel.sessions state dispatch
            else
                toolsPanel state dispatch

        let withLeftPanel content =
            dock "sidebar" Horizontal DockFirst state.SidebarWidth leftPanel content

        let previewCenter =
            vstack
                [ grow 1f; heightFill; overflow Overflow.Hidden ]
                [ documentTabs state dispatch
                  breadcrumb state dispatch
                  codeEditorView state dispatch ]

        let previewWorkspace = withLeftPanel previewCenter

        let previewSlots =
            Map.ofList
                [ "menubar", menuBar state dispatch
                  "toolbar", toolBar state dispatch
                  "rail", rail
                  "workspace", previewWorkspace
                  "status", statusBar state dispatch ]

        let center =
            vstack
                [ grow 1f; heightFill; overflow Overflow.Hidden ]
                [ documentTabs state dispatch
                  breadcrumb state dispatch
                  if state.BottomVisible then
                      dock
                          "bottom"
                          Vertical
                          DockSecond
                          state.BottomHeight
                          (mainWorkspace state dispatch previewSlots)
                          (bottomPanel state dispatch)
                  else
                      mainWorkspace state dispatch previewSlots ]

        let designing = state.Mode = DesignerView || state.Mode = SplitView

        let rightTab = if designing then state.RightPanelTab else AgentTab

        let rightPanel =
            let tab label value =
                StudioUi.tab theme label (rightTab = value) (fun () -> dispatch (SelectRightPanelTab value))

            let content =
                match rightTab with
                | AgentTab -> TaskPanel.chat state dispatch
                | InspectorTab -> rightSidebar state dispatch

            if designing then
                vstack
                    [ widthFill; heightFill; gap 0f ]
                    [ StudioUi.tabs theme [] [ tab (Loc.t "Agente") AgentTab; tab (Loc.t "Inspector") InspectorTab ]
                      vstack [ widthFill; grow 1f; minHeight 0f ] [ content ] ]
            else
                content

        let workspace =
            if state.AgentVisible || designing then
                dock "right" Horizontal DockSecond state.RightPanelWidth center rightPanel
            else
                center

        match state.ExternalChanges, state.PendingQuit, state.PaletteQuery, state.PendingLocalRequest with
        | (_ :: _), _, _, _ ->
            Dialog.create
                theme
                (Loc.t "Archivos modificados fuera de Studio")
                true
                []
                (fun () -> dispatch KeepExternalBuffers)
                (vstack
                    [ gap 10f; padding 8f ]
                    [ text (String.concat "\n" state.ExternalChanges) [ textStyle (toTextStyle theme.Text.Primary) ]
                      text
                          (Loc.t
                              "Recargar reemplaza los buffers indicados, incluyendo cambios sin guardar. Conservar no sobrescribe el disco.")
                          [ textStyle (toTextStyle theme.Text.Secondary) ]
                      modalButton theme (Loc.t "Conservar buffers") (fun () -> dispatch KeepExternalBuffers)
                      modalButton theme (Loc.t "Recargar desde disco (descartar buffers)") (fun () ->
                          dispatch ReloadExternalBuffers) ])
        | [], true, _, _ ->
            Dialog.create
                theme
                (Loc.t "Cerrar Studio")
                true
                []
                (fun () -> dispatch CancelQuit)
                (vstack
                    [ gap 10f; padding 8f ]
                    [ text
                          (Loc.t
                              "Hay cambios sin guardar o un proceso activo. Salir descarta los cambios sin guardar y detiene el proceso.")
                          [ textStyle (toTextStyle theme.Text.Primary) ]
                      modalButton theme (Loc.t "Guardar todo y volver") (fun () ->
                          dispatch CancelQuit
                          dispatch SaveProject)
                      modalButton theme (Loc.t "Salir sin guardar / detener") (fun () -> dispatch ConfirmQuit)
                      modalButton theme (Loc.t "Cancelar") (fun () -> dispatch CancelQuit) ])
        | [], false, Some query, _ -> palette state query dispatch
        | [], false, _, Some request ->
            Dialog.create
                theme
                (Loc.t "Confirmar cambio NuGet")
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
                          (Loc.t "Puede modificar .fsproj y Directory.Packages.props y ejecutar código de terceros.")
                          [ textStyle (toTextStyle theme.Text.Secondary) ]
                      modalButton theme (Loc.t "Confirmar") (fun () -> dispatch ConfirmLocalRequest)
                      modalButton theme (Loc.t "Cancelar") (fun () -> dispatch CancelLocalRequest) ])
        | [], false, None, None when state.TaskPending.IsSome ->
            let title, message, confirm =
                match state.TaskPending with
                | Some PendingApplyTask ->
                    (Loc.t "Aplicar tarea a main"),
                    (Loc.t
                        "Se aplicará el diff revisado al workspace principal. No se hace commit ni push. Si main cambió, la operación se rechaza."),
                    (Loc.t "Aplicar a main")
                | Some PendingDiscardTask ->
                    (Loc.t "Descartar tarea"),
                    (Loc.t "Se elimina el worktree de la tarea. La rama se conserva para auditoría. No se toca main."),
                    (Loc.t "Descartar worktree")
                | Some PendingRevertTask ->
                    (Loc.t "Deshacer aplicación"),
                    (Loc.t
                        "Se aplicará el diff inverso en main. Si main cambió desde la aplicación, la operación se rechaza. El worktree se conserva."),
                    (Loc.t "Deshacer en main")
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
                      modalButton theme (Loc.t "Cancelar") (fun () -> dispatch CancelTaskAction) ])
        | [], false, None, None ->
            match state.PendingMode with
            | Some mode -> modePromptView theme mode state.Project.ProjectFilePath.IsSome dispatch
            | None ->

                match state.PendingClose, state.ProjectDialog, state.FilePrompt with
                | Some pending, _, _ -> pendingCloseView theme pending dispatch
                | _, Some dialog, _ -> projectDialogView theme dialog dispatch
                | _, _, Some prompt -> filePromptView theme prompt dispatch
                | None, None, None ->
                    let workspaceContent = withLeftPanel workspace

                    let slots =
                        Map.ofList
                            [ "menubar", menuBar state dispatch
                              "toolbar", toolBar state dispatch
                              "rail", rail
                              "workspace", workspaceContent
                              "status", statusBar state dispatch ]

                    let fallback =
                        vstack
                            [ grow 1f; heightFill; widthFill; gap 0f; padding 0f ]
                            [ toolBar state dispatch
                              hstack [ grow 1f; heightFill; overflow Overflow.Hidden ] [ rail; workspaceContent ]
                              statusBar state dispatch ]

                    shell state dispatch slots fallback

    let view state dispatch =
        Loc.set state.Language
        let element = render state dispatch

        match state.UiFocusRequest with
        | Some request -> element |> requestFocus request.Key request.Revision
        | None -> element
