namespace Fenix.IDE

open System
open System.IO
open System.Threading
open Fenix.Ai

module TaskCli =
    let private printEvent (event: TaskEvent) =
        match event with
        | TaskText text -> Console.Write text
        | TaskActivity text -> Console.WriteLine("\n· " + text)
        | TaskPatchReady patch -> Console.WriteLine(sprintf "\n[patch] %s (%s)" patch.Path patch.Reason)
        | TaskValidationReady validation ->
            Console.WriteLine(
                sprintf
                    "\n[%s] %s: %s"
                    (if validation.Success then "ok" else "falló")
                    validation.Kind
                    validation.Summary
            )

            for diagnostic in validation.Diagnostics |> List.truncate 10 do
                Console.WriteLine(
                    sprintf
                        "  %s(%d,%d): %s %s"
                        diagnostic.File
                        diagnostic.Line
                        diagnostic.Column
                        diagnostic.Code
                        diagnostic.Message
                )
        | TaskUsage usage -> Console.WriteLine(sprintf "\n[tokens] %d/%d" usage.InputTokens usage.OutputTokens)
        | TaskStatusChanged status -> Console.WriteLine("\n[estado] " + TaskTypes.statusText status)
        | TaskCandidateChanged candidate -> Console.WriteLine("\n[candidata] " + candidate.Project)
        | TaskEvidence path -> Console.WriteLine("\n[evidencia] " + path)
        | TaskDesignChanged(path, _) -> Console.WriteLine("\n[diseno] " + path)

    let private loadTask workspace id =
        TaskStore.load workspace |> List.tryFind (fun task -> task.Id = id)

    let listTasks (workspace: string) =
        let tasks = TaskStore.load workspace

        if tasks.IsEmpty then
            Console.WriteLine("No hay tareas para este workspace.")
        else
            for task in tasks do
                Console.WriteLine(
                    sprintf
                        "%s\t%s\t%s\t%s"
                        (task.Id.ToString("D"))
                        (TaskTypes.statusText task.Status)
                        task.Title
                        task.TaskRoot
                )

        0

    let diffTask (workspace: string) (id: Guid) =
        match loadTask workspace id with
        | None ->
            Console.Error.WriteLine "La tarea no existe."
            1
        | Some task ->
            match TaskWorkspace.diff (TaskRunner.contextOf task) with
            | Ok diff ->
                Console.Write diff
                0
            | Error error ->
                Console.Error.WriteLine error
                1

    let validateTask (workspace: string) (id: Guid) =
        match loadTask workspace id with
        | None ->
            Console.Error.WriteLine "La tarea no existe."
            1
        | Some task ->
            try
                let context = TaskRunner.contextOf task
                let build = TaskValidationRunner.build context CancellationToken.None

                let testPath =
                    TaskWorkspace.testProjectPath context ""
                    |> Result.defaultValue context.ProjectFile

                let test = TaskValidationRunner.test context testPath CancellationToken.None

                let updated =
                    { task with
                        Validations = task.Validations @ [ build; test ]
                        Status = TaskStatus.Review
                        UpdatedAt = DateTimeOffset.Now }

                TaskStore.save
                    workspace
                    (updated :: (TaskStore.load workspace |> List.filter (fun item -> item.Id <> id)))
                |> ignore

                Console.WriteLine(build.Summary)

                if build.Success then 0 else 1
            with error ->
                Console.Error.WriteLine error.Message
                1

    let applyTask (workspace: string) (id: Guid) =
        match loadTask workspace id with
        | None ->
            Console.Error.WriteLine "La tarea no existe."
            1
        | Some task ->
            match TaskWorkspace.applyToMain (TaskRunner.contextOf task) with
            | Error error ->
                Console.Error.WriteLine error
                1
            | Ok() ->
                let updated =
                    { task with
                        Status = TaskStatus.Completed
                        UpdatedAt = DateTimeOffset.Now }

                TaskStore.save
                    workspace
                    (updated :: (TaskStore.load workspace |> List.filter (fun item -> item.Id <> id)))
                |> ignore

                Console.WriteLine("Cambios aplicados a main.")
                0

    let revertTask (workspace: string) (id: Guid) =
        match loadTask workspace id with
        | None ->
            Console.Error.WriteLine "La tarea no existe."
            1
        | Some task ->
            match TaskWorkspace.revertFromMain (TaskRunner.contextOf task) with
            | Error error ->
                Console.Error.WriteLine error
                1
            | Ok() ->
                let updated =
                    { task with
                        Status = TaskStatus.Review
                        UpdatedAt = DateTimeOffset.Now }

                TaskStore.save
                    workspace
                    (updated :: (TaskStore.load workspace |> List.filter (fun item -> item.Id <> id)))
                |> ignore

                Console.WriteLine("Aplicación revertida en main.")
                0

    let discardTask (workspace: string) (id: Guid) =
        match loadTask workspace id with
        | None ->
            Console.Error.WriteLine "La tarea no existe."
            1
        | Some task ->
            match TaskWorkspace.cleanup (TaskRunner.contextOf task) with
            | Error error ->
                Console.Error.WriteLine error
                1
            | Ok() ->
                let updated =
                    { task with
                        Status = TaskStatus.Discarded
                        UpdatedAt = DateTimeOffset.Now }

                TaskStore.save
                    workspace
                    (updated :: (TaskStore.load workspace |> List.filter (fun item -> item.Id <> id)))
                |> ignore

                Console.WriteLine("Tarea descartada; la rama se conserva.")
                0

    let runWithModel (workspace: string) (objective: string) (model: string) =
        let workspace = Path.GetFullPath workspace

        match TaskWorkspace.create WorktreeTask workspace "CLI task" CancellationToken.None with
        | Error error ->
            Console.Error.WriteLine error
            1
        | Ok context ->
            let task: StudioTask =
                { Id = Guid.NewGuid()
                  Title = "Tarea CLI"
                  Objective = objective
                  Acceptance = "Compila y no modifica main hasta revisión"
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

            match AiRuntime.resolve (Some task.Model) with
            | Error error ->
                Console.Error.WriteLine error
                TaskWorkspace.cleanup context |> ignore
                1
            | Ok resolved ->
                try
                    let result =
                        TaskRunner.run
                            task
                            resolved.Provider
                            context.ProjectFile
                            ""
                            TaskLimits.defaults
                            printEvent
                            CancellationToken.None
                        |> fun work -> work.GetAwaiter().GetResult()

                    match result with
                    | Error error ->
                        Console.Error.WriteLine("\n" + error)
                        1
                    | Ok run ->
                        Console.WriteLine()
                        Console.WriteLine(sprintf "Worktree: %s" context.Root)
                        Console.WriteLine(sprintf "Rama: %s" context.Branch)
                        Console.WriteLine(sprintf "Patches: %d" run.Patches.Length)
                        Console.WriteLine(sprintf "Validaciones: %d" run.Validations.Length)
                        Console.WriteLine(sprintf "Evidencia: %d" run.Evidence.Length)

                        if not run.Completed then
                            Console.WriteLine(
                                "Presupuesto parcial: "
                                + (run.StopReason |> Option.defaultValue "límite alcanzado")
                                + " (la tarea se puede continuar)."
                            )

                        let build = TaskValidationRunner.build context CancellationToken.None
                        Console.WriteLine(sprintf "Build final: %s" build.Summary)

                        if build.Success then 0 else 1
                finally
                    resolved.Dispose()

    let run (workspace: string) (objective: string) =
        runWithModel workspace objective "deepseek-chat"
