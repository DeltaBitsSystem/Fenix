module Fenix.IDE.Tests.TaskTests

open System
open System.Collections.Generic
open System.IO
open System.Threading
open System.Threading.Tasks
open Expecto
open Fenix.Ai
open Fenix.Designer
open Fenix.IDE

type private ScriptProvider(script: StreamEvent list list) =
    let requests = ResizeArray<ChatRequest>()
    member _.Requests = List.ofSeq requests

    interface IAiProvider with
        member _.Info =
            { Id = "fake"
              DisplayName = "Fake"
              BaseUrl = None
              SupportsStreaming = true
              SupportsTools = true }

        member _.StreamChat(request, emit, token) =
            token.ThrowIfCancellationRequested()
            let index = requests.Count
            requests.Add request

            let events =
                script |> List.tryItem index |> Option.defaultValue [ MessageCompleted Stop ]

            events |> List.iter emit
            Task.FromResult()

let private fixture action =
    let root =
        Path.Combine(Path.GetTempPath(), "fenix-task-" + Guid.NewGuid().ToString("N"))

    Directory.CreateDirectory root |> ignore

    try
        action root
    finally
        try
            Directory.Delete(root, true)
        with _ ->
            ()

let private task root mode : StudioTask =
    { Id = Guid.NewGuid()
      Title = "Task fixture"
      Objective = "Aplicar un cambio pequeño"
      Acceptance = "El archivo cambia y las validaciones pasan"
      Model = "fake"
      Mode = mode
      Status = Draft
      Workspace = root
      RepositoryRoot = root
      ProjectRelative = "App.fsproj"
      TaskRoot = root
      Branch = ""
      BaseRef = ""
      Candidate =
        { Project = Path.Combine(root, "App.fsproj")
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

let private tool name arguments =
    [ ToolCallCompleted
          { Id = Guid.NewGuid().ToString("N")
            Name = name
            Arguments = arguments }
      MessageCompleted ToolCalls ]

let private validation kind success =
    { Kind = kind
      Command = "dotnet " + kind
      ExitCode = if success then 0 else 1
      Success = success
      Summary = if success then "ok" else "falló"
      OutputTail = ""
      Diagnostics = []
      DurationMs = 1L }

let private runTaskWithInspection (requireInspection: bool) (root: string) mode provider script =
    let file = Path.Combine(root, "Main.fs")
    File.WriteAllText(file, "let value = 1\n")
    let mutable applied = 0
    let mutable proposed = 0
    let validations = ResizeArray<TaskValidation>()

    let host =
        { Root = root
          Mode = mode
          ReadFile =
            (fun path ->
                let full = Path.Combine(root, path)

                if File.Exists full then
                    Ok(Some(File.ReadAllText full))
                else
                    Ok None)
          ListFiles = fun () -> Ok [ "Main.fs" ]
          Search = fun query -> Ok(query + ": Main.fs:1")
          ApplyPatch =
            (fun patch ->
                applied <- applied + 1
                File.WriteAllText(Path.Combine(root, patch.Path), patch.Content)
                Ok())
          ProposePatch = fun _ -> proposed <- proposed + 1
          DeleteFile = fun _ -> Ok()
          MoveFile = fun _ _ -> Ok()
          Status = fun () -> Ok "changed"
          Build =
            fun _ ->
                let value = validation "build" true in
                validations.Add value
                value
          Test =
            fun _ _ ->
                let value = validation "test" true in
                validations.Add value
                value
          Format =
            fun _ _ ->
                let value = validation "format" true in
                validations.Add value
                value
          Diff = fun () -> Ok "diff"
          Capture = fun () -> Ok "/tmp/evidence.ppm"
          SemanticDiagnostics = fun _ -> Ok []
          SymbolInfo = fun _ _ _ _ -> Error "sin FCS"
          References = fun _ _ _ _ -> Error "sin FCS"
          Rename = fun _ _ _ _ _ -> Error "sin FCS"
          SpawnSubagent = fun _ _ -> Ok "subagente"
          CommandDefinitions = fun () -> []
          ExecuteCommand = fun _ _ -> Error "sin comandos" }

    let request =
        { Model = "fake"
          Task = task root mode
          History = []
          Context = "contexto"
          GoalMode = false
          MaxRounds = 6
          MaxOutputTokens = 12_000
          MaxPatches = 5
          RequireInspection = requireInspection }

    let events = ResizeArray<TaskEvent>()

    let result =
        TaskRuntime.run provider "fake" host request events.Add CancellationToken.None
        |> fun work -> work.GetAwaiter().GetResult()

    result, List.ofSeq events, applied, proposed, List.ofSeq validations

let private runTask (root: string) mode provider script =
    runTaskWithInspection false root mode provider script

let tests =
    testList
        "Studio tasks"
        [ testCase "design documents are readable and writable by AI tasks"
          <| fun () ->
              fixture (fun root ->
                  let context: TaskWorkspaceContext =
                      { MainRoot = root
                        RepositoryRoot = ""
                        Root = root
                        ProjectFile = Path.Combine(root, "App.fsproj")
                        ProjectRelative = "App.fsproj"
                        Branch = ""
                        BaseRef = ""
                        IsWorktree = false
                        IsGit = false
                        CopyManifest = Map.empty }

                  let design = """{ "formatVersion": 1, "root": { "id": "root" } }"""
                  let path = Path.Combine(root, "MainForm.fenix.json")
                  File.WriteAllText(path, design)

                  let read = TaskWorkspace.readFile context "MainForm.fenix.json"
                  Expect.equal read (Ok(Some design)) "Design documents are part of the AI context"

                  let updated = design.Replace("root", "shell")

                  let written =
                      TaskWorkspace.writeFile context "MainForm.fenix.json" (Some design) updated

                  Expect.isOk written "AI tasks can edit design documents"

                  Expect.isError (TaskWorkspace.readFile context "package.json") "Arbitrary JSON stays excluded")
          testCase "task build rejects invalid design documents before compiling"
          <| fun () ->
              fixture (fun root ->
                  File.WriteAllText(Path.Combine(root, "MainForm.fenix.json"), "{}")

                  let context: TaskWorkspaceContext =
                      { MainRoot = root
                        RepositoryRoot = ""
                        Root = root
                        ProjectFile = Path.Combine(root, "App.fsproj")
                        ProjectRelative = "App.fsproj"
                        Branch = ""
                        BaseRef = ""
                        IsWorktree = false
                        IsGit = false
                        CopyManifest = Map.empty }

                  let result = TaskValidationRunner.build context CancellationToken.None
                  Expect.equal result.Kind "design" "The build validates design documents first"
                  Expect.isFalse result.Success "An invalid design fails the build"
                  Expect.stringContains result.Summary "MainForm.fenix.json" "The error names the document")
          test "FCS returns symbols, references and a transactional multi-file rename" {
              fixture (fun root ->
                  File.WriteAllText(
                      Path.Combine(root, "App.fsproj"),
                      "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework></PropertyGroup><ItemGroup><Compile Include=\"Main.fs\" /><Compile Include=\"Other.fs\" /></ItemGroup></Project>"
                  )

                  File.WriteAllText(
                      Path.Combine(root, "Main.fs"),
                      "module Main\n\nlet answer = 42\nlet doubled = answer + answer\n"
                  )

                  File.WriteAllText(
                      Path.Combine(root, "Other.fs"),
                      "module Other\n\nopen Main\n\nlet value = answer\n"
                  )

                  let semantic = new FSharpSemantic(Path.Combine(root, "App.fsproj"), root)

                  let symbol =
                      semantic.SymbolInfo("Main.fs", 3, 5, CancellationToken.None)
                      |> Result.defaultWith (fun error -> failwith error)

                  Expect.equal symbol.Name "answer" "FCS symbol name"
                  Expect.stringContains symbol.Signature "int" "FCS type signature"

                  let references =
                      semantic.References("Main.fs", 3, 5, CancellationToken.None)
                      |> Result.defaultWith (fun error -> failwith error)

                  Expect.isTrue
                      (references |> List.exists (fun reference -> reference.File = "Other.fs"))
                      "Cross-file reference"

                  let edits =
                      semantic.Rename("Main.fs", 3, 5, "result", CancellationToken.None)
                      |> Result.defaultWith (fun error -> failwith error)

                  Expect.isTrue (edits |> List.exists (fun edit -> edit.Path = "Main.fs")) "Definition edited"
                  Expect.isTrue (edits |> List.exists (fun edit -> edit.Path = "Other.fs")) "Reference edited"

                  for edit in edits do
                      File.WriteAllText(Path.Combine(root, edit.Path), edit.Content)

                  Expect.stringContains
                      (File.ReadAllText(Path.Combine(root, "Main.fs")))
                      "let result = 42"
                      "Definition renamed"

                  Expect.stringContains
                      (File.ReadAllText(Path.Combine(root, "Other.fs")))
                      "value = result"
                      "Reference renamed")
          }
          test "the task runner exposes FCS symbol and rename tools to the model" {
              fixture (fun root ->
                  File.WriteAllText(
                      Path.Combine(root, "App.fsproj"),
                      "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework></PropertyGroup><ItemGroup><Compile Include=\"Main.fs\" /><Compile Include=\"Other.fs\" /></ItemGroup></Project>"
                  )

                  File.WriteAllText(Path.Combine(root, "Main.fs"), "module Main\n\nlet answer = 42\n")

                  File.WriteAllText(
                      Path.Combine(root, "Other.fs"),
                      "module Other\n\nopen Main\n\nlet value = answer\n"
                  )

                  let task =
                      { task root WorktreeTask with
                          TaskRoot = root
                          RepositoryRoot = root
                          ProjectRelative = "App.fsproj" }

                  let provider =
                      ScriptProvider
                          [ tool "symbol_info" """{"path":"Main.fs","line":3,"column":5}"""
                            tool "find_references" """{"path":"Main.fs","line":3,"column":5}"""
                            tool "rename_symbol" """{"path":"Main.fs","line":3,"column":5,"new_name":"result"}"""
                            [ TextDelta "ok"; MessageCompleted Stop ] ]

                  let result =
                      TaskRunner.run
                          task
                          provider
                          (Path.Combine(root, "App.fsproj"))
                          ""
                          TaskLimits.defaults
                          ignore
                          CancellationToken.None
                      |> fun work -> work.GetAwaiter().GetResult()

                  Expect.isOk result "FCS tools complete"

                  Expect.stringContains
                      (File.ReadAllText(Path.Combine(root, "Main.fs")))
                      "let result = 42"
                      "Symbol renamed"

                  Expect.stringContains
                      (File.ReadAllText(Path.Combine(root, "Other.fs")))
                      "value = result"
                      "Reference renamed")
          }
          test "FCS returns semantic diagnostics without MSBuild output parsing" {
              fixture (fun root ->
                  File.WriteAllText(
                      Path.Combine(root, "App.fsproj"),
                      "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework></PropertyGroup><ItemGroup><Compile Include=\"Main.fs\" /></ItemGroup></Project>"
                  )

                  File.WriteAllText(Path.Combine(root, "Main.fs"), "module Main\n\nlet value: int = \"wrong\"\n")

                  let semantic = new FSharpSemantic(Path.Combine(root, "App.fsproj"), root)

                  let diagnostics =
                      semantic.Diagnostics CancellationToken.None
                      |> Result.defaultWith (fun error -> failwith error)

                  Expect.isTrue
                      (diagnostics |> List.exists (fun diagnostic -> diagnostic.Code.Contains "FS"))
                      "FCS compiler code"

                  Expect.isTrue (diagnostics |> List.exists (fun diagnostic -> diagnostic.File = "Main.fs")) "FCS file")
          }
          test "task budgets persist with the workspace layout" {
              fixture (fun root ->
                  let layout =
                      { StudioLayout.defaults with
                          TaskRounds = 80
                          TaskOutputTokens = 120_000
                          TaskMinutes = 90
                          TaskPatches = 60 }

                  Expect.isOk (StudioLayout.save root layout) "Layout saves"
                  let loaded = StudioLayout.load root
                  Expect.equal loaded.TaskRounds 80 "Rounds"
                  Expect.equal loaded.TaskOutputTokens 120_000 "Tokens"
                  Expect.equal loaded.TaskMinutes 90 "Minutes"
                  Expect.equal loaded.TaskPatches 60 "Patches")
          }
          test "task store round-trips patches, validations and candidate data" {
              fixture (fun root ->
                  let path = Path.Combine(root, "tasks.json")
                  let original = task root WorktreeTask

                  let patch: TaskPatch =
                      { Id = Guid.NewGuid()
                        Path = "Main.fs"
                        Original = Some "a"
                        Content = "b"
                        Reason = "test"
                        Applied = true }

                  let validation = validation "build" true

                  let saved =
                      { original with
                          Messages = [ ChatMessage.user "hola"; ChatMessage.assistant "mundo" ]
                          Patches = [ patch ]
                          Validations = [ validation ]
                          Candidate =
                              { original.Candidate with
                                  LastExitCode = Some 0
                                  Evidence = [ "/tmp/capture.ppm" ] } }

                  Expect.isOk (TaskStore.saveAt path root [ saved ]) "Task store writes"
                  let loaded = TaskStore.loadAt path |> List.exactlyOne
                  Expect.equal loaded.Title saved.Title "Title"
                  Expect.equal loaded.Patches.Head.Content "b" "Patch content"
                  Expect.equal loaded.Validations.Head.Kind "build" "Validation"
                  Expect.equal loaded.Candidate.LastExitCode (Some 0) "Exit code"
                  Expect.equal loaded.Candidate.Evidence [ "/tmp/capture.ppm" ] "Evidence"
                  Expect.equal (loaded.Messages |> List.map ChatMessage.text) [ "hola"; "mundo" ] "History")
          }
          test "worktree task changes do not touch main until explicit apply" {
              let gitExists =
                  try
                      ProcessRunner.run
                          ignore
                          CancellationToken.None
                          (LocalTools.request "git" [ "--version" ] Environment.CurrentDirectory)
                      |> fun result -> result.ExitCode = 0
                  with _ ->
                      false

              if not gitExists then
                  Tests.skiptest "Git is not installed."
              else
                  fixture (fun root ->
                      File.WriteAllText(
                          Path.Combine(root, "App.fsproj"),
                          "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>"
                      )

                      File.WriteAllText(Path.Combine(root, "Main.fs"), "let value = 1\n")

                      let git arguments =
                          let result =
                              ProcessRunner.run ignore CancellationToken.None (LocalTools.gitRequest root arguments)

                          if result.ExitCode <> 0 then
                              failwith (String.concat "\n" (result.Output |> List.map (fun line -> line.Text)))

                      git [ "init"; "-q" ]
                      git [ "config"; "user.email"; "fenix@example.invalid" ]
                      git [ "config"; "user.name"; "Fenix Test" ]
                      git [ "add"; "." ]
                      git [ "commit"; "-q"; "-m"; "base" ]

                      match TaskWorkspace.create WorktreeTask root "cambio aislado" CancellationToken.None with
                      | Error error -> failtest error
                      | Ok context ->
                          try
                              Expect.isTrue context.IsWorktree "Worktree created"
                              Expect.isTrue (Directory.Exists context.Root) "Task root exists"

                              let before =
                                  TaskWorkspace.readFile context "Main.fs"
                                  |> Result.defaultWith (fun error -> failwith error)

                              Expect.equal
                                  (before |> Option.map (fun text -> text.Contains "value = 1"))
                                  (Some true)
                                  "Base content"

                              Expect.isOk
                                  (TaskWorkspace.writeFile context "Main.fs" before "let value = 2\n")
                                  "Write inside worktree"

                              Directory.CreateDirectory(Path.Combine(context.Root, "bin")) |> ignore
                              File.WriteAllText(Path.Combine(context.Root, "bin", "artifact.dll"), "binary")

                              let mainContent = File.ReadAllText(Path.Combine(root, "Main.fs"))
                              Expect.stringContains mainContent "value = 1" "Main untouched before apply"

                              let diff =
                                  TaskWorkspace.diff context |> Result.defaultWith (fun error -> failwith error)

                              Expect.stringContains diff "+let value = 2" "Diff contains the change"

                              Expect.isFalse
                                  (diff.Contains "artifact.dll")
                                  "Build artifacts are excluded from the diff"

                              Expect.isOk (TaskWorkspace.applyToMain context) "Explicit apply"

                              Expect.stringContains
                                  (File.ReadAllText(Path.Combine(root, "Main.fs")))
                                  "value = 2"
                                  "Main updated"

                              Expect.isOk (TaskWorkspace.revertFromMain context) "Explicit revert"

                              Expect.stringContains
                                  (File.ReadAllText(Path.Combine(root, "Main.fs")))
                                  "value = 1"
                                  "Main restored"
                          finally
                              TaskWorkspace.cleanup context |> ignore)
          }
          test "task validation builds a real temporary project" {
              fixture (fun root ->
                  File.WriteAllText(
                      Path.Combine(root, "App.fsproj"),
                      "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework></PropertyGroup><ItemGroup><Compile Include=\"Program.fs\" /></ItemGroup></Project>"
                  )

                  File.WriteAllText(
                      Path.Combine(root, "Program.fs"),
                      "module Program\n[<EntryPoint>]\nlet main _ = 0\n"
                  )

                  match TaskWorkspace.create QuickEditTask root "build real" CancellationToken.None with
                  | Error error -> failtest error
                  | Ok context ->
                      let result = TaskValidationRunner.build context CancellationToken.None
                      Expect.isTrue result.Success ("Build should succeed: " + result.Summary)
                      Expect.equal result.ExitCode 0 "Exit code")
          }
          test "task runner applies and builds in a real worktree" {
              let gitExists =
                  try
                      ProcessRunner.run
                          ignore
                          CancellationToken.None
                          (LocalTools.request "git" [ "--version" ] Environment.CurrentDirectory)
                      |> fun result -> result.ExitCode = 0
                  with _ ->
                      false

              if not gitExists then
                  Tests.skiptest "Git is not installed."
              else
                  fixture (fun root ->
                      File.WriteAllText(
                          Path.Combine(root, "App.fsproj"),
                          "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup><ItemGroup><Compile Include=\"Main.fs\" /></ItemGroup></Project>"
                      )

                      File.WriteAllText(Path.Combine(root, "Main.fs"), "module Main\nlet value = 1\n")

                      let git arguments =
                          let result =
                              ProcessRunner.run ignore CancellationToken.None (LocalTools.gitRequest root arguments)

                          if result.ExitCode <> 0 then
                              failwith (String.concat "\n" (result.Output |> List.map (fun line -> line.Text)))

                      git [ "init"; "-q" ]
                      git [ "config"; "user.email"; "fenix@example.invalid" ]
                      git [ "config"; "user.name"; "Fenix Test" ]
                      git [ "add"; "." ]
                      git [ "commit"; "-q"; "-m"; "base" ]

                      match TaskWorkspace.create WorktreeTask root "runner" CancellationToken.None with
                      | Error error -> failtest error
                      | Ok context ->
                          try
                              let task =
                                  { task root WorktreeTask with
                                      TaskRoot = context.Root
                                      RepositoryRoot = context.RepositoryRoot
                                      ProjectRelative = context.ProjectRelative
                                      Branch = context.Branch }

                              let args =
                                  """{"path":"Main.fs","old_text":"let value = 1","new_text":"let value = 2","reason":"runner"}"""

                              let provider =
                                  ScriptProvider
                                      [ tool "read_file" """{"path":"Main.fs"}"""
                                        tool "apply_patch" args
                                        tool "build" "{}"
                                        [ TextDelta "ok"; MessageCompleted Stop ] ]

                              let result =
                                  TaskRunner.run
                                      task
                                      provider
                                      context.ProjectFile
                                      ""
                                      TaskLimits.defaults
                                      ignore
                                      CancellationToken.None
                                  |> fun work -> work.GetAwaiter().GetResult()

                              Expect.isOk result "Runner completes"
                              let run = result |> Result.defaultWith (fun error -> failwith error)

                              Expect.isTrue
                                  (run.Validations |> List.exists (fun v -> v.Kind = "build" && v.Success))
                                  "Real build"

                              Expect.stringContains
                                  (File.ReadAllText(Path.Combine(context.Root, "Main.fs")))
                                  "value = 2"
                                  "Patch in worktree"

                              Expect.stringContains
                                  (File.ReadAllText(Path.Combine(root, "Main.fs")))
                                  "value = 1"
                                  "Main untouched"
                          finally
                              TaskWorkspace.cleanup context |> ignore)
          }
          test "task validation extracts structured F# diagnostics" {
              fixture (fun root ->
                  File.WriteAllText(
                      Path.Combine(root, "App.fsproj"),
                      "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup><ItemGroup><Compile Include=\"Program.fs\" /></ItemGroup></Project>"
                  )

                  File.WriteAllText(Path.Combine(root, "Program.fs"), "module Program\nlet value: int = \"wrong\"\n")

                  match TaskWorkspace.create QuickEditTask root "diagnostics" CancellationToken.None with
                  | Error error -> failtest error
                  | Ok context ->
                      let result = TaskValidationRunner.build context CancellationToken.None
                      Expect.isFalse result.Success "Build must fail"
                      Expect.isTrue (not result.Diagnostics.IsEmpty) "Compiler diagnostics parsed"
                      Expect.equal result.Diagnostics.Head.Severity "error" "Severity"
                      Expect.stringContains result.Diagnostics.Head.Code "FS" "Compiler code")
          }
          test "worktree runtime reads, applies, builds and tests with a fake provider" {
              fixture (fun root ->
                  let patchArgs =
                      """{"path":"Main.fs","old_text":"let value = 1","new_text":"let value = 2","reason":"cambio"}"""

                  let provider =
                      ScriptProvider
                          [ tool "read_file" """{"path":"Main.fs"}"""
                            tool "apply_patch" patchArgs
                            tool "build" "{}"
                            tool "test" "{}"
                            [ TextDelta "listo"; MessageCompleted Stop ] ]

                  let result, events, applied, proposed, validations =
                      runTask root WorktreeTask provider []

                  Expect.isOk result "Runtime completes"
                  Expect.equal applied 1 "Patch applied in worktree mode"
                  Expect.equal proposed 0 "No proposals in worktree mode"
                  Expect.hasLength validations 2 "Build and test recorded"

                  Expect.isTrue
                      (events
                       |> List.exists (function
                           | TaskPatchReady _ -> true
                           | _ -> false))
                      "Patch event"

                  Expect.stringContains (File.ReadAllText(Path.Combine(root, "Main.fs"))) "value = 2" "File changed")
          }
          test "quick mode proposes without writing" {
              fixture (fun root ->
                  let args =
                      """{"path":"Main.fs","old_text":"let value = 1","new_text":"let value = 2","reason":"cambio"}"""

                  let provider =
                      ScriptProvider
                          [ tool "read_file" """{"path":"Main.fs"}"""
                            tool "propose_patch" args
                            [ TextDelta "propuesta"; MessageCompleted Stop ] ]

                  let result, _, applied, proposed, _ = runTask root QuickEditTask provider []
                  Expect.isOk result "Runtime completes"
                  Expect.equal applied 0 "Quick mode never writes"
                  Expect.equal proposed 1 "Proposal recorded"
                  Expect.stringContains (File.ReadAllText(Path.Combine(root, "Main.fs"))) "value = 1" "File unchanged")
          }
          test "task events update the Studio task and stale active tasks are marked cancelled" {
              fixture (fun root ->
                  let original = task root QuickEditTask
                  let state, _ = Ide.init ()

                  let state =
                      { state with
                          Tasks = [ original ]
                          SelectedTaskId = Some original.Id }

                  let state, _ = Ide.update (TaskEventReceived(original.Id, TaskText "hola")) state

                  Expect.equal state.Tasks.Head.Transcript "hola" "Transcript updates"

                  let patch: TaskPatch =
                      { Id = Guid.NewGuid()
                        Path = "Main.fs"
                        Original = Some "a"
                        Content = "b"
                        Reason = "test"
                        Applied = false }

                  let validation = validation "build" true

                  let state, _ =
                      Ide.update (TaskEventReceived(original.Id, TaskPatchReady patch)) state

                  let state, _ =
                      Ide.update (TaskEventReceived(original.Id, TaskValidationReady validation)) state

                  Expect.hasLength state.Tasks.Head.Patches 1 "Patch event"
                  Expect.hasLength state.Tasks.Head.Validations 1 "Validation event"

                  let loaded, _ =
                      Ide.update (TasksLoaded [ { original with Status = Running } ]) state

                  Expect.equal loaded.Tasks.Head.Status TaskStatus.Cancelled "Interrupted task is safe")
          }
          test "goal mode does not complete a design project without inspection evidence" {
              fixture (fun root ->
                  let design =
                      DesignerSerializer.serialize DesignerState.initial.RootNode
                      |> function
                          | Ok value -> value
                          | Result.Error message -> failtest message

                  File.WriteAllText(Path.Combine(root, "MainForm.fenix.json"), design)

                  let provider =
                      ScriptProvider [ tool "list_files" "{}"; [ TextDelta "Listo"; MessageCompleted Stop ] ]

                  let result, _, _, _, _ = runTaskWithInspection true root WorktreeTask provider []

                  match result with
                  | Error error -> failtest error
                  | Ok run ->
                      Expect.isFalse run.Completed "A design task without inspection is not complete"
                      Expect.isSome run.StopReason "The missing evidence is explained"
                      Expect.equal run.Evidence [] "No inspection evidence was collected")
          }
          test "an agent can ask a focused subagent for a second opinion" {
              fixture (fun root ->
                  let provider =
                      ScriptProvider
                          [ tool "spawn_subagent" """{"prompt":"Revisá el enfoque"}"""
                            [ TextDelta "listo"; MessageCompleted Stop ] ]

                  let result, _, _, _, _ = runTask root WorktreeTask provider []

                  match result with
                  | Error error -> failtest error
                  | Ok run ->
                      let output =
                          run.Messages
                          |> List.collect (fun message -> message.Content)
                          |> List.choose (function
                              | ToolResultContent result -> Some result.Content
                              | _ -> None)

                      Expect.isTrue
                          (output |> List.exists (fun value -> value.Contains "subagente"))
                          "The subagent result is returned to the parent")
          }
          test "generic file tools cannot patch design documents" {
              fixture (fun root ->
                  let design =
                      DesignerSerializer.serialize DesignerState.initial.RootNode
                      |> function
                          | Ok value -> value
                          | Result.Error message -> failtest message

                  File.WriteAllText(Path.Combine(root, "MainForm.fenix.json"), design)

                  let provider =
                      ScriptProvider
                          [ tool "read_file" """{"path":"MainForm.fenix.json"}"""
                            tool
                                "apply_patch"
                                """{"path":"MainForm.fenix.json","old_text":"\"MainForm\"","new_text":"\"Shell\"","reason":"test"}"""
                            [ TextDelta "ok"; MessageCompleted Stop ] ]

                  let result, _, applied, _, _ = runTask root WorktreeTask provider []
                  Expect.equal applied 0 "Design documents are not written by generic patches"

                  match result with
                  | Error error -> failtest error
                  | Ok _ ->
                      let design =
                          DesignerSerializer.load (Path.Combine(root, "MainForm.fenix.json"))
                          |> function
                              | Ok value -> value
                              | Result.Error message -> failtest message

                      Expect.equal design.Name "MainForm" "The design document is unchanged")
          }
          test "tool loops stop at the round budget but keep resumable state" {
              fixture (fun root ->
                  let provider = ScriptProvider(List.replicate 8 (tool "list_files" "{}"))
                  let result, _, _, _, _ = runTask root WorktreeTask provider []

                  match result with
                  | Error error -> failtest error
                  | Ok run ->
                      Expect.isFalse run.Completed "Budget stop is partial, not complete"
                      Expect.isSome run.StopReason "Stop reason is visible"
                      Expect.hasLength provider.Requests 6 "MaxRounds honored"
                      Expect.isTrue (not run.Messages.IsEmpty) "History is preserved for continuation")
          }
          test "agent tools expose ranges, status, diagnostics, filtered tests and UI capture" {
              fixture (fun root ->
                  let lines = [ for index in 1..10 -> sprintf "line%d" index ]
                  File.WriteAllText(Path.Combine(root, "Main.fs"), String.concat "\n" lines)
                  let mutable filterSeen = None
                  let mutable captured = false

                  let host =
                      { Root = root
                        Mode = WorktreeTask
                        ReadFile =
                          (fun path ->
                              let full = Path.Combine(root, path)

                              if File.Exists full then
                                  Ok(Some(File.ReadAllText full))
                              else
                                  Ok None)
                        ListFiles = fun () -> Ok [ "Main.fs" ]
                        Search = fun _ -> Ok ""
                        Status = fun () -> Ok "M Main.fs"
                        ApplyPatch = fun _ -> Ok()
                        ProposePatch = fun _ -> ()
                        DeleteFile = fun _ -> Ok()
                        MoveFile = fun _ _ -> Ok()
                        Build = fun _ -> validation "build" true
                        Test =
                          fun filter _ ->
                              filterSeen <- filter
                              validation "test" true
                        Format = fun _ _ -> validation "format" true
                        Diff = fun () -> Ok ""
                        Capture =
                          fun () ->
                              captured <- true
                              Ok "/tmp/evidence.ppm"
                        SemanticDiagnostics = fun _ -> Ok []
                        SymbolInfo = fun _ _ _ _ -> Error "sin FCS"
                        References = fun _ _ _ _ -> Error "sin FCS"
                        Rename = fun _ _ _ _ _ -> Error "sin FCS"
                        SpawnSubagent = fun _ _ -> Ok "subagente"
                        CommandDefinitions = fun () -> []
                        ExecuteCommand = fun _ _ -> Error "sin comandos" }

                  let provider =
                      ScriptProvider
                          [ tool "read_file" """{"path":"Main.fs","start_line":2,"end_line":4}"""
                            tool "git_status" "{}"
                            tool "diagnostics" "{}"
                            tool "test" """{"filter":"ranges"}"""
                            tool "capture_ui" "{}"
                            [ TextDelta "ok"; MessageCompleted Stop ] ]

                  let request =
                      { Model = "fake"
                        Task = task root WorktreeTask
                        History = []
                        Context = ""
                        GoalMode = false
                        MaxRounds = 8
                        MaxOutputTokens = 20_000
                        MaxPatches = 5
                        RequireInspection = false }

                  let events = ResizeArray<TaskEvent>()

                  let result =
                      TaskRuntime.run provider "fake" host request events.Add CancellationToken.None
                      |> fun work -> work.GetAwaiter().GetResult()

                  Expect.isOk result "Tools complete"
                  Expect.equal filterSeen (Some "ranges") "Test filter reaches the runner"
                  Expect.isTrue captured "Capture tool invoked"

                  Expect.isTrue
                      (events
                       |> Seq.exists (function
                           | TaskEvidence _ -> true
                           | _ -> false))
                      "Evidence event"

                  let results =
                      provider.Requests
                      |> List.collect (fun request -> request.Messages |> List.collect ChatMessage.toolResults)
                      |> List.map (fun result -> result.Content)
                      |> String.concat "\n"

                  Expect.stringContains results "line2" "Read range includes start line"
                  Expect.stringContains results "line4" "Read range includes end line"
                  Expect.isFalse (results.Contains "line5") "Read range stops at end line"
                  Expect.stringContains results "M Main.fs" "Git status result")
          }
          test "a task stopped by budget can continue with its preserved history" {
              fixture (fun root ->
                  File.WriteAllText(Path.Combine(root, "Main.fs"), "let value = 1\n")

                  let host =
                      { Root = root
                        Mode = WorktreeTask
                        ReadFile =
                          (fun path ->
                              let full = Path.Combine(root, path)

                              if File.Exists full then
                                  Ok(Some(File.ReadAllText full))
                              else
                                  Ok None)
                        ListFiles = fun () -> Ok [ "Main.fs" ]
                        Search = fun _ -> Ok ""
                        ApplyPatch = fun _ -> Ok()
                        ProposePatch = fun _ -> ()
                        DeleteFile = fun _ -> Ok()
                        MoveFile = fun _ _ -> Ok()
                        Build = fun _ -> validation "build" true
                        Status = fun () -> Ok ""
                        Test = fun _ _ -> validation "test" true
                        Format = fun _ _ -> validation "format" true
                        Diff = fun () -> Ok ""
                        Capture = fun () -> Ok "/tmp/evidence.ppm"
                        SemanticDiagnostics = fun _ -> Ok []
                        SymbolInfo = fun _ _ _ _ -> Error "sin FCS"
                        References = fun _ _ _ _ -> Error "sin FCS"
                        Rename = fun _ _ _ _ _ -> Error "sin FCS"
                        SpawnSubagent = fun _ _ -> Ok "subagente"
                        CommandDefinitions = fun () -> []
                        ExecuteCommand = fun _ _ -> Error "sin comandos" }

                  let firstProvider = ScriptProvider [ tool "list_files" "{}" ]

                  let firstRequest =
                      { Model = "fake"
                        Task = task root WorktreeTask
                        History = []
                        Context = ""
                        GoalMode = true
                        MaxRounds = 1
                        MaxOutputTokens = 12_000
                        MaxPatches = 5
                        RequireInspection = false }

                  let firstResult =
                      TaskRuntime.run firstProvider "fake" host firstRequest ignore CancellationToken.None
                      |> fun work -> work.GetAwaiter().GetResult()

                  let first =
                      match firstResult with
                      | Ok value -> value
                      | Error error -> failtest error

                  Expect.isFalse first.Completed "First run stops at the budget"
                  Expect.isSome first.StopReason "Stop reason"
                  Expect.isTrue (not first.Messages.IsEmpty) "History preserved"

                  let secondProvider = ScriptProvider [ [ TextDelta "listo"; MessageCompleted Stop ] ]

                  let secondResult =
                      TaskRuntime.run
                          secondProvider
                          "fake"
                          host
                          { firstRequest with
                              History = first.Messages
                              MaxRounds = 2 }
                          ignore
                          CancellationToken.None
                      |> fun work -> work.GetAwaiter().GetResult()

                  let second =
                      match secondResult with
                      | Ok value -> value
                      | Error error -> failtest error

                  Expect.isTrue second.Completed "Second run completes"
                  Expect.isTrue (second.Messages.Length > first.Messages.Length) "Conversation continues")
          }
          test "repeated identical validation failures stop for human review" {
              fixture (fun root ->
                  let provider =
                      ScriptProvider
                          [ tool "build" "{}"
                            tool "build" "{}"
                            tool "build" "{}"
                            [ TextDelta "listo"; MessageCompleted Stop ] ]

                  let mutable builds = 0

                  let host =
                      { Root = root
                        Mode = WorktreeTask
                        ReadFile = fun _ -> Ok None
                        ListFiles = fun () -> Ok []
                        Search = fun _ -> Ok ""
                        ApplyPatch = fun _ -> Ok()
                        ProposePatch = fun _ -> ()
                        DeleteFile = fun _ -> Ok()
                        MoveFile = fun _ _ -> Ok()
                        Build =
                          fun _ ->
                              builds <- builds + 1
                              validation "build" false
                        Status = fun () -> Ok ""
                        Test = fun _ _ -> validation "test" true
                        Format = fun _ _ -> validation "format" true
                        Diff = fun () -> Ok ""
                        Capture = fun () -> Ok "/tmp/evidence.ppm"
                        SemanticDiagnostics = fun _ -> Ok []
                        SymbolInfo = fun _ _ _ _ -> Error "sin FCS"
                        References = fun _ _ _ _ -> Error "sin FCS"
                        Rename = fun _ _ _ _ _ -> Error "sin FCS"
                        SpawnSubagent = fun _ _ -> Ok "subagente"
                        CommandDefinitions = fun () -> []
                        ExecuteCommand = fun _ _ -> Error "sin comandos" }

                  let request =
                      { Model = "fake"
                        Task =
                          { task root WorktreeTask with
                              Status = Running }
                        History = []
                        Context = ""
                        GoalMode = true
                        MaxRounds = 5
                        MaxOutputTokens = 12_000
                        MaxPatches = 5
                        RequireInspection = false }

                  let result =
                      TaskRuntime.run provider "fake" host request ignore CancellationToken.None
                      |> fun work -> work.GetAwaiter().GetResult()

                  match result with
                  | Error error -> failtest error
                  | Ok run ->
                      Expect.isFalse run.Completed "Repeated failure stops as partial"
                      Expect.isSome run.StopReason "Stop reason is visible"
                      Expect.isTrue (not run.Messages.IsEmpty) "History remains resumable"

                  Expect.equal builds 3 "The model received two correction attempts"
                  Expect.hasLength provider.Requests 3 "No endless retry")
          }
          testCase "task activity is classified without changing the runtime data"
          <| fun () ->
              let cases =
                  [ "Leer: src/Main.fs", ActivityRead, "Leer"
                    "Patch: src/Main.fs", ActivityEdit, "Patch"
                    "Comando: fenix_design_apply", ActivityCommand, "Comando"
                    "Comando OK: fenix_inspect_app", ActivityInspection, "Inspección OK"
                    "Comando falló: fenix_design_apply: invalid", ActivityCommandFailed, "Comando falló"
                    "Build", ActivityBuild, "Build"
                    "Tests", ActivityTest, "Tests"
                    "Formato", ActivityFormat, "Formato"
                    "FCS diagnostics", ActivityDiagnostics, "Diagnóstico FCS"
                    "Captura de UI", ActivityCapture, "Captura"
                    "otra cosa", ActivityOther, "Actividad" ]

              for value, kind, label in cases do
                  let info = TaskTypes.activityInfo value
                  Expect.equal info.Kind kind ("Kind for " + value)
                  Expect.equal info.Label label ("Label for " + value)
          testCase "task evidence separates semantic reports from captures"
          <| fun () ->
              Expect.equal (TaskTypes.evidenceKind "/tmp/inspect.json") SemanticReport "JSON report"
              Expect.equal (TaskTypes.evidenceKind "/tmp/capture.PPM") UiCapture "PPM capture"
              Expect.equal (TaskTypes.evidenceKind "/tmp/notes.txt") OtherEvidence "Other evidence"
          testCase "credential status is derived from existing status text"
          <| fun () ->
              Expect.equal (CredentialState.ofStatus None) CredentialUnchecked "Unchecked"

              Expect.equal
                  (CredentialState.ofStatus (Some "Credencial presente en el keyring del sistema."))
                  CredentialPresent
                  "Present"

              Expect.equal
                  (CredentialState.ofStatus (Some "No hay credencial configurada."))
                  CredentialMissing
                  "Missing"

              Expect.equal (CredentialState.ofStatus (Some "Comprobando credencial…")) CredentialWorking "Working"
          testCase "task activity events are appended to the task timeline"
          <| fun () ->
              fixture (fun root ->
                  let initial, _ = Ide.init ()

                  let item =
                      { task root WorktreeTask with
                          Status = Running }

                  let state =
                      { initial with
                          Tasks = [ item ]
                          SelectedTaskId = Some item.Id }

                  let next, _ =
                      Ide.update (TaskEventReceived(item.Id, TaskActivity "Comando OK: fenix_inspect_app")) state

                  let stored = next.Tasks |> List.find (fun candidate -> candidate.Id = item.Id)
                  Expect.equal stored.Activity [ "Comando OK: fenix_inspect_app" ] "Activity is appended") ]
