module Fenix.IDE.Tests.ProjectSystemTests

open System
open System.IO
open System.Text.Json
open System.Text.Json.Nodes
open Expecto
open Fenix.Controls
open Fenix.IDE

let private temporaryRoot prefix =
    let basePath =
        if Directory.Exists "/tmp/opencode" then
            "/tmp/opencode"
        else
            Path.GetTempPath()

    let path = Path.Combine(basePath, prefix + Guid.NewGuid().ToString("N"))
    Directory.CreateDirectory path |> ignore
    path

let private expectOk result =
    match result with
    | Result.Ok value -> value
    | Result.Error message -> failtest message

let private runCli args =
    use stdout = new StringWriter()
    use stderr = new StringWriter()
    let exitCode = Commands.CommandCli.run args stdout stderr
    exitCode, stdout.ToString(), stderr.ToString()

let private payload (fields: (string * JsonNode) list) =
    let result = JsonObject()

    for name, value in fields do
        result.[name] <- value

    result.ToJsonString()

let private stringNode (value: string) : JsonNode = JsonValue.Create value

let private jsonNode (json: string) : JsonNode = JsonNode.Parse json

let private writeFsproj (root: string) (name: string) (compileItems: string list) =
    let items =
        compileItems
        |> List.map (sprintf "<Compile Include=\"%s\" />")
        |> String.concat ""

    let xml =
        sprintf
            "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net11.0</TargetFramework></PropertyGroup><ItemGroup>%s</ItemGroup></Project>"
            items

    File.WriteAllText(Path.Combine(root, name + ".fsproj"), xml)

let private createProject root name =
    ProjectSystem.createProjectAt root (Some name) |> expectOk

let tests =
    testList
        "Fenix IDE project system"
        [ testCase "create and open a project round-trips Program.fs and workspace.json"
          <| fun () ->
              let root = temporaryRoot "fenix-project-create-"

              try
                  let created = createProject root "SampleApp"
                  Expect.equal created.Snapshot.Name "SampleApp" "The project name comes from the project file"
                  Expect.equal created.Snapshot.Files [ "Program.fs" ] "A new project compiles Program.fs"
                  Expect.equal created.Workspace.ActiveFile (Some "Program.fs") "The entry file starts active"

                  Expect.isTrue (File.Exists(Path.Combine(root, "SampleApp.fsproj"))) "The project file is written"
                  Expect.isTrue (File.Exists(Path.Combine(root, "Program.fs"))) "The entry file is written"

                  Expect.isTrue
                      (File.Exists(Path.Combine(root, ".fenix", "workspace.json")))
                      "The workspace state is written"

                  let opened = ProjectSystem.openProject root |> expectOk

                  Expect.equal opened.Snapshot.RootPath root "The root is absolute and stable"

                  Expect.equal
                      opened.Snapshot.ProjectFilePath
                      (Path.Combine(root, "SampleApp.fsproj"))
                      "The project file is exposed"

                  Expect.equal opened.Snapshot.Files [ "Program.fs" ] "Open returns the parsed compile items"
                  Expect.equal opened.Workspace.OpenTabs [ "Program.fs" ] "Open restores the workspace tabs"
              finally
                  Directory.Delete(root, true)
          testCase "open lists fsproj compile items in declaration order"
          <| fun () ->
              let root = temporaryRoot "fenix-project-order-"

              try
                  writeFsproj root "Ordered" [ "src/Second.fs"; "First.fs"; "src/Third.fs" ]
                  File.Create(Path.Combine(root, "First.fs")).Dispose()
                  Directory.CreateDirectory(Path.Combine(root, "src")) |> ignore
                  File.Create(Path.Combine(root, "src", "Second.fs")).Dispose()
                  File.Create(Path.Combine(root, "src", "Third.fs")).Dispose()

                  let opened =
                      ProjectSystem.openProject (Path.Combine(root, "Ordered.fsproj")) |> expectOk

                  Expect.equal
                      opened.Snapshot.Files
                      [ "src/Second.fs"; "First.fs"; "src/Third.fs" ]
                      "Compile order is preserved exactly"
              finally
                  Directory.Delete(root, true)
          testCase "workspace state is versioned independent of buffers and falls back on corruption"
          <| fun () ->
              let root = temporaryRoot "fenix-workspace-state-"

              try
                  let created = createProject root "WorkspaceApp"

                  let workspace =
                      { Version = 1
                        OpenTabs = [ "Program.fs" ]
                        ActiveFile = Some "Program.fs" }

                  ProjectSystem.Workspace.save created.Snapshot.RootPath workspace |> expectOk
                  let path = ProjectSystem.workspacePath created.Snapshot.RootPath
                  let saved = File.ReadAllText path

                  Expect.stringContains saved "\"version\":1" "The workspace format is versioned"
                  Expect.stringContains saved "\"openTabs\"" "Open tabs are persisted"
                  Expect.stringContains saved "\"activeFile\"" "The active file is persisted"

                  File.WriteAllText(Path.Combine(created.Snapshot.RootPath, "Program.fs"), "let unsavedBuffer = 1")

                  let loaded = ProjectSystem.Workspace.load created.Snapshot.RootPath
                  Expect.equal loaded.OpenTabs [ "Program.fs" ] "Buffers do not change the stored workspace"
                  Expect.equal loaded.ActiveFile (Some "Program.fs") "The active file survives a buffer edit"

                  Expect.isFalse
                      ((File.ReadAllText path).Contains "unsavedBuffer")
                      "Workspace state never contains buffer text"

                  let rejected =
                      ProjectSystem.Workspace.save
                          created.Snapshot.RootPath
                          { workspace with
                              OpenTabs = [ "../outside.fs" ] }

                  Expect.isError rejected "Workspace paths outside the project are rejected"
                  Expect.equal (File.ReadAllText path) saved "A rejected workspace write is not partial"

                  File.WriteAllText(path, "{broken")

                  Expect.equal
                      (ProjectSystem.Workspace.load created.Snapshot.RootPath)
                      ProjectSystem.Workspace.empty
                      "Corrupt state falls back to defaults"
              finally
                  Directory.Delete(root, true)
          testCase "workspace state restores open tabs and active file in the IDE model"
          <| fun () ->
              let root = temporaryRoot "fenix-project-ui-open-"

              try
                  createProject root "UiApp" |> ignore

                  ProjectSystem.applyFileOperation root (FileOperation.CreateFile "Extra.fs")
                  |> expectOk
                  |> ignore

                  ProjectSystem.Workspace.save
                      root
                      { Version = 1
                        OpenTabs = [ "Extra.fs" ]
                        ActiveFile = Some "Extra.fs" }
                  |> expectOk

                  let opened = ProjectSystem.openProject root |> expectOk
                  let initial = Ide.init () |> fst
                  let next, commands = Ide.update (ProjectDialogCompleted(Ok opened)) initial

                  Expect.equal next.Project.Name "UiApp" "The opened project replaces the demo"
                  Expect.equal next.ActiveDocumentId (Some "Extra.fs") "The stored active file is selected"
                  Expect.equal next.RecentProjects [ root ] "Opening a project updates the recent list"
                  Expect.isNone next.ProjectDialog "A successful open closes the dialog"

                  let mutable completed = next

                  commands
                  |> List.iter (fun command ->
                      command (fun message -> completed <- Ide.update message completed |> fst))

                  Expect.isTrue (completed.Documents.ContainsKey "Extra.fs") "The active tab is loaded from disk"
                  Expect.isFalse (completed.Documents.ContainsKey "Program.fs") "Closed tabs stay unloaded"
              finally
                  Directory.Delete(root, true)
          testCase "file explorer operations create rename and delete compile items safely"
          <| fun () ->
              let root = temporaryRoot "fenix-file-ops-"

              try
                  createProject root "FilesApp" |> ignore

                  let created =
                      ProjectSystem.applyFileOperation root (FileOperation.CreateFile "src/Feature.fs")
                      |> expectOk

                  Expect.isTrue (File.Exists(Path.Combine(root, "src", "Feature.fs"))) "New files are written"
                  Expect.equal created.Files [ "Program.fs"; "src/Feature.fs" ] "New compile items append in order"

                  let renamed =
                      ProjectSystem.applyFileOperation
                          root
                          (FileOperation.RenameFile("src/Feature.fs", "src/Renamed.fs"))
                      |> expectOk

                  Expect.isFalse (File.Exists(Path.Combine(root, "src", "Feature.fs"))) "Rename removes the old path"
                  Expect.isTrue (File.Exists(Path.Combine(root, "src", "Renamed.fs"))) "Rename writes the new path"
                  Expect.equal renamed.Files [ "Program.fs"; "src/Renamed.fs" ] "The fsproj follows the rename"

                  let deleted =
                      ProjectSystem.applyFileOperation root (FileOperation.DeleteFile "src/Renamed.fs")
                      |> expectOk

                  Expect.isFalse (File.Exists(Path.Combine(root, "src", "Renamed.fs"))) "Delete removes the file"
                  Expect.equal deleted.Files [ "Program.fs" ] "The fsproj no longer lists the deleted file"

                  let reopened = ProjectSystem.openProject root |> expectOk
                  Expect.equal reopened.Snapshot.Files [ "Program.fs" ] "Reopening reads the updated fsproj"
              finally
                  Directory.Delete(root, true)
          testCase "path safety rejects traversal absolute paths internal state and symlink escapes"
          <| fun () ->
              let root = temporaryRoot "fenix-path-safety-"

              try
                  createProject root "SafeApp" |> ignore

                  for path in [ "../escape.fs"; Path.Combine(root, "absolute.fs"); ""; "." ] do
                      Expect.isError
                          (ProjectSystem.applyFileOperation root (FileOperation.CreateFile path))
                          (sprintf "Unsafe create must fail: %s" path)

                  Expect.isError
                      (ProjectSystem.applyFileOperation root (FileOperation.RenameFile("Program.fs", "../renamed.fs")))
                      "Unsafe rename targets are rejected"

                  Expect.isError
                      (ProjectSystem.applyFileOperation root (FileOperation.DeleteFile ".fenix/workspace.json"))
                      "Workspace internals cannot be deleted"

                  Expect.isTrue
                      (File.Exists(Path.Combine(root, "Program.fs")))
                      "Rejected operations leave the project intact"

                  let outside = temporaryRoot "fenix-path-outside-"

                  try
                      let link = Path.Combine(root, "link")

                      let linkCreated =
                          try
                              Directory.CreateSymbolicLink(link, outside) |> ignore
                              true
                          with _ ->
                              false

                      try
                          if linkCreated then
                              Expect.isError
                                  (ProjectSystem.applyFileOperation root (FileOperation.CreateFile "link/escape.fs"))
                                  "Symlinks that leave the project are rejected"

                              Expect.isFalse
                                  (File.Exists(Path.Combine(outside, "escape.fs")))
                                  "No file is written through the symlink"
                      finally
                          if linkCreated && Directory.Exists link then
                              Directory.Delete link
                  finally
                      Directory.Delete(outside, true)
              finally
                  Directory.Delete(root, true)
          testCase "closing a dirty tab prompts and save discard cancel all resolve"
          <| fun () ->
              let initial = Ide.init () |> fst
              let content = CodeEditorState.text initial.Documents.["MainForm.fs"]

              let clean =
                  Ide.update (InitialDocumentLoaded("MainForm.fs", Ok content)) initial |> fst

              let dirty =
                  Ide.update (EditorChanged("MainForm.fs", CodeEditorState.ofUnsavedText "let unsaved = true")) clean
                  |> fst

              let prompted, _ = Ide.update (CloseFile "MainForm.fs") dirty
              Expect.equal prompted.PendingClose (Some { FileId = "MainForm.fs" }) "A dirty close opens a prompt"
              Expect.isTrue (prompted.Documents.ContainsKey "MainForm.fs") "The buffer remains until resolution"

              let cancelled, _ = Ide.update PendingCloseCancel prompted
              Expect.isNone cancelled.PendingClose "Cancel closes the prompt"
              Expect.isTrue (cancelled.Documents.ContainsKey "MainForm.fs") "Cancel keeps the buffer"

              let discarded, _ = Ide.update PendingCloseDiscard prompted
              Expect.isNone discarded.PendingClose "Discard closes the prompt"
              Expect.isFalse (discarded.Documents.ContainsKey "MainForm.fs") "Discard removes the buffer"

              let root = temporaryRoot "fenix-close-save-"

              try
                  let rooted =
                      { prompted with
                          Project =
                              { prompted.Project with
                                  RootPath = root } }

                  let saving, commands = Ide.update PendingCloseSave rooted

                  Expect.equal
                      saving.PendingClose
                      (Some { FileId = "MainForm.fs" })
                      "Saving keeps the prompt until it completes"

                  Expect.hasLength commands 1 "Saving runs one command"

                  let mutable completed = saving

                  let rec dispatch message =
                      let next, effects = Ide.update message completed
                      completed <- next

                      for effect in effects do
                          effect dispatch

                  commands |> List.iter (fun command -> command dispatch)

                  Expect.isNone completed.PendingClose "A successful save closes the prompt"
                  Expect.isFalse (completed.Documents.ContainsKey "MainForm.fs") "A successful save then closes the tab"
                  Expect.isTrue (File.Exists(Path.Combine(root, "MainForm.fs"))) "Saving writes the buffer"

                  Expect.isTrue
                      (File.Exists(Path.Combine(root, ".fenix", "workspace.json")))
                      "Saving persists the workspace"
              finally
                  Directory.Delete(root, true)
          testCase "recent projects are capped and de-duplicated"
          <| fun () ->
              let root = temporaryRoot "fenix-recent-"

              try
                  let path = Path.Combine(root, "recent.json")

                  let projects =
                      [ Path.Combine(root, "a")
                        Path.Combine(root, "b")
                        Path.Combine(root, "a")
                        Path.Combine(root, "c")
                        Path.Combine(root, "d") ]

                  ProjectSystem.Recent.save path 3 projects |> expectOk

                  Expect.equal
                      (ProjectSystem.Recent.load path)
                      [ Path.Combine(root, "a"); Path.Combine(root, "b"); Path.Combine(root, "c") ]
                      "Save de-duplicates in first-seen order and caps the list"

                  ProjectSystem.Recent.add path 2 (Path.Combine(root, "b")) |> expectOk

                  Expect.equal
                      (ProjectSystem.Recent.load path)
                      [ Path.Combine(root, "b"); Path.Combine(root, "a") ]
                      "Add moves the project to the front and keeps the cap"

                  File.WriteAllText(path, "{broken")
                  Expect.isEmpty (ProjectSystem.Recent.load path) "Corrupt recents fall back to an empty list"
              finally
                  Directory.Delete(root, true)
          testCase "project CLI commands create open and save workspace JSON"
          <| fun () ->
              let root = temporaryRoot "fenix-project-cli-"
              let previous = Environment.GetEnvironmentVariable "FENIX_RECENT_PATH"
              let recentPath = Path.Combine(root, "recent.json")
              Environment.SetEnvironmentVariable("FENIX_RECENT_PATH", recentPath)

              try
                  let projectPath = Path.Combine(root, "CliApp")

                  let createInput =
                      payload [ "path", stringNode projectPath; "name", stringNode "CliApp" ]

                  let exitCode, stdout, stderr = runCli [| "command"; "project.create"; createInput |]
                  Expect.equal exitCode 0 stderr

                  use created = JsonDocument.Parse stdout
                  let createdData = created.RootElement.GetProperty("data")

                  Expect.equal
                      (createdData.GetProperty("kind").GetString())
                      "project"
                      "Project create returns the project shape"

                  Expect.equal
                      (createdData.GetProperty("root").GetString())
                      (Path.GetFullPath projectPath)
                      "The root is absolute"

                  Expect.isTrue
                      (File.Exists(Path.Combine(projectPath, "CliApp.fsproj")))
                      "The CLI creates the project file"

                  let openInput = payload [ "path", stringNode projectPath ]
                  let exitCode, stdout, stderr = runCli [| "command"; "project.open"; openInput |]
                  Expect.equal exitCode 0 stderr

                  use opened = JsonDocument.Parse stdout
                  let openedData = opened.RootElement.GetProperty("data")

                  let files =
                      openedData.GetProperty("files").EnumerateArray()
                      |> Seq.map (fun item -> item.GetString())
                      |> Seq.toList

                  Expect.equal files [ "Program.fs" ] "Project open lists the compile items"

                  Expect.equal
                      (openedData.GetProperty("workspace").GetProperty("version").GetInt32())
                      1
                      "The workspace version is exposed"

                  let workspaceInput =
                      payload
                          [ "path", stringNode projectPath
                            "openTabs", jsonNode """["Program.fs"]"""
                            "activeFile", stringNode "Program.fs" ]

                  let exitCode, stdout, stderr =
                      runCli [| "command"; "project.saveWorkspace"; workspaceInput |]

                  Expect.equal exitCode 0 stderr

                  use saved = JsonDocument.Parse stdout
                  let savedData = saved.RootElement.GetProperty("data")
                  Expect.equal (savedData.GetProperty("version").GetInt32()) 1 "Workspace save reports its version"

                  Expect.isTrue
                      (File.Exists(Path.Combine(projectPath, ".fenix", "workspace.json")))
                      "The CLI writes the workspace state"

                  Expect.isTrue (File.Exists recentPath) "Opening and creating projects records recents"
              finally
                  Environment.SetEnvironmentVariable("FENIX_RECENT_PATH", previous)
                  Directory.Delete(root, true) ]
