namespace Fenix.Ai

open System
open System.Collections
open System.Collections.Generic
open System.Diagnostics
open System.IO
open System.Security.Cryptography
open System.Text
open System.Threading
open System.Threading.Tasks

type AgentCapability =
    | StreamsOutput
    | EditsWorkspace
    | ModelSelection
    | MachineReadableOutput
    | ResumeSession

type CredentialOwnership = | ExternalTool

type AgentTask =
    { Workspace: string
      Prompt: string
      Model: string option }

module AgentTask =
    let create workspace prompt =
        { Workspace = workspace
          Prompt = prompt
          Model = None }

type AgentAdapter =
    { Id: string
      DisplayName: string
      Executable: string
      Capabilities: Set<AgentCapability>
      Credentials: CredentialOwnership
      Arguments: AgentTask -> string list }

type AgentLaunch =
    { Executable: string
      Arguments: string list
      WorkingDirectory: string }

type AgentInstallation =
    { Adapter: AgentAdapter
      ExecutablePath: string }

type AgentOutput =
    | StandardOutput of string
    | StandardError of string

module AgentOutput =
    let text output =
        match output with
        | StandardOutput value
        | StandardError value -> value

type AgentRunStatus =
    | Exited of int
    | Cancelled
    | TimedOut
    | StartFailed of string

module AgentRunStatus =
    let exitCode status =
        match status with
        | Exited code -> Some code
        | Cancelled
        | TimedOut
        | StartFailed _ -> None

    let succeeded status =
        match status with
        | Exited 0 -> true
        | Exited _
        | Cancelled
        | TimedOut
        | StartFailed _ -> false

type FileChangeKind =
    | Added
    | Modified
    | Deleted

type FileChange =
    { Path: string
      Kind: FileChangeKind
      Diff: string
      IsBinary: bool }

type GitStatusEntry =
    { IndexStatus: char
      WorkTreeStatus: char
      Path: string
      OriginalPath: string option }

type WorkspaceFile =
    { Path: string
      Length: int64
      Hash: string
      Content: string option
      IsBinary: bool }

type WorkspaceSnapshot =
    { Root: string
      Files: Map<string, WorkspaceFile> }

type AgentRunOptions =
    { Workspace: string
      Prompt: string
      Model: string option
      Timeout: TimeSpan option
      OnOutput: AgentOutput -> unit }

module AgentRunOptions =
    let create workspace prompt =
        { Workspace = workspace
          Prompt = prompt
          Model = None
          Timeout = None
          OnOutput = ignore }

type AgentRunResult =
    { AdapterId: string
      Status: AgentRunStatus
      Output: AgentOutput list
      Duration: TimeSpan
      Changes: FileChange list
      GitStatus: GitStatusEntry list
      Workspace: string }

module AgentAdapter =
    let command (adapter: AgentAdapter) (task: AgentTask) =
        adapter.Executable :: adapter.Arguments task

    let launch executable (adapter: AgentAdapter) (task: AgentTask) =
        { Executable = executable
          Arguments = adapter.Arguments task
          WorkingDirectory = task.Workspace }

module AgentAdapters =
    let private modelArguments flag model =
        match model with
        | Some value -> [ flag; value ]
        | None -> []

    let codex =
        { Id = "codex"
          DisplayName = "Codex CLI"
          Executable = "codex"
          Capabilities =
            set
                [ StreamsOutput
                  EditsWorkspace
                  ModelSelection
                  MachineReadableOutput
                  ResumeSession ]
          Credentials = ExternalTool
          Arguments =
            fun task ->
                [ "exec"; "--sandbox"; "workspace-write"; "--skip-git-repo-check" ]
                @ modelArguments "--model" task.Model
                @ [ task.Prompt ] }

    let opencode =
        { Id = "opencode"
          DisplayName = "opencode"
          Executable = "opencode"
          Capabilities = set [ StreamsOutput; EditsWorkspace; ModelSelection; ResumeSession ]
          Credentials = ExternalTool
          Arguments = fun task -> [ "run" ] @ modelArguments "--model" task.Model @ [ task.Prompt ] }

    let claudeCode =
        { Id = "claude"
          DisplayName = "Claude Code"
          Executable = "claude"
          Capabilities =
            set
                [ StreamsOutput
                  EditsWorkspace
                  ModelSelection
                  MachineReadableOutput
                  ResumeSession ]
          Credentials = ExternalTool
          Arguments =
            fun task ->
                [ "-p"
                  task.Prompt
                  "--output-format"
                  "stream-json"
                  "--verbose"
                  "--permission-mode"
                  "acceptEdits" ]
                @ modelArguments "--model" task.Model }

    let gemini =
        { Id = "gemini"
          DisplayName = "Gemini CLI"
          Executable = "gemini"
          Capabilities = set [ StreamsOutput; EditsWorkspace; ModelSelection ]
          Credentials = ExternalTool
          Arguments = fun task -> [ "-p"; task.Prompt; "--yolo" ] @ modelArguments "--model" task.Model }

    let all = [ codex; opencode; claudeCode; gemini ]

    let tryFind id =
        all |> List.tryFind (fun adapter -> adapter.Id = id)

    let find id =
        match tryFind id with
        | Some adapter -> Ok adapter
        | None ->
            let known = all |> List.map (fun adapter -> adapter.Id) |> String.concat ", "
            Error(sprintf "Unknown agent adapter '%s'. Known adapters: %s" id known)

    let private environmentValue (environment: Map<string, string>) name : string option =
        environment
        |> Map.toSeq
        |> Seq.tryPick (fun (key, value) ->
            if String.Equals(key, name, StringComparison.OrdinalIgnoreCase) then
                Some value
            else
                None)

    let private executableExtensions (environment: Map<string, string>) =
        if OperatingSystem.IsWindows() then
            match environmentValue environment "PATHEXT" with
            | Some value -> value.Split(';', StringSplitOptions.RemoveEmptyEntries) |> Array.toList
            | None -> [ ".COM"; ".EXE"; ".BAT"; ".CMD" ]
        else
            [ "" ]

    let private pathDirectories (environment: Map<string, string>) =
        match environmentValue environment "PATH" with
        | Some value ->
            value.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            |> Array.toList
        | None -> []

    let isExecutableFile path =
        try
            if not (File.Exists path) then
                false
            elif OperatingSystem.IsWindows() then
                true
            else
                let mode = File.GetUnixFileMode path

                (mode
                 &&& (UnixFileMode.UserExecute
                      ||| UnixFileMode.GroupExecute
                      ||| UnixFileMode.OtherExecute))
                <> UnixFileMode.None
        with _ ->
            false

    let findExecutable isExecutable directories extensions executable =
        directories
        |> List.tryPick (fun directory ->
            extensions
            |> List.tryPick (fun extension ->
                let candidate = Path.Combine(directory, executable + extension)

                if isExecutable candidate then Some candidate else None))

    let detectIn (environment: Map<string, string>) =
        let directories = pathDirectories environment
        let extensions = executableExtensions environment

        all
        |> List.choose (fun adapter ->
            findExecutable isExecutableFile directories extensions adapter.Executable
            |> Option.map (fun path ->
                { Adapter = adapter
                  ExecutablePath = path }))

    let detect () =
        let environment =
            Environment.GetEnvironmentVariables()
            |> Seq.cast<DictionaryEntry>
            |> Seq.map (fun entry -> string entry.Key, string entry.Value)
            |> Map.ofSeq

        detectIn environment

module UnifiedDiff =
    let private splitLines (value: string) =
        let normalized = value.Replace("\r\n", "\n").Replace('\r', '\n')
        let parts = normalized.Split('\n')

        if parts.Length > 0 && parts.[parts.Length - 1] = "" then
            parts.[0 .. parts.Length - 2]
        else
            parts

    type private Operation =
        | Keep of string
        | Remove of string
        | Add of string

    let private operations (oldLines: string[]) (newLines: string[]) =
        let oldCount = oldLines.Length
        let newCount = newLines.Length
        let common = Array2D.zeroCreate<int> (oldCount + 1) (newCount + 1)

        for i in oldCount - 1 .. -1 .. 0 do
            for j in newCount - 1 .. -1 .. 0 do
                if oldLines.[i] = newLines.[j] then
                    common.[i, j] <- common.[i + 1, j + 1] + 1
                else
                    common.[i, j] <- max common.[i + 1, j] common.[i, j + 1]

        let result = ResizeArray<Operation>()
        let mutable i = 0
        let mutable j = 0

        while i < oldCount && j < newCount do
            if oldLines.[i] = newLines.[j] then
                result.Add(Keep oldLines.[i])
                i <- i + 1
                j <- j + 1
            elif common.[i + 1, j] >= common.[i, j + 1] then
                result.Add(Remove oldLines.[i])
                i <- i + 1
            else
                result.Add(Add newLines.[j])
                j <- j + 1

        while i < oldCount do
            result.Add(Remove oldLines.[i])
            i <- i + 1

        while j < newCount do
            result.Add(Add newLines.[j])
            j <- j + 1

        List.ofSeq result

    let private isChange operation =
        match operation with
        | Keep _ -> false
        | Remove _
        | Add _ -> true

    let private renderHunks beforeLabel afterLabel (changes: Operation list) =
        let items = List.toArray changes

        let changed =
            items
            |> Array.indexed
            |> Array.filter (fun (_, operation) -> isChange operation)
            |> Array.map fst

        if changed.Length = 0 then
            ""
        else
            let context = 3
            let groups = ResizeArray<int * int>()
            let mutable first = changed.[0]
            let mutable last = changed.[0]

            for index in changed |> Array.skip 1 do
                if index - last <= context * 2 + 1 then
                    last <- index
                else
                    groups.Add(first, last)
                    first <- index
                    last <- index

            groups.Add(first, last)

            let builder = StringBuilder()
            builder.AppendLine(sprintf "--- %s" beforeLabel) |> ignore
            builder.AppendLine(sprintf "+++ %s" afterLabel) |> ignore

            for groupFirst, groupLast in groups do
                let fromIndex = max 0 (groupFirst - context)
                let toIndex = min (items.Length - 1) (groupLast + context)
                let mutable oldLine = 1
                let mutable newLine = 1

                for index in 0 .. fromIndex - 1 do
                    match items.[index] with
                    | Keep _ ->
                        oldLine <- oldLine + 1
                        newLine <- newLine + 1
                    | Remove _ -> oldLine <- oldLine + 1
                    | Add _ -> newLine <- newLine + 1

                let mutable oldCount = 0
                let mutable newCount = 0

                for index in fromIndex..toIndex do
                    match items.[index] with
                    | Keep _ ->
                        oldCount <- oldCount + 1
                        newCount <- newCount + 1
                    | Remove _ -> oldCount <- oldCount + 1
                    | Add _ -> newCount <- newCount + 1

                let range start count =
                    if count = 0 then
                        sprintf "%d,0" (start - 1)
                    else
                        sprintf "%d,%d" start count

                builder.AppendLine(sprintf "@@ -%s +%s @@" (range oldLine oldCount) (range newLine newCount))
                |> ignore

                for index in fromIndex..toIndex do
                    let prefix, text =
                        match items.[index] with
                        | Keep value -> " ", value
                        | Remove value -> "-", value
                        | Add value -> "+", value

                    builder.AppendLine(prefix + text) |> ignore

            builder.ToString().TrimEnd('\n')

    let render path before after =
        match before, after with
        | None, None -> ""
        | Some oldText, Some newText when oldText = newText -> ""
        | _ ->
            let oldLines = before |> Option.map splitLines |> Option.defaultValue [||]
            let newLines = after |> Option.map splitLines |> Option.defaultValue [||]
            let beforeLabel = if before.IsSome then sprintf "a/%s" path else "/dev/null"
            let afterLabel = if after.IsSome then sprintf "b/%s" path else "/dev/null"
            renderHunks beforeLabel afterLabel (operations oldLines newLines)

module WorkspaceSnapshot =
    let private ignoredDirectories =
        set [ ".git"; ".vs"; ".idea"; "bin"; "obj"; "node_modules" ]

    let private maxContentBytes = 1_000_000L

    let rec private walk directory =
        seq {
            let files =
                try
                    Directory.EnumerateFiles directory |> Seq.toList
                with _ ->
                    []

            for file in files do
                yield file

            let directories =
                try
                    Directory.EnumerateDirectories directory |> Seq.toList
                with _ ->
                    []

            for child in directories do
                if not (Set.contains (Path.GetFileName child) ignoredDirectories) then
                    let attributes =
                        try
                            File.GetAttributes child
                        with _ ->
                            FileAttributes.Directory

                    if (attributes &&& FileAttributes.ReparsePoint) = FileAttributes.None then
                        yield! walk child
        }

    let private snapshotFile root path =
        try
            let info = FileInfo path
            use stream = info.OpenRead()
            use sha = SHA256.Create()

            let contentBuffer =
                if info.Length <= maxContentBytes then
                    Some(new MemoryStream())
                else
                    None

            let buffer = Array.zeroCreate<byte> 8192
            let mutable total = 0L
            let mutable binary = false
            let mutable finished = false

            while not finished do
                let read = stream.Read(buffer, 0, buffer.Length)

                if read <= 0 then
                    finished <- true
                else
                    sha.TransformBlock(buffer, 0, read, null, 0) |> ignore
                    total <- total + int64 read
                    contentBuffer |> Option.iter (fun target -> target.Write(buffer, 0, read))

                    if not binary && Array.exists ((=) 0uy) (Array.sub buffer 0 read) then
                        binary <- true

            sha.TransformFinalBlock(Array.empty<byte>, 0, 0) |> ignore

            let content =
                match contentBuffer with
                | Some target when not binary ->
                    target.Position <- 0L
                    use reader = new StreamReader(target, Encoding.UTF8, true)
                    Some(reader.ReadToEnd())
                | Some target ->
                    target.Dispose()
                    None
                | None -> None

            Some
                { Path = Path.GetRelativePath(root, path).Replace('\\', '/')
                  Length = total
                  Hash = sha.Hash |> Convert.ToHexString
                  Content = content
                  IsBinary = binary }
        with _ ->
            None

    let capture root =
        let fullRoot = Path.GetFullPath root

        let files =
            if Directory.Exists fullRoot then
                walk fullRoot
                |> Seq.choose (snapshotFile fullRoot)
                |> Seq.fold (fun map file -> Map.add file.Path file map) Map.empty
            else
                Map.empty

        { Root = fullRoot; Files = files }

module WorkspaceDiff =
    let compare (before: WorkspaceSnapshot) (after: WorkspaceSnapshot) =
        let paths =
            Set.union (before.Files |> Map.keys |> Set.ofSeq) (after.Files |> Map.keys |> Set.ofSeq)

        paths
        |> Set.toList
        |> List.sort
        |> List.choose (fun path ->
            match Map.tryFind path before.Files, Map.tryFind path after.Files with
            | None, None -> None
            | Some oldFile, None ->
                Some
                    { Path = path
                      Kind = Deleted
                      Diff = UnifiedDiff.render path oldFile.Content None
                      IsBinary = oldFile.IsBinary }
            | None, Some newFile ->
                Some
                    { Path = path
                      Kind = Added
                      Diff = UnifiedDiff.render path None newFile.Content
                      IsBinary = newFile.IsBinary }
            | Some oldFile, Some newFile when oldFile.Hash <> newFile.Hash ->
                let binary = oldFile.IsBinary || newFile.IsBinary

                let diff =
                    if binary then
                        sprintf "Binary file changed: %s" path
                    elif oldFile.Content.IsNone || newFile.Content.IsNone then
                        sprintf "Large file changed: %s" path
                    else
                        UnifiedDiff.render path oldFile.Content newFile.Content

                Some
                    { Path = path
                      Kind = Modified
                      Diff = diff
                      IsBinary = binary }
            | Some _, Some _ -> None)

module GitWorkspace =
    let parsePorcelain (output: string) =
        output.Split('\n', StringSplitOptions.RemoveEmptyEntries)
        |> Array.toList
        |> List.choose (fun line ->
            let line = line.TrimEnd('\r')

            if line.Length < 4 then
                None
            else
                let pathPart = line.Substring(3)

                let original, path =
                    match pathPart.Split([| " -> " |], 2, StringSplitOptions.None) with
                    | [| original; current |] -> Some original, current
                    | _ -> None, pathPart

                Some
                    { IndexStatus = line.[0]
                      WorkTreeStatus = line.[1]
                      Path = path
                      OriginalPath = original })

    let private run workspace arguments =
        try
            let info = ProcessStartInfo("git")
            info.ArgumentList.Add("-C")
            info.ArgumentList.Add(workspace)

            for argument in arguments do
                info.ArgumentList.Add(argument)

            info.RedirectStandardOutput <- true
            info.RedirectStandardError <- true
            info.UseShellExecute <- false
            info.CreateNoWindow <- true
            use child = new Process(StartInfo = info)

            if child.Start() then
                let stdout = child.StandardOutput.ReadToEndAsync()
                let stderr = child.StandardError.ReadToEndAsync()

                if child.WaitForExit(10000) then
                    let output = stdout.GetAwaiter().GetResult()
                    let errors = stderr.GetAwaiter().GetResult()

                    if child.ExitCode = 0 then
                        Ok output
                    elif String.IsNullOrWhiteSpace errors then
                        Error(sprintf "git exited with %d" child.ExitCode)
                    else
                        Error(errors.Trim())
                else
                    child.Kill(true)
                    Error "git timed out"
            else
                Error "git did not start"
        with error ->
            Error error.Message

    let isRepository workspace =
        let marker = Path.Combine(workspace, ".git")
        Directory.Exists marker || File.Exists marker

    let status workspace =
        if isRepository workspace then
            run workspace [ "status"; "--porcelain" ] |> Result.map parsePorcelain
        else
            Ok []

    let tryStatus workspace =
        match status workspace with
        | Ok entries -> entries
        | Error _ -> []

    let introduced (before: GitStatusEntry list) (after: GitStatusEntry list) =
        let key (entry: GitStatusEntry) =
            entry.Path, entry.IndexStatus, entry.WorkTreeStatus

        let existing = before |> List.map key |> Set.ofList
        after |> List.filter (fun entry -> not (Set.contains (key entry) existing))

module AgentProcess =
    let private pump (reader: StreamReader) stream (emit: AgentOutput -> unit) (ct: CancellationToken) =
        task {
            try
                let mutable reading = true

                while reading do
                    let! line = reader.ReadLineAsync(ct).AsTask()

                    if isNull line then reading <- false else emit (stream line)
            with :? OperationCanceledException ->
                ()
        }

    let run (launch: AgentLaunch) (timeout: TimeSpan option) (onOutput: AgentOutput -> unit) (ct: CancellationToken) =
        task {
            let output = ResizeArray<AgentOutput>()
            let gate = obj ()

            let emit line =
                lock gate (fun () -> output.Add line)
                onOutput line

            let info = ProcessStartInfo(launch.Executable)

            for argument in launch.Arguments do
                info.ArgumentList.Add(argument)

            info.WorkingDirectory <- launch.WorkingDirectory
            info.UseShellExecute <- false
            info.RedirectStandardOutput <- true
            info.RedirectStandardError <- true
            info.CreateNoWindow <- true
            use child = new Process(StartInfo = info)

            let started =
                try
                    child.Start()
                with error ->
                    emit (StandardError error.Message)
                    false

            if not started then
                return StartFailed "The agent executable could not be started.", List.ofSeq output
            else
                use linked = CancellationTokenSource.CreateLinkedTokenSource ct
                timeout |> Option.iter linked.CancelAfter
                let stdout = pump child.StandardOutput StandardOutput emit linked.Token
                let stderr = pump child.StandardError StandardError emit linked.Token
                let mutable interrupted = false

                try
                    do! child.WaitForExitAsync(linked.Token)
                with :? OperationCanceledException ->
                    interrupted <- true

                    try
                        child.Kill(true)
                    with _ ->
                        ()

                do! Task.WhenAll [ stdout :> Task; stderr :> Task ]

                if interrupted then
                    try
                        child.WaitForExit()
                    with _ ->
                        ()

                let status =
                    if interrupted then
                        if ct.IsCancellationRequested then Cancelled
                        elif timeout.IsSome then TimedOut
                        else Cancelled
                    else
                        Exited child.ExitCode

                return status, List.ofSeq output
        }

module AgentRunner =
    let run (installation: AgentInstallation) (options: AgentRunOptions) (ct: CancellationToken) =
        task {
            if not (Directory.Exists options.Workspace) then
                return
                    { AdapterId = installation.Adapter.Id
                      Status = StartFailed(sprintf "Workspace does not exist: %s" options.Workspace)
                      Output = []
                      Duration = TimeSpan.Zero
                      Changes = []
                      GitStatus = []
                      Workspace = options.Workspace }
            else
                let agentTask =
                    { Workspace = options.Workspace
                      Prompt = options.Prompt
                      Model = options.Model }

                let launch =
                    AgentAdapter.launch installation.ExecutablePath installation.Adapter agentTask

                let before = WorkspaceSnapshot.capture options.Workspace
                let gitBefore = GitWorkspace.tryStatus options.Workspace
                let stopwatch = Stopwatch.StartNew()
                let! status, output = AgentProcess.run launch options.Timeout options.OnOutput ct
                stopwatch.Stop()
                let after = WorkspaceSnapshot.capture options.Workspace
                let gitAfter = GitWorkspace.tryStatus options.Workspace

                return
                    { AdapterId = installation.Adapter.Id
                      Status = status
                      Output = output
                      Duration = stopwatch.Elapsed
                      Changes = WorkspaceDiff.compare before after
                      GitStatus = GitWorkspace.introduced gitBefore gitAfter
                      Workspace = Path.GetFullPath options.Workspace }
        }
