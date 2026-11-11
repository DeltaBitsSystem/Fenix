namespace Fenix.IDE

open System
open System.IO
open System.Security.Cryptography
open System.Text
open System.Text.Json
open Fenix.Ai

[<CLIMutable>]
type StoredPatch =
    { Id: string
      Path: string
      Original: string
      Content: string
      Reason: string
      Applied: bool }

[<CLIMutable>]
type StoredMessage = { Role: string; Text: string }

[<CLIMutable>]
type StoredDiagnostic =
    { File: string
      Line: int
      Column: int
      Severity: string
      Code: string
      Message: string }

[<CLIMutable>]
type StoredValidation =
    { Kind: string
      Command: string
      ExitCode: int
      Success: bool
      Summary: string
      OutputTail: string
      Diagnostics: StoredDiagnostic[]
      DurationMs: int64 }

[<CLIMutable>]
type StoredCandidate =
    { Project: string
      Arguments: string[]
      Running: bool
      LastExitCode: int
      Evidence: string[] }

[<CLIMutable>]
type StoredTask =
    { Id: string
      Title: string
      Objective: string
      Acceptance: string
      Model: string
      Mode: string
      Status: string
      Workspace: string
      RepositoryRoot: string
      ProjectRelative: string
      TaskRoot: string
      Branch: string
      BaseRef: string
      Candidate: StoredCandidate
      CreatedAt: string
      UpdatedAt: string
      Transcript: string
      Activity: string[]
      Messages: StoredMessage[]
      Patches: StoredPatch[]
      Validations: StoredValidation[]
      Evidence: string[]
      Rounds: int
      InputTokens: int
      OutputTokens: int
      DurationMs: int64
      Error: string }

[<CLIMutable>]
type StoredTaskFile =
    { Version: int
      Workspace: string
      Tasks: StoredTask[] }

module TaskStore =
    let private version = 1

    let private pathFor (workspace: string) =
        let hash =
            SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath workspace))
            |> Array.map (fun byte -> byte.ToString("x2"))
            |> String.concat ""

        let root =
            match Environment.GetEnvironmentVariable "FENIX_TASK_STORE" with
            | null
            | "" ->
                Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "fenix",
                    "studio"
                )
            | value -> value

        Path.Combine(root, "tasks", hash.Substring(0, 16) + ".json")

    let private storedCandidate (candidate: TaskCandidate) =
        { Project = candidate.Project
          Arguments = candidate.Arguments |> List.toArray
          Running = false
          LastExitCode = defaultArg candidate.LastExitCode -1
          Evidence = candidate.Evidence |> List.toArray }

    let private storedTask (task: StudioTask) =
        { Id = task.Id.ToString("D")
          Title = task.Title
          Objective = task.Objective
          Acceptance = task.Acceptance
          Model = task.Model
          Mode = TaskTypes.modeToText task.Mode
          Status = TaskTypes.statusToText task.Status
          Workspace = task.Workspace
          RepositoryRoot = task.RepositoryRoot
          ProjectRelative = task.ProjectRelative
          TaskRoot = task.TaskRoot
          Branch = task.Branch
          BaseRef = task.BaseRef
          Candidate = storedCandidate task.Candidate
          CreatedAt = task.CreatedAt.ToString("O")
          UpdatedAt = task.UpdatedAt.ToString("O")
          Transcript = task.Transcript
          Activity = task.Activity |> List.toArray
          Messages =
            task.Messages
            |> List.filter (fun message -> message.Role <> Role.Tool)
            |> List.map (fun message ->
                { Role =
                    match message.Role with
                    | Role.System -> "system"
                    | Role.User -> "user"
                    | Role.Assistant -> "assistant"
                    | Role.Tool -> "tool"
                  Text = ChatMessage.text message })
            |> List.toArray
          Patches =
            task.Patches
            |> List.map (fun patch ->
                { Id = patch.Id.ToString("D")
                  Path = patch.Path
                  Original = defaultArg patch.Original ""
                  Content = patch.Content
                  Reason = patch.Reason
                  Applied = patch.Applied })
            |> List.toArray
          Validations =
            task.Validations
            |> List.map (fun validation ->
                { Kind = validation.Kind
                  Command = validation.Command
                  ExitCode = validation.ExitCode
                  Success = validation.Success
                  Summary = validation.Summary
                  OutputTail = validation.OutputTail
                  Diagnostics =
                    validation.Diagnostics
                    |> List.map (fun diagnostic ->
                        { File = diagnostic.File
                          Line = diagnostic.Line
                          Column = diagnostic.Column
                          Severity = diagnostic.Severity
                          Code = diagnostic.Code
                          Message = diagnostic.Message })
                    |> List.toArray
                  DurationMs = validation.DurationMs })
            |> List.toArray
          Evidence = task.Evidence |> List.toArray
          Rounds = task.Rounds
          InputTokens = task.InputTokens
          OutputTokens = task.OutputTokens
          DurationMs = task.DurationMs
          Error = defaultArg task.Error "" }

    let private taskOfStored (stored: StoredTask) : StudioTask =
        let parseDate (value: string) =
            match DateTimeOffset.TryParse value with
            | true, date -> date
            | _ -> DateTimeOffset.Now

        let candidate: StoredCandidate =
            if isNull (box stored.Candidate) then
                { Project = ""
                  Arguments = [||]
                  Running = false
                  LastExitCode = -1
                  Evidence = [||] }
            else
                stored.Candidate

        { Id =
            match Guid.TryParse stored.Id with
            | true, id -> id
            | _ -> Guid.NewGuid()
          Title = stored.Title
          Objective = stored.Objective
          Acceptance = stored.Acceptance
          Model =
            if String.IsNullOrWhiteSpace stored.Model then
                "deepseek-flash"
            else
                stored.Model
          Mode = TaskTypes.modeOfText stored.Mode
          Status = TaskTypes.statusOfText stored.Status
          Workspace = stored.Workspace
          RepositoryRoot = stored.RepositoryRoot
          ProjectRelative = stored.ProjectRelative
          TaskRoot = stored.TaskRoot
          Branch = stored.Branch
          BaseRef = stored.BaseRef
          Candidate =
            { Project = candidate.Project
              Arguments =
                if isNull candidate.Arguments then
                    []
                else
                    candidate.Arguments |> Array.toList
              Running = false
              LastExitCode =
                if candidate.LastExitCode >= 0 then
                    Some candidate.LastExitCode
                else
                    None
              Evidence =
                if isNull candidate.Evidence then
                    []
                else
                    candidate.Evidence |> Array.toList }
          CreatedAt = parseDate stored.CreatedAt
          UpdatedAt = parseDate stored.UpdatedAt
          Transcript = stored.Transcript
          Activity =
            if isNull stored.Activity then
                []
            else
                stored.Activity |> Array.toList
          Messages =
            if isNull stored.Messages then
                []
            else
                stored.Messages
                |> Array.toList
                |> List.choose (fun message ->
                    let role =
                        match message.Role with
                        | "system" -> Some Role.System
                        | "user" -> Some Role.User
                        | "assistant" -> Some Role.Assistant
                        | _ -> None

                    role
                    |> Option.map (fun role ->
                        { Role = role
                          Content = [ TextContent message.Text ] }))
          Patches =
            (if isNull stored.Patches then [||] else stored.Patches)
            |> Array.toList
            |> List.map (fun patch ->
                { Id =
                    match Guid.TryParse patch.Id with
                    | true, id -> id
                    | _ -> Guid.NewGuid()
                  Path = patch.Path
                  Original = if patch.Original = "" then None else Some patch.Original
                  Content = patch.Content
                  Reason = patch.Reason
                  Applied = patch.Applied })
          Validations =
            (if isNull stored.Validations then
                 [||]
             else
                 stored.Validations)
            |> Array.toList
            |> List.map (fun validation ->
                { Kind = validation.Kind
                  Command = validation.Command
                  ExitCode = validation.ExitCode
                  Success = validation.Success
                  Summary = validation.Summary
                  OutputTail = validation.OutputTail
                  Diagnostics =
                    (if isNull validation.Diagnostics then
                         [||]
                     else
                         validation.Diagnostics)
                    |> Array.toList
                    |> List.map (fun diagnostic ->
                        { File = diagnostic.File
                          Line = diagnostic.Line
                          Column = diagnostic.Column
                          Severity = diagnostic.Severity
                          Code = diagnostic.Code
                          Message = diagnostic.Message })
                  DurationMs = validation.DurationMs })
          Evidence =
            if isNull stored.Evidence then
                []
            else
                stored.Evidence |> Array.toList
          Rounds = stored.Rounds
          InputTokens = stored.InputTokens
          OutputTokens = stored.OutputTokens
          DurationMs = stored.DurationMs
          Error =
            if String.IsNullOrWhiteSpace stored.Error then
                None
            else
                Some stored.Error }

    let private jsonOptions = JsonSerializerOptions(WriteIndented = true)

    let loadAt (path: string) =
        if not (File.Exists path) then
            []
        else
            try
                let file =
                    JsonSerializer.Deserialize<StoredTaskFile>(File.ReadAllText path, jsonOptions)

                if isNull (box file) || file.Version <> version then []
                else if isNull file.Tasks then []
                else file.Tasks |> Array.toList |> List.map taskOfStored
            with _ ->
                []

    let saveAt (path: string) (workspace: string) (tasks: StudioTask list) =
        try
            Directory.CreateDirectory(Path.GetDirectoryName path) |> ignore

            let file =
                { Version = version
                  Workspace = Path.GetFullPath workspace
                  Tasks = tasks |> List.truncate 30 |> List.map storedTask |> List.toArray }

            let json = JsonSerializer.Serialize(file, jsonOptions)
            let temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp"

            try
                File.WriteAllText(temporary, json, UTF8Encoding(false))
                File.Move(temporary, path, true)
                Ok()
            finally
                if File.Exists temporary then
                    File.Delete temporary
        with error ->
            Error error.Message

    let load (workspace: string) = loadAt (pathFor workspace)

    let save (workspace: string) (tasks: StudioTask list) =
        saveAt (pathFor workspace) workspace tasks
