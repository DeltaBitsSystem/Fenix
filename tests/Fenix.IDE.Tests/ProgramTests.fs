module Fenix.IDE.Tests.ProgramTests

open System
open System.IO
open System.Diagnostics
open System.Xml.Linq
open Expecto
open Fenix.Core
open Fenix.IDE
open Fenix.Controls
open Fenix.Platform
open Fenix.Designer
open Fenix.Dsl
open Fenix.Render
open Fenix.Layout

let private rawState () = Ide.init () |> fst

let private temporaryPath prefix =
    let basePath =
        if Directory.Exists "/tmp/opencode" then
            "/tmp/opencode"
        else
            Path.GetTempPath()

    Path.Combine(basePath, prefix + System.Guid.NewGuid().ToString("N"))

let private state () =
    let initial = rawState ()
    let content = initial.Documents.["MainForm.fs"] |> CodeEditorState.text
    Ide.update (InitialDocumentLoaded("MainForm.fs", Ok content)) initial |> fst

let private noModifiers =
    { Ctrl = false
      Shift = false
      Alt = false
      Meta = false }

let tests =
    testList
        "Fenix IDE documents"
        [ testCase "designer gestures reject a divergent document base"
          <| fun () ->
              let initial = state ()
              let oldRoot = initial.Designer.RootNode

              let changed, _ =
                  Ide.update (ApplyDesignerOperations [ SetProperty(oldRoot.Id, "Padding", "24") ]) initial

              let rejected, effects =
                  Ide.update (ApplyDesignerGesture(oldRoot, [ SetProperty(oldRoot.Id, "Padding", "8") ])) changed

              Expect.equal
                  rejected.Designer.RootNode
                  changed.Designer.RootNode
                  "A stale gesture cannot overwrite newer edits"

              Expect.isEmpty effects "No stale IO is scheduled"
              let undone, _ = Ide.update UndoDesigner rejected
              Expect.equal undone.Designer.RootNode oldRoot "Rejection adds no undo entry"
          testCase "menu bar exposes only implemented actions"
          <| fun () ->
              let initial = state ()

              let rec findMenuBar (element: Element) =
                  if element.Kind = ElementKind.MenuBar then
                      Some element
                  else
                      element.Children |> List.tryPick findMenuBar

              let menu =
                  IdeView.view initial ignore
                  |> findMenuBar
                  |> Option.defaultWith (fun () -> failtest "The menu bar is missing")

              let items =
                  menu.Children |> List.filter (fun element -> element.Kind = ElementKind.Button)

              Expect.isTrue (not items.IsEmpty) "The menu bar must expose its actions"

              for item in items do
                  Expect.isSome
                      item.OnClick
                      (sprintf "Menu item '%s' must have an action" (item.Text |> Option.defaultValue "?"))

              let fileMenu =
                  menu.Children |> List.tryFind (fun element -> element.Text = Some "Archivo")

              Expect.isSome fileMenu "The File menu must be present"
              Expect.isSome fileMenu.Value.OnClick "The File menu must open the File actions"

              for implemented in
                  [ "Editar"
                    "Ver"
                    "Navegar"
                    "Código"
                    "Proyecto"
                    "Compilar"
                    "Agente"
                    "Ayuda" ] do
                  Expect.isTrue
                      (menu.Children |> List.exists (fun element -> element.Text = Some implemented))
                      (sprintf "Menu item '%s' opens real actions" implemented)

              let mutable dispatched = None

              let menu =
                  IdeView.view initial (fun message -> dispatched <- Some message)
                  |> findMenuBar
                  |> Option.defaultWith (fun () -> failtest "The menu bar is missing")

              let dispatchableFileMenu =
                  menu.Children |> List.find (fun element -> element.Text = Some "Archivo")

              dispatchableFileMenu.OnClick.Value()
              Expect.equal dispatched (Some ToggleFileMenu) "The File menu must toggle the File actions"

              let executeButton =
                  menu.Children |> List.find (fun element -> element.Text = Some "Agente")

              executeButton.OnClick.Value()

              Expect.equal
                  dispatched
                  (Some(ToggleMenu AgentMenu))
                  "The Agent menu opens its own menu instead of the full palette"

              let updated, _ = Ide.update BuildProject initial
              Expect.isFalse (ProcessState.isActive updated.Process) "Dirty buffers block build until explicitly saved"
          testCase "menus toggle, switch and close without opening the palette"
          <| fun () ->
              let initial = state ()
              let fileOpen, _ = Ide.update ToggleFileMenu initial
              Expect.equal fileOpen.OpenMenu (Some FileMenu) "The File menu opens"

              let editOpen, _ = Ide.update (ToggleMenu EditMenu) fileOpen
              Expect.equal editOpen.OpenMenu (Some EditMenu) "Opening another menu switches the popup"

              let closed, _ = Ide.update CloseMenu editOpen
              Expect.isNone closed.OpenMenu "CloseMenu dismisses the popup"

              let reopened, _ = Ide.update ToggleFileMenu fileOpen
              Expect.isNone reopened.OpenMenu "Toggling the active menu closes it"
          testCase "an open menu renders an anchored popup with real actions"
          <| fun () ->
              let initial = state ()
              let opened, _ = Ide.update ToggleFileMenu initial
              let mutable messages = []

              let root = IdeView.view opened (fun message -> messages <- messages @ [ message ])

              let rec findByKey key (element: Element) =
                  if element.Key = Some key then
                      Some element
                  else
                      element.Children |> List.tryPick (findByKey key)

              let popup =
                  findByKey "studio.menu.Archivo" root
                  |> Option.defaultWith (fun () -> failtest "The File popup is missing")

              let action =
                  popup.Children
                  |> List.find (fun element -> element.Text = Some "Nuevo proyecto")

              Expect.equal popup.Kind ElementKind.Box "The popup is a compact box"

              action.OnClick.Value()

              Expect.equal
                  messages
                  [ CloseMenu; ShowProjectDialog CreateProject ]
                  "A menu action closes the popup before it runs"

              messages <- []

              let commandsOpen, _ = Ide.update (ToggleMenu AgentMenu) initial

              let commandsRoot =
                  IdeView.view commandsOpen (fun message -> messages <- messages @ [ message ])

              let commandsPopup =
                  findByKey "studio.menu.Agente" commandsRoot
                  |> Option.defaultWith (fun () -> failtest "The Agent popup is missing")

              let paletteAction =
                  commandsPopup.Children
                  |> List.find (fun element -> element.Text = Some "Paleta de comandos")

              paletteAction.OnClick.Value()

              Expect.equal messages [ CloseMenu; OpenCommandPalette ] "The Agent menu exposes the real command palette"
          testCase "theme settings switch the resolved theme and persist"
          <| fun () ->
              let initial = state ()

              let settings: ThemeSettings =
                  { Recipe = "Paper"
                    Accent = Color.rgb 22uy 120uy 60uy
                    Density = Compact }

              let updated, commands = Ide.update (SetThemeSettings settings) initial
              Expect.equal updated.Theme.Name "Paper" "Paper recipe is applied"
              Expect.equal updated.Theme.Variant Light "Paper is light"
              Expect.equal updated.Theme.Density Compact "Compact density is applied"
              Expect.equal updated.Theme.Accent.Primary settings.Accent "Accent is applied"
              Expect.isNonEmpty commands "Saving the studio layout is scheduled"

              let loaded, _ =
                  Ide.update
                      (StudioLayoutLoaded
                          { StudioLayout.defaults with
                              ThemeRecipe = "Graphite"
                              ThemeAccent = "#16A34A"
                              ThemeDensity = "Compact" })
                      initial

              Expect.equal loaded.ThemeSettings.Recipe "Graphite" "Layout restores the recipe"
              Expect.equal loaded.ThemeSettings.Density Compact "Layout restores the density"
              Expect.equal loaded.ThemeSettings.Accent (Color.rgb 22uy 163uy 74uy) "Layout restores the accent"
          testCase "settings panel offers every stock recipe"
          <| fun () ->
              let initial =
                  { state () with
                      StudioPanel = SettingsPanel }

              let mutable dispatched = None

              let root = IdeView.view initial (fun message -> dispatched <- Some message)

              let rec buttons (element: Element) =
                  (if element.Kind = ElementKind.Button then
                       [ element ]
                   else
                       [])
                  @ (element.Children |> List.collect buttons)

              let labels = buttons root |> List.choose (fun element -> element.Text) |> Set.ofList

              for expected in [ "Ember"; "Paper"; "Graphite"; "Compacta"; "Cómoda" ] do
                  Expect.contains labels expected (sprintf "Theme control '%s' is present" expected)

              let paperButton =
                  buttons root |> List.find (fun element -> element.Text = Some "Paper")

              paperButton.OnClick.Value()

              match dispatched with
              | Some(SetThemeSettings settings) ->
                  Expect.equal settings.Recipe "Paper" "The Paper control selects the Paper recipe"
                  Expect.equal settings.Accent ThemeRecipe.paper.Accent "Choosing a recipe adopts its accent"
              | _ -> failtest "The Paper control dispatches SetThemeSettings"
          testCase "clicking the design mode button dispatches SwitchMode"
          <| fun () ->
              let initial = state ()
              let mutable dispatched = None

              let root = IdeView.view initial (fun message -> dispatched <- Some message)

              let measure (text: string) (style: TextStyle) =
                  { Width = float32 text.Length * style.Size * 0.6f
                    Height = style.Size
                    Baseline = style.Size * 0.8f }

              let layout =
                  ToLayout.toLayoutNode measure root
                  |> LayoutCompute.compute { Width = 1440f; Height = 900f }

              let rec containsText text (element: Element) =
                  element.Text = Some text || element.Children |> List.exists (containsText text)

              let rec findButton text (element: Element) =
                  if element.Kind = ElementKind.Button && containsText text element then
                      Some element
                  else
                      element.Children |> List.tryPick (findButton text)

              let rec findRect predicate (element: Element) (layout: LayoutResult) =
                  if predicate element then
                      Some layout.Rect
                  else
                      List.zip element.Children (Array.toList layout.Children)
                      |> List.tryPick (fun (child, childLayout) -> findRect predicate child childLayout)

              let button =
                  findButton "Diseño" root
                  |> Option.defaultWith (fun () -> failtest "The design mode button is missing")

              let rect =
                  findRect (fun element -> obj.ReferenceEquals(element, button)) root layout
                  |> Option.defaultWith (fun () -> failtest "The design mode button has no layout")

              let target =
                  HitTest.findTarget
                      root
                      layout
                      { X = rect.X + rect.Width / 2f
                        Y = rect.Y + rect.Height / 2f }

              match target |> Option.bind (fun element -> element.OnClick) with
              | Some handler -> handler ()
              | None -> failtest "The design mode button is not hittable"

              Expect.equal dispatched (Some(SwitchMode DesignerView)) "Clicking Diseño switches the mode"

              let switched, _ = Ide.update (SwitchMode DesignerView) initial
              Expect.equal switched.Mode DesignerView "The project with a design document enters DesignerView"
          testCase "the running Studio shell is driven by its own design document"
          <| fun () ->
              match StudioDesign.load () with
              | Result.Error message -> failtest message
              | Result.Ok design ->
                  Expect.equal (DesignerDocument.validate design) (Ok()) "The Studio design is valid"

                  let rec slotNames (node: DesignerNode) =
                      let own =
                          if (ControlKind.name node.Kind).StartsWith "Custom(slot:" then
                              Map.tryFind "Slot" node.Properties |> Option.toList
                          else
                              []

                      own @ (node.Children |> List.collect slotNames)

                  Expect.equal
                      (slotNames design |> Set.ofList)
                      (Set.ofList [ "menubar"; "toolbar"; "rail"; "workspace"; "status" ])
                      "The document and IdeView agree on every slot name"

              match ProjectSystem.openProject StudioDesign.projectPath with
              | Result.Error message -> failtest message
              | Result.Ok opened ->
                  let mutable current = state ()

                  let rec dispatch message =
                      let next, commands = Ide.update message current
                      current <- next
                      commands |> List.iter (fun command -> command dispatch)

                  dispatch (ProjectDialogCompleted(Result.Ok opened))

                  Expect.equal
                      current.DesignDocumentPath
                      "Studio.fenix.json"
                      "Opening the Studio project finds its design document"

                  Expect.isNone current.DesignerLoadError "The Studio design loads without errors"

                  let changed, _ =
                      Ide.update (ApplyDesignerOperations [ SetProperty("studio", "BgColor", "#123456") ]) current

                  let rec findByKey key (element: Element) =
                      if element.Key = Some key then
                          Some element
                      else
                          element.Children |> List.tryPick (findByKey key)

                  let shell =
                      IdeView.view changed ignore
                      |> findByKey "studio"
                      |> Option.defaultWith (fun () -> failtest "The Studio design root is missing from the shell")

                  Expect.equal
                      shell.Background.Value.Color
                      (Color.rgb 18uy 52uy 86uy)
                      "Editing the Studio design changes the running shell"
          testCase "Enter in the task composer starts an agent task"
          <| fun () ->
              let initial = state ()

              let state =
                  { initial with
                      StudioPanel = TasksPanel
                      TaskDraft =
                          { initial.TaskDraft with
                              Objective = "Mejorar el rail" } }

              let messages = ResizeArray<IdeMsg>()

              let root = IdeView.view state (fun message -> messages.Add message)

              let rec findByKey key (element: Element) =
                  if element.Key = Some key then
                      Some element
                  else
                      element.Children |> List.tryPick (findByKey key)

              let input =
                  findByKey "task.quick" root
                  |> Option.defaultWith (fun () -> failtest "The task composer is missing")

              match input.OnKeyDown with
              | Some handler ->
                  handler
                      Key.Enter
                      { Ctrl = false
                        Shift = false
                        Alt = false
                        Meta = false }
              | None -> failtest "The task composer does not handle keys"

              Expect.equal
                  (List.ofSeq messages)
                  [ TaskDraftAutoStartChanged true; CreateTask ]
                  "Enter marks the task to auto-start and creates it"
          testCase "live task patches open and refresh the modified file"
          <| fun () ->
              let root = temporaryPath "fenix-live-task-"
              Directory.CreateDirectory root |> ignore

              try
                  let file = Path.Combine(root, "Main.fs")
                  File.WriteAllText(file, "let value = 1\n")

                  let initial = state ()

                  let task: StudioTask =
                      { Id = Guid.NewGuid()
                        Title = "Live"
                        Objective = "Change value"
                        Acceptance = "Build"
                        Model = "deepseek-chat"
                        Mode = LiveTask
                        Status = TaskStatus.Running
                        Workspace = root
                        RepositoryRoot = root
                        ProjectRelative = "Main.fs"
                        TaskRoot = root
                        Branch = ""
                        BaseRef = ""
                        Candidate =
                          { Project = file
                            Arguments = []
                            Running = false
                            LastExitCode = None
                            Evidence = [] }
                        CreatedAt = DateTimeOffset.Now
                        UpdatedAt = DateTimeOffset.Now
                        Transcript = ""
                        Activity = []
                        Messages = []
                        Patches = []
                        Validations = []
                        Evidence = []
                        Rounds = 0
                        InputTokens = 0
                        OutputTokens = 0
                        DurationMs = 0L
                        Error = None }

                  let state =
                      { initial with
                          Project =
                              { initial.Project with
                                  RootPath = root
                                  ProjectFilePath = Some(Path.Combine(root, "App.fsproj"))
                                  Files =
                                      [ { RelativePath = "Main.fs"
                                          Kind = FSharp
                                          IsOpen = true
                                          IsDirty = false } ] }
                          Documents = Map.empty
                          Tasks = [ task ]
                          SelectedTaskId = Some task.Id }

                  File.WriteAllText(file, "let value = 2\n")

                  let patch: TaskPatch =
                      { Id = Guid.NewGuid()
                        Path = "Main.fs"
                        Original = Some "let value = 1\n"
                        Content = "let value = 2\n"
                        Reason = "change"
                        Applied = true }

                  let next, commands =
                      Ide.update (TaskEventReceived(task.Id, TaskPatchReady patch)) state

                  let mutable current = next

                  for command in commands do
                      command (fun message -> current <- Ide.update message current |> fst)

                  let text =
                      current.Documents |> Map.tryFind "Main.fs" |> Option.map CodeEditorState.text

                  Expect.equal text (Some "let value = 2\n") "The live patch refreshes the editor buffer"
                  Expect.equal current.ActiveDocumentId (Some "Main.fs") "The modified file becomes active"
              finally
                  Directory.Delete(root, true)
          testCase "run button stays clickable with dirty buffers"
          <| fun () ->
              let initial = state ()
              let mutable dispatched = None

              let root = IdeView.view initial (fun message -> dispatched <- Some message)

              let rec containsText text (element: Element) =
                  element.Text = Some text || element.Children |> List.exists (containsText text)

              let rec findButton text (element: Element) =
                  if element.Kind = ElementKind.Button && containsText text element then
                      Some element
                  else
                      element.Children |> List.tryPick (findButton text)

              let runButton =
                  findButton "Ejecutar" root
                  |> Option.defaultWith (fun () -> failtest "The Run button is missing")

              match runButton.OnClick with
              | Some handler -> handler ()
              | None -> failtest "The Run button is disabled"

              Expect.equal dispatched (Some RunProject) "Run dispatches even when a buffer is dirty"
          testCase "designer mode without a design document asks before creating one"
          <| fun () ->
              let initial = state ()

              let withoutDesign =
                  { initial with
                      Project =
                          { initial.Project with
                              ProjectFilePath = Some "/tmp/FenixDemoApp.fsproj"
                              Files = initial.Project.Files |> List.filter (fun file -> file.Kind <> Designer) } }

              let pending, _ = Ide.update (SwitchMode DesignerView) withoutDesign
              Expect.equal pending.PendingMode (Some DesignerView) "The mode request opens the prompt"

              let mutable dispatched = None

              let root = IdeView.view pending (fun message -> dispatched <- Some message)

              let rec containsText text (element: Element) =
                  element.Text = Some text || element.Children |> List.exists (containsText text)

              let rec findButton text (element: Element) =
                  if element.Kind = ElementKind.Button && containsText text element then
                      Some element
                  else
                      element.Children |> List.tryPick (findButton text)

              let createButton =
                  findButton "Crear documento de diseño" root
                  |> Option.defaultWith (fun () -> failtest "The create button is missing")

              createButton.OnClick.Value()

              Expect.equal dispatched (Some CreateDesignerDocument) "The prompt can create the design document"

              let cancelButton =
                  findButton "Cancelar" root
                  |> Option.defaultWith (fun () -> failtest "The cancel button is missing")

              cancelButton.OnClick.Value()
              Expect.equal dispatched (Some CancelPendingMode) "The prompt can be dismissed"
          testCase "a runtime design saves without a static generated view"
          <| fun () ->
              let rootPath = temporaryPath "fenix-slot-save-"
              Directory.CreateDirectory rootPath |> ignore

              try
                  let baseState = rawState ()

                  let initial =
                      { baseState with
                          Project =
                              { baseState.Project with
                                  RootPath = rootPath
                                  ProjectFilePath = Some(Path.Combine(rootPath, "Demo.fsproj"))
                                  Files =
                                      [ { RelativePath = "MainForm.fs"
                                          Kind = FSharp
                                          IsOpen = false
                                          IsDirty = false }
                                        { RelativePath = "MainForm.fenix.json"
                                          Kind = Designer
                                          IsOpen = false
                                          IsDirty = false } ] }
                          Documents = Map.empty
                          ActiveDocumentId = None }

                  let designed, _ =
                      Ide.update
                          (ApplyDesignerOperations
                              [ InsertNode(
                                    "root",
                                    0,
                                    DesignerNode.createDefault "workspace" "Workspace" (ElementKind.Custom "slot")
                                ) ])
                          initial

                  let saving, commands = Ide.update SaveProject designed
                  let mutable completed = saving

                  commands
                  |> List.iter (fun command ->
                      command (fun message -> completed <- Ide.update message completed |> fst))

                  Expect.equal
                      completed.StatusMessage
                      "Proyecto y diseño guardados."
                      "A design with slots saves without static export"

                  Expect.isTrue
                      (File.Exists(Path.Combine(rootPath, "MainForm.fenix.json")))
                      "The design document is written"

                  Expect.isFalse
                      (File.Exists(Path.Combine(rootPath, "MainFormView.Generated.fs")))
                      "A runtime-only design does not produce a static view"
              finally
                  try
                      Directory.Delete(rootPath, true)
                  with _ ->
                      ()
          testCase "editing a document marks its project file dirty"
          <| fun () ->
              let initial = state ()
              let changed = CodeEditorState.ofUnsavedText "let changed = true"
              let updated, _ = Ide.update (EditorChanged("MainForm.fs", changed)) initial

              let file =
                  updated.Project.Files |> List.find (fun f -> f.RelativePath = "MainForm.fs")

              Expect.isTrue file.IsDirty "The edited document should be dirty"

              Expect.equal
                  updated.StatusMessage
                  "Cambios sin guardar en MainForm.fs"
                  "The status should explain the unsaved change"
          testCase "closing the active document clears the active selection"
          <| fun () ->
              let initial = state ()
              let updated, _ = Ide.update (CloseFile "MainForm.fs") initial

              Expect.equal
                  updated.ActiveDocumentId
                  (Some "MainFormView.Generated.fs")
                  "The remaining document becomes active"

              Expect.equal
                  updated.Project.ActiveFile
                  updated.ActiveDocumentId
                  "Project and workspace selection stay synchronized"

              Expect.isFalse
                  (updated.Documents.ContainsKey "MainForm.fs")
                  "The selected document buffer should be closed"
          testCase "closing a dirty document keeps it open and gives feedback"
          <| fun () ->
              let initial = state ()

              let changed, _ =
                  Ide.update (EditorChanged("MainForm.fs", CodeEditorState.ofUnsavedText "let unsaved = true")) initial

              let updated, _ = Ide.update (CloseFile "MainForm.fs") changed

              Expect.equal updated.ActiveDocumentId (Some "MainForm.fs") "A dirty document should remain active"

              Expect.equal
                  updated.StatusMessage
                  "Guardá MainForm.fs antes de cerrarlo."
                  "The status should prevent data loss"
          testCase "save completion clears dirty state"
          <| fun () ->
              let initial = state ()

              let changed, _ =
                  Ide.update (EditorChanged("MainForm.fs", CodeEditorState.ofUnsavedText "let saved = true")) initial

              let saved, _ =
                  Ide.update (SaveCompleted("MainForm.fs", "let saved = true", Ok())) changed

              let file =
                  saved.Project.Files |> List.find (fun f -> f.RelativePath = "MainForm.fs")

              Expect.isFalse file.IsDirty "A successfully saved document should be clean"
              Expect.equal saved.StatusMessage "MainForm.fs guardado." "The status should confirm the save"
          testCase "save command writes the active document"
          <| fun () ->
              let baseState = state ()

              let rootPath = temporaryPath "fenix-ide-tests-"

              let initial =
                  { baseState with
                      Project =
                          { baseState.Project with
                              RootPath = rootPath } }

              let changed, _ =
                  Ide.update (EditorChanged("MainForm.fs", CodeEditorState.ofUnsavedText "let saved = true")) initial

              let saving, commands = Ide.update SaveProject changed
              let mutable message = None

              Expect.hasLength commands 1 "Saving should produce one command"
              commands.Head(fun msg -> message <- Some msg)

              match message with
              | Some(WorkspaceSaved(documents, savedDesign, Result.Ok())) ->
                  let savedPath = Path.Combine(rootPath, "MainForm.fs")
                  Expect.isTrue (File.Exists savedPath) "The save command should create the file"
                  Expect.equal (File.ReadAllText savedPath) "let saved = true" "The file should contain the editor text"

                  let saved, _ =
                      Ide.update (WorkspaceSaved(documents, savedDesign, Result.Ok())) saving

                  let file =
                      saved.Project.Files |> List.find (fun f -> f.RelativePath = "MainForm.fs")

                  Expect.isFalse file.IsDirty "The completion message should mark the file clean"

                  Expect.isTrue
                      (File.Exists(Path.Combine(rootPath, "MainForm.fenix.json")))
                      "The design must be persisted"

                  Expect.isTrue
                      (File.Exists(Path.Combine(rootPath, "MainFormView.Generated.fs")))
                      "The generated view must be persisted separately"
              | _ -> failtest "Saving should dispatch a successful completion message"

              if Directory.Exists rootPath then
                  Directory.Delete(rootPath, true)

          testCase "initial generated document cannot close before first save"
          <| fun () ->
              let initial = rawState ()
              let closed, _ = Ide.update (CloseFile "MainForm.fs") initial

              Expect.isTrue (closed.Documents.ContainsKey "MainForm.fs") "Unsaved generated content must remain open"
              Expect.stringContains closed.Project.RootPath "Fenix" "The project should use dedicated storage"

          testCase "document identity preserves relative paths with equal names"
          <| fun () ->
              let initial = state ()

              let project =
                  { initial.Project with
                      Files =
                          [ { RelativePath = "src/Main.fs"
                              Kind = FSharp
                              IsOpen = true
                              IsDirty = false }
                            { RelativePath = "tests/Main.fs"
                              Kind = FSharp
                              IsOpen = true
                              IsDirty = false } ] }

              let withDocuments =
                  { initial with
                      Project = project
                      Documents =
                          Map.ofList
                              [ "src/Main.fs", CodeEditorState.ofText "module Source"
                                "tests/Main.fs", CodeEditorState.ofText "module Tests" ]
                      ActiveDocumentId = Some "src/Main.fs" }

              let closed, _ = Ide.update (CloseFile "src/Main.fs") withDocuments

              Expect.isFalse (closed.Documents.ContainsKey "src/Main.fs") "The selected path should close"
              Expect.isTrue (closed.Documents.ContainsKey "tests/Main.fs") "The equal basename must remain open"

          testCase "failed load does not create an empty editor"
          <| fun () ->
              let initial = state ()

              let updated, _ =
                  Ide.update (DocumentLoaded("missing.fs", Result.Error "not found")) initial

              Expect.isFalse (updated.Documents.ContainsKey "missing.fs") "A failed load must not create a buffer"
              Expect.stringContains updated.StatusMessage "No se pudo abrir" "The load failure should be visible"

          testCase "Ctrl+F opens and reveals search"
          <| fun () ->
              let initial = state ()
              let modifiers = { noModifiers with Ctrl = true }
              let updated, _ = Ide.update (EditorKeyDown(KeyF, modifiers)) initial

              Expect.isTrue updated.SearchState.IsOpen "Search should be open"
              Expect.equal updated.BottomPanelTab SearchTab "Search should be visible"

          testCase "search navigates and replaces in the active document"
          <| fun () ->
              let initial = state ()

              let searchable =
                  { initial with
                      Documents =
                          initial.Documents
                          |> Map.add "MainForm.fs" (CodeEditorState.ofText "one two one") }

              let found, _ = Ide.update (SearchQueryChanged "one") searchable
              let navigated, _ = Ide.update (NavigateSearch 1) found
              let withReplacement, _ = Ide.update (SearchReplacementChanged "X") navigated
              let replaced, _ = Ide.update ReplaceSearchMatch withReplacement

              Expect.hasLength found.SearchState.Matches 2 "Both matches should be found"
              Expect.equal navigated.CursorCol 9 "Navigation should select the second match"

              Expect.equal
                  (replaced.Documents.["MainForm.fs"] |> CodeEditorState.text)
                  "one two X"
                  "Replace should edit the active match"

          testCase "late save completion preserves newer dirty edits"
          <| fun () ->
              let initial = state ()

              let firstEdit, _ =
                  Ide.update (EditorChanged("MainForm.fs", CodeEditorState.ofUnsavedText "first")) initial

              let laterEdit, _ =
                  Ide.update (EditorChanged("MainForm.fs", CodeEditorState.ofUnsavedText "second")) firstEdit

              let completed, _ =
                  Ide.update (SaveCompleted("MainForm.fs", "first", Ok())) laterEdit

              let file =
                  completed.Project.Files
                  |> List.find (fun item -> item.RelativePath = "MainForm.fs")

              Expect.isTrue file.IsDirty "Newer edits must remain dirty"

          testCase "project files cannot escape the project root"
          <| fun () ->
              let initial = state ()
              let result = ProjectSystem.saveFile "../outside.fs" "content" initial.Project

              Expect.isError result "Path traversal should be rejected"

          testCase "keyboard edits participate in document dirty tracking"
          <| fun () ->
              let initial = state ()
              let edited, _ = Ide.update (EditorKeyDown(Delete, noModifiers)) initial

              Expect.isTrue
                  (edited.Project.Files
                   |> List.find (fun file -> file.RelativePath = "MainForm.fs"))
                      .IsDirty
                  "Keyboard edits must not bypass unsaved-change protection"

          testCase "loading generated artifacts preserves the document derived preview"
          <| fun () ->
              let initial = rawState ()
              let expected = CodeEditorState.text initial.Documents.["MainFormView.Generated.fs"]

              let loaded, _ =
                  Ide.update (InitialDocumentLoaded("MainFormView.Generated.fs", Ok "stale generated code")) initial

              Expect.equal
                  (CodeEditorState.text loaded.Documents.["MainFormView.Generated.fs"])
                  expected
                  "Generated code is always derived from the design"

              Expect.isTrue
                  (loaded.Project.Files
                   |> List.find (fun file -> file.RelativePath = "MainFormView.Generated.fs"))
                      .IsDirty
                  "Outdated artifacts need regeneration on save"

          testCase "designer edits never overwrite application logic"
          <| fun () ->
              let initial, _ =
                  Ide.update
                      (EditorChanged("MainForm.fs", CodeEditorState.ofUnsavedText "let userLogic = 42"))
                      (state ())

              let updated, _ =
                  Ide.update (ApplyDesignerOperations [ SetProperty("btn_1", "Text", "Changed") ]) initial

              Expect.equal
                  (CodeEditorState.text updated.Documents.["MainForm.fs"])
                  "let userLogic = 42"
                  "User code must survive every designer edit"

              Expect.stringContains
                  (CodeEditorState.text updated.Documents.["MainFormView.Generated.fs"])
                  "Changed"
                  "The generated view should follow the design"

              let exported, _ = Ide.update ExportFSharpCode updated

              Expect.equal
                  (CodeEditorState.text exported.Documents.["MainForm.fs"])
                  "let userLogic = 42"
                  "Explicit export must also preserve user code"

          testCase "generated views reject manual edits and replacements"
          <| fun () ->
              let initial, _ = Ide.update ExportFSharpCode (state ())
              let original = CodeEditorState.text initial.Documents.["MainFormView.Generated.fs"]

              let edited, _ =
                  Ide.update
                      (EditorChanged("MainFormView.Generated.fs", CodeEditorState.ofUnsavedText "manual"))
                      initial

              Expect.equal
                  (CodeEditorState.text edited.Documents.["MainFormView.Generated.fs"])
                  original
                  "Generated code is designer-owned"

              let searched, _ = Ide.update (SearchQueryChanged "MainFormView") initial
              let replacement, _ = Ide.update (SearchReplacementChanged "Other") searched
              let replaced, _ = Ide.update ReplaceAllSearchMatches replacement

              Expect.equal
                  (CodeEditorState.text replaced.Documents.["MainFormView.Generated.fs"])
                  original
                  "Search must not bypass ownership"

          testCase "adding a control while a leaf is selected uses the root container"
          <| fun () ->
              let updated, _ = Ide.update (AddControl ElementKind.TextInput) (state ())
              Expect.equal updated.Designer.RootNode.Children.Length 3 "A leaf may not receive children"

              Expect.isTrue
                  (updated.Designer.RootNode.Children
                   |> List.exists (fun node -> node.Kind = ElementKind.TextInput))
                  "The control must be reachable"

          testCase "designer undo redo and invalid edits use shared document operations"
          <| fun () ->
              let initial = state ()

              let rejected, _ =
                  Ide.update (ApplyDesignerOperations [ SetProperty("btn_1", "Width", "NaN") ]) initial

              Expect.equal
                  rejected.Designer.RootNode
                  initial.Designer.RootNode
                  "Rejected properties must not enter the model"

              let changed, _ =
                  Ide.update (ApplyDesignerOperations [ SetProperty("btn_1", "Text", "Changed") ]) initial

              let undone, _ = Ide.update UndoDesigner changed
              let redone, _ = Ide.update RedoDesigner undone
              Expect.equal undone.Designer.RootNode initial.Designer.RootNode "Undo restores the document"
              Expect.equal redone.Designer.RootNode changed.Designer.RootNode "Redo restores the edit"

          testCase "project metadata propagates write failures and escapes XML"
          <| fun () ->
              let initial = state ()

              let badProject =
                  { initial.Project with
                      Name = "../escape" }

              Expect.isError (ProjectSystem.saveProject badProject) "Metadata failure must never be reported as success"

              let escaped =
                  { initial.Project with
                      ToolkitRootPath = None
                      Files =
                          [ { initial.Project.Files.Head with
                                RelativePath = "a&b.fs" } ] }

              let xml = ProjectSystem.generateFsproj escaped |> XDocument.Parse

              Expect.equal
                  (xml.Descendants(XName.Get "Compile")
                   |> Seq.head
                   |> fun node -> node.Attribute(XName.Get "Include").Value)
                  "a&b.fs"
                  "XML must preserve literal file paths"

          testCase "a corrupt existing design blocks saving instead of being overwritten"
          <| fun () ->
              let initial = rawState ()
              let failed, _ = Ide.update (DesignerLoaded(Ok(Some "{broken"))) initial
              let saving, commands = Ide.update SaveProject failed
              Expect.isEmpty commands "Invalid existing data must never be overwritten with the demo design"
              Expect.isSome saving.DesignerLoadError "The failure must remain observable"
              let missing, _ = Ide.update (DesignerLoaded(Ok None)) initial
              Expect.isNone missing.DesignerLoadError "A missing document is a new project, not corruption"

          testCase "late workspace save preserves newer design edits"
          <| fun () ->
              let initial = rawState ()

              let later, _ =
                  Ide.update (ApplyDesignerOperations [ SetProperty("btn_1", "Text", "Later") ]) initial

              let completed, _ =
                  Ide.update (WorkspaceSaved(Map.empty, initial.Designer.RootNode, Ok())) later

              Expect.equal
                  completed.Designer.RootNode
                  later.Designer.RootNode
                  "Completing a save must not reset newer edits"

              Expect.isTrue
                  (completed.Project.Files |> List.find (fun file -> file.Kind = Designer))
                      .IsDirty
                  "The newer design remains dirty"

          testCase "headless CLI applies transactions and returns machine readable errors"
          <| fun () ->
              let rootPath = temporaryPath "fenix-cli-"
              Directory.CreateDirectory rootPath |> ignore

              try
                  let designPath = Path.Combine(rootPath, "Design.fenix.json")
                  let operationsPath = Path.Combine(rootPath, "Operations.json")
                  let outputPath = Path.Combine(rootPath, "View.fs")

                  let original =
                      match DesignerSerializer.serialize DesignerState.initial.RootNode with
                      | Ok json -> json
                      | Result.Error error -> failtest error

                  File.WriteAllText(designPath, original)
                  File.WriteAllText(operationsPath, """[{"op":"set","id":"btn_1","key":"Text","value":"CLI edit"}]""")
                  use output = new StringWriter()

                  Expect.equal
                      (DesignCli.run [| "--design"; "apply"; designPath; operationsPath |] output)
                      0
                      "Valid commands must succeed without opening a window"

                  use response = System.Text.Json.JsonDocument.Parse(output.ToString())
                  Expect.isTrue (response.RootElement.GetProperty("ok").GetBoolean()) "CLI output must be JSON"

                  Expect.stringContains
                      (File.ReadAllText designPath)
                      "CLI edit"
                      "The CLI must use the shared document operations"

                  let saved = File.ReadAllText designPath

                  File.WriteAllText(
                      operationsPath,
                      """[{"op":"rename","id":"btn_1","name":"Changed"},{"op":"remove","id":"root"}]"""
                  )

                  output.GetStringBuilder().Clear() |> ignore

                  Expect.equal
                      (DesignCli.run [| "--design"; "apply"; designPath; operationsPath |] output)
                      1
                      "Invalid transactions must fail"

                  Expect.equal
                      (File.ReadAllText designPath)
                      saved
                      "A rejected transaction must not write partial changes"

                  use failure = System.Text.Json.JsonDocument.Parse(output.ToString())

                  Expect.isFalse
                      (failure.RootElement.GetProperty("ok").GetBoolean())
                      "Errors must also be machine readable"

                  Expect.isOk
                      (DesignCli.execute [| "--design"; "export"; designPath; outputPath |])
                      "Headless export must generate a view"

                  Expect.isError
                      (DesignCli.execute [| "--design"; "export"; designPath; outputPath |])
                      "Export must not overwrite an existing source file"
              finally
                  Directory.Delete(rootPath, true)

          testCase "saving reopening and compiling every supported generated control succeeds"
          <| fun () ->
              let temporaryRoot = temporaryPath "fenix-export-"

              Directory.CreateDirectory temporaryRoot |> ignore

              try
                  let initial = rawState ()

                  let initial =
                      { initial with
                          Project =
                              { initial.Project with
                                  RootPath = temporaryRoot } }

                  let supported =
                      [ ElementKind.Text
                        ElementKind.Button
                        ElementKind.TextInput
                        ElementKind.Checkbox
                        ElementKind.RadioButton
                        ElementKind.Slider
                        ElementKind.ComboBox
                        ElementKind.ScrollContainer ]

                  let operations =
                      supported
                      |> List.mapi (fun index kind ->
                          let node =
                              DesignerNode.createDefault (sprintf "node_%d\"\\" index) "nombre con espacios" kind

                          let node =
                              if kind = ElementKind.Text then
                                  { node with
                                      Properties =
                                          node.Properties
                                          |> Map.add "Text" "Comillas \" y barra \\ y salto\n"
                                          |> Map.add "FontSize" "15.5" }
                              else
                                  node

                          InsertNode("root", index, node))

                  let designed, _ = Ide.update (ApplyDesignerOperations operations) initial
                  let saving, commands = Ide.update SaveProject designed
                  let mutable completed = saving

                  commands
                  |> List.iter (fun command ->
                      command (fun message -> completed <- Ide.update message completed |> fst))

                  Expect.equal completed.StatusMessage "Proyecto y diseño guardados." "The entire workspace must save"
                  let json = File.ReadAllText(Path.Combine(temporaryRoot, "MainForm.fenix.json"))
                  let reopened, _ = Ide.update (DesignerLoaded(Ok(Some json))) initial

                  Expect.equal
                      reopened.Designer.RootNode
                      designed.Designer.RootNode
                      "Reopening must preserve the complete design"

                  Expect.isFalse
                      (completed.Project.Files
                       |> List.find (fun file -> file.RelativePath = "MainFormView.Generated.fs"))
                          .IsDirty
                      "A successful save must clean the generated view"

                  let startInfo =
                      ProcessStartInfo(
                          "dotnet",
                          UseShellExecute = false,
                          RedirectStandardOutput = true,
                          RedirectStandardError = true,
                          WorkingDirectory = temporaryRoot
                      )

                  for argument in [ "build"; "FenixDemoApp.fsproj"; "--nologo"; "-v:q" ] do
                      startInfo.ArgumentList.Add argument

                  use child = Process.Start startInfo
                  let stdout = child.StandardOutput.ReadToEndAsync()
                  let stderr = child.StandardError.ReadToEndAsync()

                  if not (child.WaitForExit 120000) then
                      child.Kill true
                      failtest "Generated project build timed out"

                  let output = stdout.GetAwaiter().GetResult() + stderr.GetAwaiter().GetResult()
                  Expect.equal child.ExitCode 0 ("Generated code must actually compile:\n" + output)
              finally
                  Directory.Delete(temporaryRoot, true)

          testCase "process state moves through build run stop finish and failure"
          <| fun () ->
              let root = temporaryPath "fenix-process-state-"

              let opened =
                  match ProjectSystem.createProjectAt root (Some "ProcessApp") with
                  | Ok value -> value
                  | Result.Error message -> failtest message

              try
                  let initial = state ()

                  let rooted =
                      { initial with
                          Project =
                              { initial.Project with
                                  RootPath = opened.Snapshot.RootPath
                                  ProjectFilePath = Some opened.Snapshot.ProjectFilePath
                                  Files = initial.Project.Files |> List.map (fun file -> { file with IsDirty = false }) } }

                  let building, commands = Ide.update BuildProject rooted
                  Expect.equal building.Process.Status ProcessBuilding "Build enters the building state"
                  Expect.equal building.Process.Operation (Some BuildOperation) "Build records its operation"
                  Expect.hasLength commands 1 "Build starts one process"
                  Expect.equal building.BottomPanelTab OutputTab "Output is revealed"

                  let busy, busyCommands = Ide.update RunProject building
                  Expect.isEmpty busyCommands "A run cannot start while building"
                  Expect.equal busy.Process.Status ProcessBuilding "The active process is preserved"

                  let stopping, stopCommands = Ide.update StopProject building
                  Expect.equal stopping.Process.Status ProcessStopping "Stop enters the stopping state"
                  Expect.hasLength stopCommands 1 "Stop cancels the active process"

                  let output, _ =
                      Ide.update
                          (ProcessOutputReceived(building.Process.RunId, "12:00:00", StandardOutput, "hello"))
                          building

                  let line = output.OutputMessages |> List.last
                  Expect.stringContains line.Text "stdout | hello" "Output keeps its stream marker"
                  Expect.equal output.BottomPanelTab OutputTab "Streaming reveals the output panel"

                  let stale, _ =
                      Ide.update
                          (ProcessOutputReceived(building.Process.RunId - 1, "12:00:00", StandardOutput, "stale"))
                          building

                  Expect.isEmpty stale.OutputMessages "Stale output is ignored"

                  let finished, _ =
                      Ide.update (ProcessCompleted(building.Process.RunId, "12:00:01", 2, false, None)) building

                  Expect.equal finished.Process.Status (ProcessFinished 2) "The exit code is recorded"
                  Expect.stringContains finished.StatusMessage "2" "The status bar reports the exit code"

                  let failed, _ =
                      Ide.update (ProcessCompleted(building.Process.RunId, "12:00:01", -1, false, Some "boom")) building

                  Expect.equal failed.Process.Status (ProcessFailed "boom") "Start failures are reported"
                  Expect.stringContains failed.StatusMessage "boom" "The failure is visible"

                  let stopped, _ =
                      Ide.update (ProcessCompleted(building.Process.RunId, "12:00:01", 137, true, None)) building

                  Expect.equal stopped.Process.Status ProcessStopped "Cancellation is reported as stopped"

                  let running, runCommands = Ide.update RunProject finished
                  Expect.equal running.Process.Status ProcessRunning "Run enters the running state"
                  Expect.hasLength runCommands 1 "Run starts one process"

                  let rebuilt, _ = Ide.update BuildProject finished
                  Expect.equal rebuilt.Process.Status ProcessBuilding "A finished process can be rebuilt"
                  Expect.isTrue (ProcessState.isActive rebuilt.Process) "A running process disables commands"
              finally
                  Directory.Delete(root, true)

          testCase "opening another project cancels and resets an active process"
          <| fun () ->
              let root = temporaryPath "fenix-process-switch-"

              let opened =
                  match ProjectSystem.createProjectAt root (Some "SwitchApp") with
                  | Ok value -> value
                  | Result.Error message -> failtest message

              try
                  let initial = state ()

                  let running =
                      { initial with
                          Process =
                              { RunId = 7
                                Status = ProcessRunning
                                Operation = Some RunOperation
                                ProjectFile = Some opened.Snapshot.ProjectFilePath
                                ProjectDirectory = Some opened.Snapshot.RootPath } }

                  let next, commands = Ide.update (ProjectDialogCompleted(Ok opened)) running

                  Expect.equal next.Process.Status ProcessIdle "A project switch resets the process state"
                  Expect.equal next.Process.RunId 8 "Stale process completions cannot reach the new project"
                  Expect.isTrue (not commands.IsEmpty) "The switch still loads the new project"
              finally
                  Directory.Delete(root, true)
          testCase "studio semantic tree is deterministic JSON naming the menu actions"
          <| fun () ->
              let first = StudioCapture.semanticsJson (state ())
              let second = StudioCapture.semanticsJson (state ())
              Expect.equal first second "Same state, same bytes"

              use document = System.Text.Json.JsonDocument.Parse first
              let root = document.RootElement
              Expect.equal (root.GetProperty("role").GetString()) "window" "Root role"

              let rec names (node: System.Text.Json.JsonElement) =
                  [ match node.TryGetProperty "name" with
                    | true, value -> yield value.GetString()
                    | _ -> ()
                    for child in node.GetProperty("children").EnumerateArray() do
                        yield! names child ]

              Expect.contains (names root) "Archivo" "The File menu is readable by an agent" ]
