namespace Fenix.IDE

open System
open System.Collections.Concurrent
open System.IO
open System.Text.RegularExpressions
open System.Threading
open System.Threading.Tasks
open Fenix.Ai

module TaskRunner =
    let defaultReferenceRoot =
        match Environment.GetEnvironmentVariable "FENIX_TOOLKIT_ROOT" with
        | value when not (String.IsNullOrWhiteSpace value) && Directory.Exists value -> Some(Path.GetFullPath value)
        | _ ->
            let candidate = Path.GetFullPath(Path.Combine(__SOURCE_DIRECTORY__, "../.."))

            if Directory.Exists(Path.Combine(candidate, "src")) then
                Some candidate
            else
                None

    let contextOf (task: StudioTask) =
        { MainRoot = task.Workspace
          RepositoryRoot = task.RepositoryRoot
          Root = task.TaskRoot
          ProjectFile = Path.Combine(task.TaskRoot, task.ProjectRelative).Replace('\\', '/')
          ProjectRelative = task.ProjectRelative
          Branch = task.Branch
          BaseRef = task.BaseRef
          IsWorktree = task.Mode = WorktreeTask
          IsGit =
            task.RepositoryRoot <> ""
            && (Directory.Exists(Path.Combine(task.RepositoryRoot, ".git"))
                || File.Exists(Path.Combine(task.RepositoryRoot, ".git")))
          ReferenceRoot = defaultReferenceRoot
          CopyManifest = Map.empty }

    let private searchWorkspace (context: TaskWorkspaceContext) (query: string) =
        if String.IsNullOrWhiteSpace query then
            Error "La búsqueda no puede estar vacía."
        else
            try
                match StudioAi.files context.Root with
                | Error error -> Error error
                | Ok files ->
                    let matches = ResizeArray<string>()

                    for path in files do
                        if matches.Count < 80 then
                            match TaskWorkspace.readFile context path with
                            | Ok(Some content) ->
                                let lines = content.Replace("\r\n", "\n").Split('\n')

                                lines
                                |> Array.iteri (fun index line ->
                                    if
                                        matches.Count < 80 && line.Contains(query, StringComparison.OrdinalIgnoreCase)
                                    then
                                        matches.Add(sprintf "%s:%d: %s" path (index + 1) (line.Trim())))
                            | _ -> ()

                    Ok(String.concat "\n" matches)
            with error ->
                Error error.Message

    let run
        (task: StudioTask)
        (provider: IAiProvider)
        (testProject: string)
        (contextText: string)
        (limits: TaskLimits)
        (onEvent: TaskEvent -> unit)
        (cancellation: CancellationToken)
        : Task<Result<TaskRunResult, string>> =
        let context = contextOf task
        let projectDirectory = Path.GetDirectoryName context.ProjectFile
        let semantic = new FSharpSemantic(context.ProjectFile, context.Root)

        let applyWithInvalidation (apply: unit -> Result<unit, string>) =
            apply ()
            |> Result.map (fun () ->
                semantic.Invalidate()
                ())

        let host =
            { Root = context.Root
              Mode = task.Mode
              ReadFile =
                (fun path ->
                    match TaskWorkspace.readFile context path with
                    | Ok(Some content) -> Ok(Some content)
                    | Ok None -> TaskWorkspace.readReferenceFile context path
                    | Error _ -> TaskWorkspace.readReferenceFile context path)
              ListFiles = fun () -> StudioAi.files context.Root
              Search = fun query -> searchWorkspace context query
              ApplyPatch =
                (fun patch ->
                    applyWithInvalidation (fun () ->
                        TaskWorkspace.writeFile context patch.Path patch.Original patch.Content))
              ProposePatch = ignore
              DeleteFile =
                (fun path ->
                    if task.Mode = QuickEditTask then
                        Error "La edición rápida no borra archivos."
                    else
                        applyWithInvalidation (fun () -> TaskWorkspace.deleteFile context path))
              MoveFile =
                (fun path newPath ->
                    if task.Mode = QuickEditTask then
                        Error "La edición rápida no mueve archivos."
                    else
                        applyWithInvalidation (fun () -> TaskWorkspace.moveFile context path newPath))
              Build = fun token -> TaskValidationRunner.build context token
              Test = (fun filter token -> TaskValidationRunner.testWithFilter context testProject filter token)
              Status =
                (fun () ->
                    TaskWorkspace.changedFiles context
                    |> Result.map (function
                        | [] -> "Sin cambios."
                        | files -> String.concat "\n" files))
              Capture =
                (fun () ->
                    let candidate = TaskWorkspace.candidateProject context

                    if not (candidate.EndsWith("Fenix.IDE.fsproj", StringComparison.OrdinalIgnoreCase)) then
                        Error "La captura de UI solo está disponible cuando la candidata es Fenix Studio."
                    else
                        try
                            let output =
                                Path.Combine(
                                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                                    "fenix",
                                    "studio",
                                    "evidence",
                                    task.Id.ToString("N"),
                                    "agent-" + DateTime.Now.ToString("HHmmss") + ".ppm"
                                )

                            Directory.CreateDirectory(Path.GetDirectoryName output) |> ignore

                            let request =
                                LocalTools.request
                                    "dotnet"
                                    [ "run"
                                      "--project"
                                      candidate
                                      "--"
                                      "--capture-studio"
                                      output
                                      context.ProjectFile
                                      "code" ]
                                    (Path.GetDirectoryName candidate)

                            let result = ProcessRunner.run ignore CancellationToken.None request

                            if
                                result.ExitCode = 0
                                && result.Error.IsNone
                                && not result.Cancelled
                                && File.Exists output
                            then
                                Ok output
                            else
                                Error(
                                    "La captura falló.\n"
                                    + (result.Output |> List.map (fun line -> line.Text) |> String.concat "\n")
                                )
                        with error ->
                            Error error.Message)
              Format =
                (fun paths token ->
                    if task.Mode = QuickEditTask then
                        { Kind = "format"
                          Command = "dotnet fantomas"
                          ExitCode = -1
                          Success = false
                          Summary = "La edición rápida no escribe formato automáticamente; ejecutalo desde la toolbar."
                          OutputTail = ""
                          Diagnostics = []
                          DurationMs = 0L }
                    else
                        let full =
                            paths
                            |> List.map (fun path ->
                                if Path.IsPathRooted path then
                                    path
                                else
                                    Path.Combine(context.Root, path))
                            |> List.filter File.Exists

                        TaskValidationRunner.format context full token)
              Diff = fun () -> TaskWorkspace.diff context
              SemanticDiagnostics = fun token -> semantic.Diagnostics token
              SymbolInfo =
                (fun path line column token ->
                    semantic.SymbolInfo(path, line, column, token)
                    |> Result.map (fun symbol ->
                        let signature =
                            if String.IsNullOrWhiteSpace symbol.Signature then
                                ""
                            else
                                "\nTipo: " + symbol.Signature

                        sprintf
                            "%s\nNombre completo: %s\nClase: %s\nUbicación: %s:%d:%d%s"
                            symbol.Name
                            symbol.FullName
                            symbol.Kind
                            symbol.File
                            symbol.Line
                            symbol.Column
                            signature))
              References =
                (fun path line column token ->
                    semantic.References(path, line, column, token)
                    |> Result.map (fun references ->
                        if references.IsEmpty then
                            "Sin referencias."
                        else
                            references
                            |> List.map (fun reference ->
                                sprintf
                                    "%s:%d:%d  %s"
                                    reference.File
                                    reference.Line
                                    reference.Column
                                    reference.Preview)
                            |> String.concat "\n"
                            |> fun text ->
                                if text.Length > 16_000 then
                                    text.Substring(0, 16_000)
                                else
                                    text))
              Rename =
                (fun path line column newName token ->
                    if task.Mode = QuickEditTask then
                        Error "La edición rápida no renombra símbolos; usá el worktree."
                    else
                        semantic.Rename(path, line, column, newName, token)
                        |> Result.bind (fun edits ->
                            let applied = ResizeArray<SemanticEdit>()

                            try
                                for edit in edits do
                                    match
                                        TaskWorkspace.writeFile context edit.Path (Some edit.Original) edit.Content
                                    with
                                    | Ok() -> applied.Add edit
                                    | Error error -> failwith error

                                semantic.Invalidate()

                                edits
                                |> List.map (fun edit -> edit.Path)
                                |> String.concat ", "
                                |> fun files -> "Renombrado en: " + files
                                |> Ok
                            with error ->
                                for edit in applied |> Seq.rev do
                                    TaskWorkspace.writeFile context edit.Path (Some edit.Content) edit.Original
                                    |> ignore

                                Error("El renombrado se revirtió: " + error.Message)))
              SpawnSubagent =
                (fun prompt token ->
                    try
                        let request =
                            { ChatRequest.create
                                  task.Model
                                  [ ChatMessage.system
                                        "Sos un subagente de investigación de Fenix. No tenés herramientas y no podés editar archivos. Devolvé hallazgos concretos, riesgos y un plan breve."
                                    ChatMessage.user prompt ] with
                                MaxTokens = Some 3000 }

                        let events =
                            AiProvider.collect provider request token
                            |> fun work -> work.GetAwaiter().GetResult()

                        match
                            events
                            |> List.tryPick (function
                                | Failed error -> Some(AiError.message error)
                                | _ -> None)
                        with
                        | Some error -> Error error
                        | None ->
                            events
                            |> List.choose (function
                                | TextDelta value -> Some value
                                | _ -> None)
                            |> String.concat ""
                            |> Ok
                    with error ->
                        Error error.Message)
              CommandDefinitions =
                (fun () ->
                    Commands.Agent.definitions
                    |> List.map (fun tool ->
                        { Name = tool.Name
                          Description = tool.Description
                          ParametersSchema = tool.ParametersSchema }))
              ExecuteCommand =
                (fun name arguments ->
                    if task.Mode = QuickEditTask && name = "fenix_design_apply" then
                        Error
                            "La edición rápida no escribe diseños. Usá una tarea worktree para aplicar cambios de diseño."
                    else
                        Commands.Agent.execute
                            projectDirectory
                            (Map.ofList [ "project", (TaskWorkspace.candidateProject context: string) ])
                            name
                            arguments) }

        let designContext =
            try
                Directory.EnumerateFiles(projectDirectory, "*.fenix.json", SearchOption.TopDirectoryOnly)
                |> Seq.tryHead
                |> Option.map (fun path ->
                    let relative = Path.GetRelativePath(context.Root, path).Replace('\\', '/')

                    let projectRelative =
                        Path.GetRelativePath(projectDirectory, path).Replace('\\', '/')

                    "Documento de diseno: "
                    + projectRelative
                    + " (relativo al proyecto; en el workspace: "
                    + relative
                    + ")\nUsá fenix_design_schema y fenix_design_apply con la ruta relativa al proyecto. "
                    + "No modifiques el JSON con patches.")
            with _ ->
                None

        let referenceContext =
            match context.ReferenceRoot with
            | None -> None
            | Some root ->
                let files =
                    TaskWorkspace.listReferenceFiles context
                    |> List.truncate 80
                    |> String.concat "\n"

                Some(
                    "Raiz de referencia Fenix (solo lectura): "
                    + root
                    + "\nArchivos utiles:\n"
                    + files
                )

        let contextText =
            contextText
            + (designContext
               |> Option.map (fun value -> "\n" + value)
               |> Option.defaultValue "")
            + (referenceContext
               |> Option.map (fun value -> "\n" + value)
               |> Option.defaultValue "")

        let requireInspection = designContext.IsSome

        let request =
            { Model = task.Model
              Task = task
              History = task.Messages
              Context = contextText
              GoalMode = true
              MaxRounds = limits.MaxRounds
              MaxOutputTokens = limits.MaxOutputTokens
              MaxPatches = limits.MaxPatches
              RequireInspection = requireInspection }

        TaskRuntime.run provider request.Model host request onEvent cancellation

module TaskContext =
    let private symbolIndex (context: TaskWorkspaceContext) =
        try
            match StudioAi.files context.Root with
            | Error _ -> ""
            | Ok files ->
                let symbols = ResizeArray<string>()

                for path in files |> List.truncate 300 do
                    if symbols.Count < 300 then
                        match TaskWorkspace.readFile context path with
                        | Ok(Some content) ->
                            content.Replace("\r\n", "\n").Split('\n')
                            |> Array.iteri (fun index line ->
                                let trimmed = line.TrimStart()

                                if
                                    symbols.Count < 300
                                    && trimmed.Length <= 200
                                    && (trimmed.StartsWith "module "
                                        || trimmed.StartsWith "namespace "
                                        || trimmed.StartsWith "type "
                                        || trimmed.StartsWith "let "
                                        || trimmed.StartsWith "member "
                                        || trimmed.StartsWith "and ")
                                then
                                    symbols.Add(sprintf "%s:%d: %s" path (index + 1) (trimmed.TrimEnd())))
                        | _ -> ()

                String.concat "\n" symbols
        with _ ->
            ""

    let private truncate (limit: int) (value: string) =
        if isNull value then ""
        elif value.Length <= limit then value
        else value.Substring(0, limit) + "\n[truncado]"

    let build
        (task: StudioTask)
        (includeValidations: bool)
        (includeDiff: bool)
        (includeActiveFile: bool)
        (activeFile: string option)
        (recentOutput: string list)
        =
        let context = TaskRunner.contextOf task
        let lines = ResizeArray<string>()

        lines.Add("Proyecto: " + task.ProjectRelative)
        lines.Add("Modo: " + TaskTypes.modeText task.Mode)

        if task.Branch <> "" then
            lines.Add("Rama: " + task.Branch)

        match TaskWorkspace.changedFiles context with
        | Ok files when not files.IsEmpty ->
            lines.Add("Archivos modificados:")
            files |> List.truncate 30 |> List.iter (fun path -> lines.Add("- " + path))
        | _ -> ()

        if includeValidations && not task.Validations.IsEmpty then
            lines.Add("Últimas validaciones:")

            task.Validations
            |> List.rev
            |> List.truncate 3
            |> List.rev
            |> List.iter (fun validation ->
                lines.Add(
                    sprintf
                        "- %s: %s (%s)"
                        validation.Kind
                        (if validation.Success then "OK" else "FALLÓ")
                        validation.Summary
                ))

        if includeDiff then
            match TaskWorkspace.diff context with
            | Ok diff when diff.Trim() <> "" -> lines.Add("Diff actual:\n" + truncate 24_000 diff)
            | Error error -> lines.Add("Diff no disponible: " + error)
            | _ -> ()

        let symbols = symbolIndex context

        if symbols <> "" then
            lines.Add("Índice sintáctico de símbolos:\n" + truncate 8_000 symbols)

        if includeActiveFile then
            match activeFile with
            | Some path ->
                match TaskWorkspace.readFile context path with
                | Ok(Some content) -> lines.Add("Archivo activo " + path + ":\n" + truncate 20_000 content)
                | _ -> ()
            | None -> ()

        if not (String.IsNullOrWhiteSpace task.Transcript) then
            lines.Add("Historial de esta tarea:\n" + truncate 12_000 task.Transcript)

        if not recentOutput.IsEmpty then
            lines.Add(
                "Salida reciente de procesos:\n"
                + truncate 12_000 (String.concat "\n" recentOutput)
            )

        String.concat "\n" lines

module TaskRuntimeControl =
    let private active = ConcurrentDictionary<Guid, CancellationTokenSource>()

    let private createSource (minutes: int) =
        let source = new CancellationTokenSource()
        source.CancelAfter(TimeSpan.FromMinutes(float (max 1 (min 480 minutes))))
        source

    let beginRun (taskId: Guid) (minutes: int) =
        active.AddOrUpdate(
            taskId,
            (fun _ -> createSource minutes),
            fun _ old ->
                old.Cancel()
                old.Dispose()
                createSource minutes
        )

    let finish (taskId: Guid) (source: CancellationTokenSource) =
        active.TryRemove taskId |> ignore
        source.Dispose()

    let cancel (taskId: Guid) =
        match active.TryRemove taskId with
        | true, source ->
            source.Cancel()
            source.Dispose()
            Ok()
        | _ -> Error "La tarea no está en ejecución."

    let cancelAll () =
        for pair in active.ToArray() do
            active.TryRemove pair.Key |> ignore
            pair.Value.Cancel()
            pair.Value.Dispose()

module TaskCandidateRunner =
    let private active = ConcurrentDictionary<Guid, CancellationTokenSource>()

    let private projectFor (task: StudioTask) =
        let context = TaskRunner.contextOf task
        TaskWorkspace.candidateProject context

    let private requestFor (task: StudioTask) (arguments: string list) =
        let project = projectFor task
        let directory = Path.GetDirectoryName project
        LocalTools.request "dotnet" ([ "run"; "--project"; project; "--" ] @ arguments) directory

    let build (task: StudioTask) (cancellation: CancellationToken) =
        let project = projectFor task
        let directory = Path.GetDirectoryName project

        LocalTools.request "dotnet" [ "build"; project; "--nologo" ] directory
        |> fun request ->
            TaskValidationRunner.command "candidate-build" (TaskRunner.contextOf task) request.Arguments cancellation

    let start (task: StudioTask) (onLine: ProcessOutputLine -> unit) (onExit: ProcessResult -> unit) =
        if active.ContainsKey task.Id then
            Error "La candidata ya está en ejecución."
        else
            try
                let project = projectFor task
                let isIde = project.EndsWith("Fenix.IDE.fsproj", StringComparison.OrdinalIgnoreCase)

                let arguments =
                    if isIde then
                        [ "--studio"; Path.Combine(task.TaskRoot, task.ProjectRelative) ]
                    else
                        []

                let request = requestFor task arguments
                let source = new CancellationTokenSource()
                active[task.Id] <- source

                Task.Run(fun () ->
                    let result = ProcessRunner.run onLine source.Token request
                    active.TryRemove task.Id |> ignore
                    source.Dispose()
                    onExit result)
                |> ignore

                Ok()
            with error ->
                Error error.Message

    let stop (taskId: Guid) =
        match active.TryRemove taskId with
        | true, source ->
            source.Cancel()
            source.Dispose()
            Ok()
        | _ -> Error "La candidata no está en ejecución."

    let inspect (task: StudioTask) (size: string option) (capture: string option) =
        AppInspection.run (projectFor task) None size capture
        |> Result.map (fun report -> report.ToJsonString())

    let capture (task: StudioTask) (output: string) =
        let project = projectFor task

        if not (project.EndsWith("Fenix.IDE.fsproj", StringComparison.OrdinalIgnoreCase)) then
            Error "La captura automática solo está disponible cuando la candidata es Fenix Studio."
        else
            try
                Directory.CreateDirectory(Path.GetDirectoryName output) |> ignore
                let workspaceProject = Path.Combine(task.TaskRoot, task.ProjectRelative)

                let request =
                    requestFor task [ "--capture-studio"; output; workspaceProject; "code" ]

                let result = ProcessRunner.run ignore CancellationToken.None request

                if
                    result.ExitCode = 0
                    && result.Error.IsNone
                    && not result.Cancelled
                    && File.Exists output
                then
                    Ok output
                else
                    Error(
                        "La captura de la candidata falló.\n"
                        + (result.Output |> List.map (fun line -> line.Text) |> String.concat "\n")
                    )
            with error ->
                Error error.Message
