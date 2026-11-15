namespace Fenix.IDE

open System
open System.Collections.Generic
open System.IO
open System.Text.Json
open System.Text.Json.Nodes
open System.Threading
open Fenix.Ai
open Fenix.Designer

type private EvalCheck =
    { Kind: string
      Path: string option
      Text: string option
      Name: string option
      Node: string option
      Key: string option
      Value: string option
      Paths: string list }

type private EvalTask =
    { Id: string
      Workspace: string
      Title: string
      Objective: string
      Acceptance: string
      Script: (string * string) list list
      Checks: EvalCheck list }

type private ScriptedProvider(scripts: (string * string) list list) =
    let mutable requestIndex = 0

    interface IAiProvider with
        member _.Info =
            { Id = "eval-fake"
              DisplayName = "Eval fake"
              BaseUrl = None
              SupportsStreaming = true
              SupportsTools = true }

        member _.StreamChat(_, emit, ct) =
            task {
                ct.ThrowIfCancellationRequested()

                let script =
                    if requestIndex < scripts.Length then
                        scripts.[requestIndex]
                    else
                        []

                requestIndex <- requestIndex + 1

                for name, arguments in script do
                    emit (
                        ToolCallCompleted
                            { Id = Guid.NewGuid().ToString("N")
                              Name = name
                              Arguments = arguments }
                    )

                emit (MessageCompleted(if script.IsEmpty then Stop else ToolCalls))
            }

module EvalCli =
    let private optionText (name: string) (input: JsonElement) =
        match input.TryGetProperty name with
        | true, value when value.ValueKind = JsonValueKind.String -> Some(value.GetString())
        | _ -> None

    let private readManifest path =
        use document = JsonDocument.Parse(File.ReadAllText path)
        let root = document.RootElement

        let tasks =
            root.GetProperty("tasks").EnumerateArray()
            |> Seq.map (fun task ->
                let checks =
                    match task.TryGetProperty "checks" with
                    | true, values when values.ValueKind = JsonValueKind.Array ->
                        values.EnumerateArray()
                        |> Seq.map (fun check ->
                            { Kind = optionText "kind" check |> Option.defaultValue ""
                              Path = optionText "path" check
                              Text = optionText "text" check
                              Name = optionText "name" check
                              Node = optionText "node" check
                              Key = optionText "key" check
                              Value = optionText "value" check
                              Paths =
                                match check.TryGetProperty "paths" with
                                | true, paths when paths.ValueKind = JsonValueKind.Array ->
                                    [ for item in paths.EnumerateArray() -> item.GetString() ]
                                | _ -> [] })
                        |> Seq.toList
                    | _ -> []

                let script =
                    match task.TryGetProperty "script" with
                    | true, rounds when rounds.ValueKind = JsonValueKind.Array ->
                        rounds.EnumerateArray()
                        |> Seq.map (fun round ->
                            match round with
                            | value when value.ValueKind = JsonValueKind.Array ->
                                [ for call in value.EnumerateArray() ->
                                      optionText "tool" call |> Option.defaultValue "",
                                      optionText "arguments" call |> Option.defaultValue "{}" ]
                            | _ -> [])
                        |> Seq.toList
                    | _ -> []

                { Id = optionText "id" task |> Option.defaultValue "task"
                  Workspace = optionText "workspace" task |> Option.defaultValue "."
                  Title = optionText "title" task |> Option.defaultValue "Tarea eval"
                  Objective = optionText "objective" task |> Option.defaultValue ""
                  Acceptance = optionText "acceptance" task |> Option.defaultValue ""
                  Script = script
                  Checks = checks })
            |> Seq.toList

        tasks

    let private taskFor
        (context: TaskWorkspaceContext)
        (workspace: string)
        (manifest: EvalTask)
        (model: string)
        : StudioTask =
        { Id = Guid.NewGuid()
          Title = manifest.Title
          Objective = manifest.Objective
          Acceptance = manifest.Acceptance
          Model = model
          Mode = WorktreeTask
          Status = TaskStatus.Running
          Workspace = workspace
          RepositoryRoot = context.RepositoryRoot
          ProjectRelative = context.ProjectRelative
          TaskRoot = context.Root
          Branch = context.Branch
          BaseRef = context.BaseRef
          Candidate =
            { Project = TaskWorkspace.candidateProject context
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

    let private runCheck
        (context: TaskWorkspaceContext)
        (check: EvalCheck)
        (cancellation: CancellationToken)
        : TaskValidation =
        let started = DateTimeOffset.Now

        let fail kind summary : TaskValidation =
            { Kind = kind
              Command = ""
              ExitCode = -1
              Success = false
              Summary = summary
              OutputTail = ""
              Diagnostics = []
              DurationMs = int64 (DateTimeOffset.Now - started).TotalMilliseconds }

        let pass kind summary : TaskValidation =
            { Kind = kind
              Command = ""
              ExitCode = 0
              Success = true
              Summary = summary
              OutputTail = ""
              Diagnostics = []
              DurationMs = int64 (DateTimeOffset.Now - started).TotalMilliseconds }

        try
            match check.Kind with
            | "design_valid" ->
                match check.Path with
                | None -> fail "design_valid" "Falta path."
                | Some path ->
                    DesignerSerializer.load (Path.Combine(context.Root, path))
                    |> Result.map (fun _ -> pass "design_valid" path)
                    |> Result.defaultWith (fun error -> fail "design_valid" error)
            | "design_property" ->
                match check.Path, check.Node, check.Key, check.Value with
                | Some path, Some nodeId, Some key, Some expected ->
                    DesignerSerializer.load (Path.Combine(context.Root, path))
                    |> Result.bind (fun root ->
                        match DesignerNode.findById nodeId root with
                        | None -> Error("Nodo inexistente: " + nodeId)
                        | Some node ->
                            match Map.tryFind key node.Properties with
                            | Some value when value = expected -> Ok()
                            | Some value -> Error(sprintf "%s.%s = %s, esperado %s" nodeId key value expected)
                            | None -> Error(sprintf "%s no tiene %s" nodeId key))
                    |> Result.map (fun () -> pass "design_property" (nodeId + "." + key))
                    |> Result.defaultWith (fun error -> fail "design_property" error)
                | _ -> fail "design_property" "Falta path, node, key o value."
            | "file_contains" ->
                match check.Path, check.Text with
                | Some path, Some text ->
                    let full = Path.Combine(context.Root, path)

                    if
                        File.Exists full
                        && File.ReadAllText(full).Contains(text, StringComparison.Ordinal)
                    then
                        pass "file_contains" path
                    else
                        fail "file_contains" (path + " no contiene " + text)
                | _ -> fail "file_contains" "Falta path o text."
            | "build" ->
                let result = TaskValidationRunner.build context cancellation
                { result with Kind = "build" }
            | "test" ->
                let testProject =
                    TaskWorkspace.testProjectPath context ""
                    |> Result.defaultValue context.ProjectFile

                let result = TaskValidationRunner.test context testProject cancellation
                { result with Kind = "test" }
            | "inspect_contains" ->
                match check.Name with
                | None -> fail "inspect_contains" "Falta name."
                | Some name ->
                    AppInspection.run (TaskWorkspace.candidateProject context) None None None
                    |> Result.bind (fun report ->
                        use document = JsonDocument.Parse(report.ToJsonString())

                        let rec contains (node: JsonElement) =
                            (node.TryGetProperty "name"
                             |> function
                                 | true, value when value.ValueKind = JsonValueKind.String -> value.GetString() = name
                                 | _ -> false)
                            || (node.TryGetProperty "children"
                                |> function
                                    | true, children when children.ValueKind = JsonValueKind.Array ->
                                        children.EnumerateArray() |> Seq.exists contains
                                    | _ -> false)

                        if contains (document.RootElement.GetProperty "semantic") then
                            Ok()
                        else
                            Error("El árbol semántico no contiene " + name))
                    |> Result.map (fun () -> pass "inspect_contains" name)
                    |> Result.defaultWith (fun error -> fail "inspect_contains" error)
            | "diff_scope" ->
                TaskWorkspace.changedFiles context
                |> Result.bind (fun files ->
                    let unexpected =
                        files |> List.filter (fun file -> not (check.Paths |> List.contains file))

                    if unexpected.IsEmpty then
                        Ok(pass "diff_scope" (String.concat ", " files))
                    else
                        Error("Archivos fuera del scope: " + String.concat ", " unexpected))
                |> Result.defaultWith (fun error -> fail "diff_scope" error)
            | unknown -> fail unknown "Check desconocido."
        with error ->
            fail check.Kind error.Message

    let run (manifestPath: string) (fake: bool) (model: string) (outputPath: string) =
        try
            let manifestPath = Path.GetFullPath manifestPath
            let repository = Path.GetDirectoryName(Path.GetDirectoryName manifestPath)
            let tasks = readManifest manifestPath
            use cancellation = new CancellationTokenSource(TimeSpan.FromMinutes 30.0)
            let mutable passed = 0
            let results = JsonArray()

            for manifest in tasks do
                let workspace = Path.GetFullPath(Path.Combine(repository, manifest.Workspace))

                match TaskWorkspace.create WorktreeTask workspace manifest.Title CancellationToken.None with
                | Error error ->
                    Console.Error.WriteLine(sprintf "[%s] no se pudo crear el worktree: %s" manifest.Id error)
                | Ok context ->
                    try
                        let providerResult =
                            if fake then
                                Ok
                                    { Provider = ScriptedProvider(manifest.Script) :> IAiProvider
                                      ProviderId = "eval-fake"
                                      Model = "fake"
                                      BaseUrl = ""
                                      Dispose = ignore }
                            else
                                AiRuntime.resolve (Some model)

                        match providerResult with
                        | Error error -> Console.Error.WriteLine(sprintf "[%s] proveedor: %s" manifest.Id error)
                        | Ok resolved ->
                            try
                                let task = taskFor context workspace manifest resolved.Model

                                let result =
                                    TaskRunner.run
                                        task
                                        resolved.Provider
                                        context.ProjectFile
                                        ""
                                        TaskLimits.defaults
                                        (fun event ->
                                            match event with
                                            | TaskActivity text -> Console.WriteLine("  · " + text)
                                            | TaskValidationReady validation ->
                                                Console.WriteLine(
                                                    sprintf "  · %s: %s" validation.Kind validation.Summary
                                                )
                                            | _ -> ())
                                        CancellationToken.None
                                    |> fun work -> work.GetAwaiter().GetResult()

                                let checks =
                                    manifest.Checks
                                    |> List.map (fun check -> runCheck context check cancellation.Token)

                                let allChecks = checks |> List.map (fun item -> item.Success) |> List.forall id

                                let completed =
                                    result |> Result.map (fun run -> run.Completed) |> Result.defaultValue false

                                let success = allChecks && completed

                                if success then
                                    passed <- passed + 1

                                let checksJson = JsonArray()

                                for check in checks do
                                    let item = JsonObject()
                                    item["kind"] <- JsonValue.Create check.Kind
                                    item["success"] <- JsonValue.Create check.Success
                                    item["summary"] <- JsonValue.Create check.Summary
                                    checksJson.Add item |> ignore

                                let item = JsonObject()
                                item["id"] <- JsonValue.Create manifest.Id
                                item["success"] <- JsonValue.Create success
                                item["completed"] <- JsonValue.Create completed
                                item["checks"] <- checksJson
                                results.Add item |> ignore

                                Console.WriteLine(
                                    sprintf
                                        "[%s] %s (%d checks)"
                                        manifest.Id
                                        (if success then "OK" else "FALLÓ")
                                        checks.Length
                                )
                            finally
                                resolved.Dispose()
                    finally
                        TaskWorkspace.cleanup context |> ignore

            let root = JsonObject()
            root["suite"] <- JsonValue.Create "ai-loop"
            root["fake"] <- JsonValue.Create fake
            root["model"] <- JsonValue.Create model
            root["passed"] <- JsonValue.Create passed
            root["total"] <- JsonValue.Create tasks.Length
            root["tasks"] <- results

            match Path.GetDirectoryName(Path.GetFullPath outputPath) with
            | null -> ()
            | directory -> Directory.CreateDirectory directory |> ignore

            File.WriteAllText(outputPath, root.ToJsonString(JsonSerializerOptions(WriteIndented = true)))
            if passed = tasks.Length then 0 else 1
        with error ->
            Console.Error.WriteLine error.Message
            1
