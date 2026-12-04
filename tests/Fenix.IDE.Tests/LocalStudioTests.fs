module Fenix.IDE.Tests.LocalStudioTests

open System
open System.IO
open Expecto
open Fenix.IDE
open Fenix.Controls
open Fenix.Controls.Editor
open Fenix.Designer
open System.Threading

let private fixture action =
    let root =
        Path.Combine(Path.GetTempPath(), "fenix-studio-" + Guid.NewGuid().ToString("N"))

    Directory.CreateDirectory root |> ignore

    try
        action root
    finally
        Directory.Delete(root, true)

let private ok result =
    match result with
    | Ok value -> value
    | Result.Error message -> failtestf "%A" message

let tests =
    testList
        "Local Studio"
        [ testCase "real controller flow edits saves designs builds and runs a temporary project"
          <| fun () ->
              fixture (fun root ->
                  let opened = ProjectSystem.createProjectAt root (Some "DailyFixture") |> ok
                  let initial, _ = Ide.init ()
                  let mutable current = initial
                  let gate = obj ()
                  use completed = new ManualResetEventSlim(false)

                  let rec dispatch message =
                      lock gate (fun () ->
                          let next, commands = Ide.update message current
                          current <- next

                          for command in commands do
                              command dispatch

                          match message with
                          | ProcessCompleted _ -> completed.Set()
                          | _ -> ())

                  dispatch (ProjectDialogCompleted(Ok opened))
                  let editor = current.Documents.["Program.fs"]

                  let text =
                      (CodeEditorState.text editor).Replace("Hello from Fenix", "Edited from Studio")

                  dispatch (
                      EditorChanged(
                          "Program.fs",
                          { CodeEditorState.ofUnsavedText text with
                              SavedText = editor.SavedText }
                      )
                  )

                  dispatch SaveDocument
                  Expect.equal (File.ReadAllText(Path.Combine(root, "Program.fs"))) text "Real disk save"
                  dispatch AddDesignerDocument
                  dispatch (AddControl ControlKind.Button)
                  dispatch SaveProject

                  Expect.equal
                      (File.ReadAllText(Path.Combine(root, "Program.fs")))
                      text
                      "Design save preserves human logic"

                  Expect.isFalse
                      (current.Project.Files |> List.exists (fun file -> file.IsDirty))
                      "All workspace buffers saved"

                  dispatch BuildProject
                  Expect.isTrue (completed.Wait(TimeSpan.FromSeconds 60.0)) "Build completes"
                  Expect.equal current.Process.Status (ProcessFinished 0) "Real generated project compiles"
                  completed.Reset()
                  dispatch RunProject
                  Expect.isTrue (completed.Wait(TimeSpan.FromSeconds 30.0)) "Run completes"
                  Expect.equal current.Process.Status (ProcessFinished 0) "Real process exits successfully"

                  Expect.isTrue
                      (current.OutputMessages
                       |> List.exists (fun line -> line.Text.Contains "Edited from Studio"))
                      "Streamed real application output")
          testCase "desktop template creates executable native sources and refuses nonempty directories"
          <| fun () ->
              fixture (fun root ->
                  let opened = DesktopWorkspace.create root (Some "DesktopFixture") |> ok

                  Expect.equal
                      opened.Snapshot.DesignDocument
                      (Some "MainForm.fenix.json")
                      "Designer is part of the project"

                  Expect.stringContains
                      (File.ReadAllText(Path.Combine(root, "Program.fs")))
                      "|> App.create \"DesktopFixture\""
                      "Real native entrypoint titled after the project, not a console stub"

                  Expect.equal opened.Snapshot.Files.Head "MainFormView.Generated.fs" "F# dependency order"
                  Expect.isError (DesktopWorkspace.create root (Some "Again")) "Never overwrite existing code")
          testCase "desktop template consumes Fenix packages when a local feed exists"
          <| fun () ->
              fixture (fun root ->
                  let feed = Path.Combine(root, "feed")
                  let app = Path.Combine(root, "app")
                  Directory.CreateDirectory feed |> ignore
                  File.WriteAllText(Path.Combine(feed, "Fenix.Desktop.0.1.0-dev.1.nupkg"), "")
                  let previous = Environment.GetEnvironmentVariable "FENIX_FEED"
                  Environment.SetEnvironmentVariable("FENIX_FEED", feed)

                  try
                      let opened = DesktopWorkspace.create app (Some "PackagedApp") |> ok
                      let fsproj = File.ReadAllText opened.Snapshot.ProjectFilePath

                      Expect.stringContains
                          fsproj
                          "<PackageReference Include=\"Fenix.Desktop\""
                          "References the package"

                      Expect.isFalse (fsproj.Contains "ProjectReference") "No coupling to the toolkit checkout"

                      Expect.stringContains
                          (File.ReadAllText(Path.Combine(app, "nuget.config")))
                          feed
                          "nuget.config points at the local feed"
                  finally
                      Environment.SetEnvironmentVariable("FENIX_FEED", previous))
          testCase "package projects refresh after a newer pack"
          <| fun () ->
              fixture (fun root ->
                  let feed = Path.Combine(root, "feed")
                  let app = Path.Combine(root, "app")
                  Directory.CreateDirectory feed |> ignore
                  Directory.CreateDirectory(Path.Combine(app, "obj")) |> ignore
                  let project = Path.Combine(app, "App.fsproj")
                  File.WriteAllText(project, "<PackageReference Include=\"Fenix.Desktop\" />")
                  let assets = Path.Combine(app, "obj", "project.assets.json")
                  File.WriteAllText(assets, "{}")
                  let package = Path.Combine(feed, "Fenix.Desktop.0.1.0-dev.2.nupkg")
                  File.WriteAllText(package, "")
                  File.SetLastWriteTimeUtc(assets, DateTime.UtcNow.AddMinutes -5.0)
                  File.SetLastWriteTimeUtc(package, DateTime.UtcNow)

                  Expect.isTrue
                      (ProjectSystem.FenixPackages.needsRefreshFrom (Some feed) project)
                      "newer pack forces a refresh"

                  File.SetLastWriteTimeUtc(assets, DateTime.UtcNow.AddMinutes 1.0)

                  Expect.isFalse
                      (ProjectSystem.FenixPackages.needsRefreshFrom (Some feed) project)
                      "restored after the pack"

                  File.WriteAllText(project, "<Project />")
                  File.SetLastWriteTimeUtc(assets, DateTime.UtcNow.AddMinutes -5.0)

                  Expect.isFalse
                      (ProjectSystem.FenixPackages.needsRefreshFrom (Some feed) project)
                      "projects without Fenix packages are left alone")
          testCase "adding a design preserves human code and refuses collisions"
          <| fun () ->
              fixture (fun root ->
                  let opened = ProjectSystem.createProjectAt root (Some "DesignFixture") |> ok
                  let original = File.ReadAllText(Path.Combine(root, "Program.fs"))

                  let project =
                      { ProjectSystem.createProject root "DesignFixture" with
                          ProjectFilePath = Some opened.Snapshot.ProjectFilePath }

                  let added = DesignerWorkspace.add project |> ok

                  Expect.equal
                      (File.ReadAllText(Path.Combine(root, "Program.fs")))
                      original
                      "Human source is unchanged"

                  Expect.equal
                      added.Snapshot.DesignDocument
                      (Some "MainForm.fenix.json")
                      "Same project owns the design"

                  Expect.equal
                      added.Snapshot.Files.Head
                      "MainFormView.Generated.fs"
                      "Generated dependency precedes human entrypoint"

                  Expect.isError (DesignerWorkspace.add project) "No overwrite of an existing design")
          testCase "Expecto runner detects inherited Fenix test packages"
          <| fun () ->
              fixture (fun root ->
                  File.WriteAllText(
                      Path.Combine(root, "Directory.Build.props"),
                      "<Project><ItemGroup><PackageReference Include=\"Expecto\" /></ItemGroup></Project>"
                  )

                  let directory = Path.Combine(root, "Tests")
                  Directory.CreateDirectory directory |> ignore
                  let project = Path.Combine(directory, "Tests.fsproj")
                  File.WriteAllText(project, "<Project />")

                  Expect.equal
                      (LocalTools.testRequest project |> ok).Arguments.Head
                      "run"
                      "Inherited runner uses Expecto")
          testCase "Expecto runner never uses dotnet test and unknown runners fail closed"
          <| fun () ->
              fixture (fun root ->
                  let project = Path.Combine(root, "Test.fsproj")

                  File.WriteAllText(
                      project,
                      "<Project><ItemGroup><PackageReference Include=\"Expecto\" /></ItemGroup></Project>"
                  )

                  let request = LocalTools.testRequest project |> ok

                  Expect.equal
                      request.Arguments
                      [ "run"; "--project"; project; "--"; "--summary" ]
                      "Expecto console entrypoint"

                  File.WriteAllText(project, "<Project />")
                  Expect.isError (LocalTools.testRequest project) "No success without a runner")
          testCase "zero and missing test summaries cannot be successful"
          <| fun () ->
              let request = LocalTools.request "dotnet" [ "--summary" ] "."

              let result text =
                  { ExitCode = 0
                    Cancelled = false
                    Error = None
                    DroppedLines = 0
                    Output = [ { Stream = StandardOutput; Text = text } ] }

              Expect.isSome (LocalTools.verifyTestResult request (result "0 tests run")).Error "Zero is not success"

              Expect.isSome
                  (LocalTools.verifyTestResult request (result "hello")).Error
                  "Missing evidence is not success"

              Expect.isNone (LocalTools.verifyTestResult request (result "12 tests run")).Error "Positive count"
          testCase "save all preflights every file before writing and rejects aliases"
          <| fun () ->
              fixture (fun root ->
                  let project = ProjectSystem.createProject root "Batch"
                  ProjectSystem.saveFile "First.fs" "first" project |> ok
                  ProjectSystem.saveFile "Second.fs" "external" project |> ok

                  let writes =
                      [ { Path = "First.fs"
                          ExpectedText = Some "first"
                          Text = "changed" }
                        { Path = "Second.fs"
                          ExpectedText = Some "old"
                          Text = "overwrite" } ]

                  Expect.isError (BufferProtection.saveBatch writes project) "Any conflict blocks the batch"

                  Expect.equal
                      (File.ReadAllText(Path.Combine(root, "First.fs")))
                      "first"
                      "No partial save on preflight conflict"

                  let aliases =
                      [ { Path = "First.fs"
                          ExpectedText = Some "first"
                          Text = "a" }
                        { Path = "./First.fs"
                          ExpectedText = Some "first"
                          Text = "b" } ]

                  Expect.isError
                      (BufferProtection.saveBatch aliases project)
                      "Canonical aliases cannot overwrite each other")
          testCase "workspace metadata cannot escape through a symlink"
          <| fun () ->
              if not (OperatingSystem.IsWindows()) then
                  fixture (fun root ->
                      let project = Path.Combine(root, "project")
                      let outside = Path.Combine(root, "outside")
                      Directory.CreateDirectory project |> ignore
                      Directory.CreateDirectory outside |> ignore
                      Directory.CreateSymbolicLink(Path.Combine(project, ".fenix"), outside) |> ignore

                      Expect.isError
                          (ProjectSystem.Workspace.save project ProjectSystem.Workspace.empty)
                          "Workspace stays inside project"

                      Expect.isError (StudioLayout.save project StudioLayout.defaults) "Layout stays inside project"
                      Expect.isEmpty (Directory.GetFiles outside) "No writes outside the project")
          testCase "save and close works for a plain F# project"
          <| fun () ->
              fixture (fun root ->
                  let opened = ProjectSystem.createProjectAt root (Some "CloseFixture") |> ok
                  let initial, _ = Ide.init ()
                  let mutable current = initial

                  let rec dispatch message =
                      let next, commands = Ide.update message current
                      current <- next

                      for command in commands do
                          command dispatch

                  dispatch (ProjectDialogCompleted(Ok opened))
                  let editor = current.Documents.["Program.fs"]
                  dispatch (EditorChanged("Program.fs", CodeEditor.handleTextInput " " editor))
                  dispatch (CloseFile "Program.fs")
                  Expect.isSome current.PendingClose "Dirty close opens confirmation"
                  dispatch PendingCloseSave
                  Expect.isNone current.PendingClose "Successful save resolves the confirmation"
                  Expect.isFalse (current.Documents.ContainsKey "Program.fs") "Saved buffer closes")
          testCase "opening a project keeps its saved theme"
          <| fun () ->
              fixture (fun root ->
                  let opened = ProjectSystem.createProjectAt root (Some "ThemeFixture") |> ok

                  StudioLayout.save
                      root
                      { StudioLayout.defaults with
                          ThemeRecipe = "Graphite"
                          ThemeAccent = "#4FD1C5" }
                  |> ok

                  let initial, _ = Ide.init ()
                  let mutable current = initial

                  let rec dispatch message =
                      let next, commands = Ide.update message current
                      current <- next

                      for command in commands do
                          command dispatch

                  dispatch (ProjectDialogCompleted(Ok opened))
                  Expect.equal current.Theme.Name "Graphite" "The saved recipe is applied"
                  Expect.equal (StudioLayout.load root).ThemeRecipe "Graphite" "The saved recipe is not overwritten")
          testCase "buffer save refuses external edits and deletion"
          <| fun () ->
              fixture (fun root ->
                  let project = ProjectSystem.createProject root "Fixture"
                  ProjectSystem.saveFile "Program.fs" "base" project |> ok
                  File.WriteAllText(Path.Combine(root, "Program.fs"), "external")

                  Expect.isError
                      (BufferProtection.save "Program.fs" (Some "base") "editor" project)
                      "External change protected"

                  Expect.equal (File.ReadAllText(Path.Combine(root, "Program.fs"))) "external" "No overwrite"
                  File.Delete(Path.Combine(root, "Program.fs"))

                  Expect.isError
                      (BufferProtection.save "Program.fs" (Some "base") "editor" project)
                      "External deletion protected"

                  BufferProtection.save "New.fs" None "new" project |> ok)
          testCase "external changes prompt keeps buffers until explicit reload"
          <| fun () ->
              fixture (fun root ->
                  let opened = ProjectSystem.createProjectAt root (Some "ExternalFixture") |> ok
                  let initial, _ = Ide.init ()
                  let mutable current = initial

                  let rec dispatch message =
                      let next, commands = Ide.update message current
                      current <- next

                      for command in commands do
                          command dispatch

                  dispatch (ProjectDialogCompleted(Ok opened))
                  let original = CodeEditorState.text current.Documents.["Program.fs"]
                  File.WriteAllText(Path.Combine(root, "Program.fs"), "module External")
                  dispatch CheckExternalChanges
                  Expect.equal current.ExternalChanges [ "Program.fs" ] "External edit is detected"
                  dispatch KeepExternalBuffers

                  Expect.equal
                      (CodeEditorState.text current.Documents.["Program.fs"])
                      original
                      "Keep is non-destructive"

                  dispatch SaveDocument

                  Expect.equal
                      (File.ReadAllText(Path.Combine(root, "Program.fs")))
                      "module External"
                      "Conflict cannot overwrite disk"

                  dispatch CheckExternalChanges
                  dispatch ReloadExternalBuffers

                  Expect.equal
                      (CodeEditorState.text current.Documents.["Program.fs"])
                      "module External"
                      "Explicit reload accepts disk")
          testCase "quit requires explicit confirmation before closing the host"
          <| fun () ->
              let initial, _ = Ide.init ()
              let mutable closed = false
              IdeRuntime.setCloseWindow (fun () -> closed <- true)

              try
                  let pending, commands = Ide.update RequestQuit initial
                  Expect.isTrue pending.PendingQuit "Dialog is visible"
                  Expect.isEmpty commands "Request does not close the host"
                  let cancelled, _ = Ide.update CancelQuit pending
                  Expect.isFalse cancelled.PendingQuit "Cancel keeps the workspace"
                  let _, commands = Ide.update ConfirmQuit pending

                  for command in commands do
                      command ignore

                  Expect.isTrue closed "Only confirmation closes"
              finally
                  IdeRuntime.setCloseWindow ignore
          testCase "layout roundtrip and corrupt fallback"
          <| fun () ->
              fixture (fun root ->
                  let layout =
                      { StudioLayout.defaults with
                          SidebarWidth = 300f
                          BottomVisible = false
                          ThemeRecipe = "Paper"
                          ThemeAccent = "#16A34A"
                          ThemeDensity = "Compact" }

                  StudioLayout.save root layout |> ok
                  Expect.equal (StudioLayout.load root) layout "Restores layout"
                  File.WriteAllText(Path.Combine(root, ".fenix", "studio.json"), "broken")
                  Expect.equal (StudioLayout.load root) StudioLayout.defaults "Corrupt settings recover")
          testCase "legacy theme variants migrate to recipes"
          <| fun () ->
              fixture (fun root ->
                  let file = Path.Combine(root, ".fenix", "studio.json")
                  StudioLayout.save root StudioLayout.defaults |> ok
                  let saved = File.ReadAllText file

                  let write (key: string) (value: string) =
                      let node = System.Text.Json.Nodes.JsonNode.Parse(saved).AsObject()
                      node.Remove "ThemeRecipe" |> ignore
                      node[key] <- System.Text.Json.Nodes.JsonValue.Create value
                      File.WriteAllText(file, node.ToJsonString())

                  write "ThemeVariant" "Light"
                  Expect.equal (StudioLayout.load root).ThemeRecipe "Paper" "Light becomes Paper"
                  write "ThemeVariant" "Dark"
                  Expect.equal (StudioLayout.load root).ThemeRecipe "Ember" "Dark becomes Ember"
                  write "ThemeRecipe" "graphite"
                  Expect.equal (StudioLayout.load root).ThemeRecipe "Graphite" "Recipe names are normalized")
          testCase "diagnostic parser preserves file range and message"
          <| fun () ->
              let diagnostic =
                  FSharpCompiler.parseOutputLine
                      "/tmp/my project/Program.fs(12,7): error FS0001: type mismatch [App.fsproj]"
                  |> Option.get

              Expect.equal
                  (diagnostic.FileName, diagnostic.Line, diagnostic.Column)
                  ("/tmp/my project/Program.fs", 12, 7)
                  "Navigable location"

              Expect.equal diagnostic.Severity SeverityError "Severity"
          testCase "workspace search returns real navigable positions"
          <| fun () ->
              let matches = WorkspaceSearch.find "hello" [ "Program.fs", "Hello hello\nhello" ]

              Expect.equal
                  (matches |> List.map (fun item -> item.Line, item.Column))
                  [ 1, 1; 1, 7; 2, 1 ]
                  "All case-insensitive matches"
          testCase "package request is exact argv and approval is mandatory"
          <| fun () ->
              let request =
                  LocalTools.packageRequest "/tmp/Test.fsproj" "add" "Expecto" "11.1.0" |> ok

              Expect.equal
                  request.Arguments
                  [ "add"; "/tmp/Test.fsproj"; "package"; "Expecto"; "--version"; "11.1.0" ]
                  "No shell expansion"

              Expect.isError (LocalTools.packageRequest "/tmp/Test.fsproj" "add" "x; rm" "1") "Reject injection"

              Expect.isError
                  (Commands.Registry.execute
                      "packages.change"
                      "{\"project\":\"missing.fsproj\",\"action\":\"remove\",\"package\":\"Expecto\",\"approved\":false}")
                  "Never execute without approval"
          testCase "icon family has bounded nonempty vector geometry"
          <| fun () ->
              for icon in [ FilesIcon; SearchIcon; ChangesIcon; PackagesIcon; SettingsIcon ] do
                  let segments = StudioIcon.segments icon
                  Expect.isNonEmpty segments "Icon geometry exists"

                  for x1, y1, x2, y2 in segments do
                      Expect.isTrue ([ x1; y1; x2; y2 ] |> List.forall (fun n -> n >= 0f && n <= 24f)) "Same 24px grid"
          testCase "review-opened resource buffers participate in dirty protection"
          <| fun () ->
              let initial, _ = Ide.init ()
              let opened, _ = Ide.update (DocumentLoaded("App.fsproj", Ok "<Project />")) initial
              let editor = opened.Documents.["App.fsproj"]
              let changed = CodeEditor.handleTextInput " " editor
              let edited, _ = Ide.update (EditorChanged("App.fsproj", changed)) opened

              Expect.isTrue
                  (edited.Project.Files
                   |> List.exists (fun file -> file.RelativePath = "App.fsproj" && file.IsDirty))
                  "Non-Compile resources cannot lose dirty protection"

              let closing, commands = Ide.update (CloseFile "App.fsproj") edited
              Expect.isSome closing.PendingClose "Closing requires confirmation"
              Expect.isEmpty commands "No discard or IO without confirmation"
          testCase "dirty build and project switch are blocked without dropping buffers"
          <| fun () ->
              let initial, _ = Ide.init ()
              let blocked, commands = Ide.update BuildProject initial
              Expect.isEmpty commands "No process against stale disk"
              Expect.isFalse (ProcessState.isActive blocked.Process) "No fake build"
              let switched, commands = Ide.update (OpenProjectPath "/missing") initial
              Expect.isEmpty commands "No IO before saving"
              Expect.equal switched.Documents.Count initial.Documents.Count "Buffers retained"
          testCase "search shortcuts expose the query input and stale formatter results are ignored"
          <| fun () ->
              let initial, _ = Ide.init ()
              let search, _ = Ide.update (SwitchBottomPanel SearchTab) initial
              Expect.isTrue search.SearchState.IsOpen "Ctrl F can edit the search query"
              let workspace, _ = Ide.update SearchWorkspace initial
              Expect.isTrue workspace.SearchState.IsOpen "Project search can edit the query"

              let stale, _ =
                  Ide.update (DocumentFormatted("different-project", "MainForm.fs", "old", Ok "formatted")) initial

              Expect.equal stale.Documents initial.Documents "No edit can cross workspace boundaries"
          testCase "global designer undo does not double undo editor"
          <| fun () ->
              let initial, _ = Ide.init ()
              let next, commands = Ide.update (DesignerHistoryKey false) initial
              Expect.equal next.Documents initial.Documents "Editor handles its own undo exactly once"
              Expect.isEmpty commands "No duplicate effects" ]
