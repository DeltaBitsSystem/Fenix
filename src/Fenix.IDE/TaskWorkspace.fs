namespace Fenix.IDE

open System
open System.Collections.Generic
open System.IO
open System.Security.Cryptography
open System.Text
open System.Text.Json
open System.Text.RegularExpressions
open System.Threading
open Fenix.Core

type TaskWorkspaceContext =
    { MainRoot: string
      RepositoryRoot: string
      Root: string
      ProjectFile: string
      ProjectRelative: string
      Branch: string
      BaseRef: string
      IsWorktree: bool
      IsGit: bool
      ReferenceRoot: string option
      CopyManifest: Map<string, string> }

module TaskWorkspace =
    let private excludedDirectories =
        set [ ".git"; ".fenix"; "bin"; "obj"; "node_modules"; "packages"; ".idea"; ".vs" ]

    let private runGit directory arguments =
        ProcessRunner.run ignore CancellationToken.None (LocalTools.gitRequest directory arguments)

    let private gitText directory arguments =
        let result = runGit directory arguments

        if result.ExitCode = 0 && result.Error.IsNone && not result.Cancelled then
            result.Output |> List.map (fun line -> line.Text) |> String.concat "\n"
        else
            ""

    let private gitRoot workspace =
        let text =
            gitText workspace [ "rev-parse"; "--show-toplevel" ]
            |> fun value -> value.Trim()

        if text = "" then None else Some(Path.GetFullPath text)

    let private sha256 (value: string) =
        SHA256.HashData(Encoding.UTF8.GetBytes value)
        |> Array.map (fun byte -> byte.ToString("x2"))
        |> String.concat ""

    let private dataRoot () =
        let root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
        Path.Combine(root, "fenix", "studio", "worktrees")

    let private slug (title: string) =
        let value =
            title.Trim().ToLowerInvariant()
            |> Seq.map (fun character ->
                if Char.IsAsciiLetterOrDigit character then
                    character
                elif character = ' ' || character = '-' || character = '_' then
                    '-'
                else
                    '-')
            |> Array.ofSeq
            |> String

        let value =
            value.Split('-', StringSplitOptions.RemoveEmptyEntries) |> String.concat "-"

        let value = if value = "" then "tarea" else value
        value.Substring(0, min 40 value.Length).Trim('-')

    let private projectFile (workspace: string) = ProcessRunner.resolveProject workspace

    let private ensureProject (workspace: string) =
        workspace |> projectFile |> Result.map Path.GetFullPath

    let private allowedExtensions =
        set [ ".fs"; ".fsproj"; ".props"; ".targets"; ".md"; ".slnx" ]

    let private secretFile (path: string) =
        let name = Path.GetFileName(path).ToLowerInvariant()

        name = ".env"
        || name.StartsWith(".env.", StringComparison.Ordinal)
        || name.EndsWith(".pem", StringComparison.Ordinal)
        || name.EndsWith(".key", StringComparison.Ordinal)
        || name.EndsWith(".pfx", StringComparison.Ordinal)
        || name.EndsWith(".snk", StringComparison.Ordinal)
        || name = "id_rsa"
        || name = "id_ed25519"
        || name = "secrets.json"
        || name = ".npmrc"
        || name = ".pypirc"

    let private safeRelative (root: string) (path: string) =
        let relative =
            if Path.IsPathRooted path then
                Path.GetRelativePath(Path.GetFullPath root, Path.GetFullPath path)
            else
                path

        ProjectSystem.resolvePath root relative
        |> Result.bind (fun full ->
            let relative = Path.GetRelativePath(root, full).Replace('\\', '/')
            let parts = relative.Split('/')

            let name = Path.GetFileName full

            let allowedExtension =
                allowedExtensions.Contains(Path.GetExtension(full).ToLowerInvariant())
                || name.EndsWith(".fenix.json", StringComparison.OrdinalIgnoreCase)

            if
                parts
                |> Array.exists (fun part -> part.StartsWith "." || excludedDirectories.Contains part)
                || secretFile full
                || not allowedExtension
                || name.EndsWith(".Generated.fs", StringComparison.OrdinalIgnoreCase)
            then
                Error "Ruta excluida: solo fuentes F#, proyectos y documentación; sin secretos ni artefactos."
            else
                Ok full)

    let private ignoredPath (path: string) =
        let parts = path.Replace('\\', '/').Split('/')
        parts |> Array.exists excludedDirectories.Contains

    let private writeAtomic (path: string) (content: string) =
        try
            let directory = Path.GetDirectoryName path
            Directory.CreateDirectory directory |> ignore
            let temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp"

            try
                File.WriteAllText(temporary, content, UTF8Encoding(false))
                File.Move(temporary, path, true)
                Ok()
            finally
                if File.Exists temporary then
                    File.Delete temporary
        with error ->
            Error error.Message

    let private manifestPath (root: string) =
        Path.Combine(root, ".fenix-task-manifest.json")

    let private fileHash (path: string) =
        if File.Exists path then
            use stream = File.OpenRead path

            SHA256.HashData stream
            |> Array.map (fun byte -> byte.ToString("x2"))
            |> String.concat ""
        else
            ""

    let private copyWorkspace source destination =
        let rec copyDirectory sourceDirectory destinationDirectory =
            Directory.CreateDirectory destinationDirectory |> ignore

            for file in Directory.EnumerateFiles sourceDirectory do
                if not (secretFile file) then
                    File.Copy(file, Path.Combine(destinationDirectory, Path.GetFileName file), true)

            for child in Directory.EnumerateDirectories sourceDirectory do
                if not (excludedDirectories.Contains(Path.GetFileName child)) then
                    copyDirectory child (Path.Combine(destinationDirectory, Path.GetFileName child))

        copyDirectory source destination

    let private copyManifest root =
        Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
        |> Seq.filter (fun path ->
            let relative = Path.GetRelativePath(root, path)
            let parts = relative.Replace('\\', '/').Split('/')

            not (parts |> Array.exists excludedDirectories.Contains)
            && Path.GetFileName(path) <> Path.GetFileName(manifestPath root))
        |> Seq.map (fun path -> Path.GetRelativePath(root, path).Replace('\\', '/'), fileHash path)
        |> Map.ofSeq

    let private saveManifest root manifest =
        let json =
            JsonSerializer.Serialize(manifest, JsonSerializerOptions(WriteIndented = false))

        writeAtomic (manifestPath root) json

    let createWithReference
        (referenceRoot: string option)
        (mode: TaskMode)
        (workspace: string)
        (title: string)
        (cancellation: CancellationToken)
        =
        let workspace = Path.GetFullPath workspace
        let referenceRoot = referenceRoot |> Option.map Path.GetFullPath

        match ensureProject workspace with
        | Error error -> Error error
        | Ok project ->
            let repository = gitRoot workspace |> Option.defaultValue workspace

            match mode with
            | QuickEditTask
            | LiveTask ->
                Ok
                    { MainRoot = workspace
                      RepositoryRoot = repository
                      Root = workspace
                      ProjectFile = project
                      ProjectRelative = Path.GetRelativePath(repository, project).Replace('\\', '/')
                      Branch = ""
                      BaseRef = ""
                      IsWorktree = false
                      IsGit = gitRoot workspace |> Option.isSome
                      ReferenceRoot = referenceRoot
                      CopyManifest = Map.empty }
            | WorktreeTask ->
                match gitRoot workspace with
                | Some repository ->
                    let id = Guid.NewGuid().ToString("N").Substring(0, 8)
                    let branch = $"fenix/{slug title}-{id}"
                    let repositoryHash = (sha256 repository).Substring(0, 12)
                    let target = Path.Combine(dataRoot (), repositoryHash, $"{slug title}-{id}")
                    let projectRelative = Path.GetRelativePath(repository, project).Replace('\\', '/')
                    Directory.CreateDirectory(Path.GetDirectoryName target) |> ignore

                    let result = runGit repository [ "worktree"; "add"; "-b"; branch; target; "HEAD" ]

                    if result.ExitCode = 0 && result.Error.IsNone && not result.Cancelled then
                        Ok
                            { MainRoot = workspace
                              RepositoryRoot = repository
                              Root = target
                              ProjectFile = Path.Combine(target, projectRelative).Replace('\\', '/')
                              ProjectRelative = projectRelative
                              Branch = branch
                              BaseRef = "HEAD"
                              IsWorktree = true
                              IsGit = true
                              ReferenceRoot = referenceRoot
                              CopyManifest = Map.empty }
                    else
                        let detail = result.Output |> List.map (fun line -> line.Text) |> String.concat "\n"

                        Error("No se pudo crear el worktree.\n" + detail)
                | None ->
                    let id = Guid.NewGuid().ToString("N").Substring(0, 8)
                    let target = Path.Combine(dataRoot (), "copies", $"{slug title}-{id}")
                    Directory.CreateDirectory target |> ignore

                    try
                        copyWorkspace workspace target
                        let manifest = copyManifest target
                        saveManifest target manifest |> ignore

                        Ok
                            { MainRoot = workspace
                              RepositoryRoot = workspace
                              Root = target
                              ProjectFile =
                                Path
                                    .Combine(target, Path.GetRelativePath(workspace, project))
                                    .Replace('\\', '/')
                              ProjectRelative = Path.GetRelativePath(workspace, project).Replace('\\', '/')
                              Branch = ""
                              BaseRef = ""
                              IsWorktree = false
                              IsGit = false
                              ReferenceRoot = referenceRoot
                              CopyManifest = manifest }
                    with error ->
                        Error("No se pudo crear la copia de la tarea: " + error.Message)

    let create (mode: TaskMode) (workspace: string) (title: string) (cancellation: CancellationToken) =
        createWithReference None mode workspace title cancellation

    let readReferenceFile (context: TaskWorkspaceContext) (path: string) =
        match context.ReferenceRoot with
        | None -> Ok None
        | Some root ->
            safeRelative root path
            |> Result.bind (fun full ->
                try
                    if not (File.Exists full) then
                        Ok None
                    elif (FileInfo full).Length > 192_000L then
                        Error "El archivo de referencia supera el límite de lectura (192 KB)."
                    else
                        let text = File.ReadAllText full

                        if text.Contains '\u0000' then
                            Error "Archivo binario excluido."
                        elif Regex.IsMatch(text, "sk-[A-Za-z0-9_-]{20,}|-----BEGIN [A-Z ]*PRIVATE KEY-----") then
                            Error "El archivo parece contener una credencial y se excluyó del contexto."
                        else
                            Ok(Some text)
                with error ->
                    Error error.Message)

    let listReferenceFiles (context: TaskWorkspaceContext) =
        match context.ReferenceRoot with
        | None -> []
        | Some root ->
            try
                Directory.EnumerateFiles(root, "*.fs", SearchOption.AllDirectories)
                |> Seq.filter (fun path ->
                    let relative = Path.GetRelativePath(root, path).Replace('\\', '/')
                    let parts = relative.Split('/')

                    not (parts |> Array.exists excludedDirectories.Contains)
                    && not (
                        Path
                            .GetFileName(path)
                            .EndsWith(".Generated.fs", StringComparison.OrdinalIgnoreCase)
                    ))
                |> Seq.map (fun path -> Path.GetRelativePath(root, path).Replace('\\', '/'))
                |> Seq.truncate 120
                |> Seq.toList
            with _ ->
                []

    let cleanup (context: TaskWorkspaceContext) =
        try
            if context.IsWorktree && context.IsGit then
                let result =
                    runGit context.RepositoryRoot [ "worktree"; "remove"; "--force"; context.Root ]

                if result.ExitCode <> 0 then
                    Error(result.Output |> List.map (fun line -> line.Text) |> String.concat "\n")
                else
                    Ok()
            elif Directory.Exists context.Root && context.Root <> context.MainRoot then
                Directory.Delete(context.Root, true)
                Ok()
            else
                Ok()
        with error ->
            Error error.Message

    let changedFiles (context: TaskWorkspaceContext) =
        try
            if context.IsGit then
                gitText context.Root [ "status"; "--short"; "--untracked-files=normal"; "--"; "." ]
                |> fun text ->
                    text.Split('\n', StringSplitOptions.RemoveEmptyEntries)
                    |> Array.map (fun line -> line.Substring(3).Trim().Trim('"'))
                    |> Array.filter (fun path -> path <> "" && not (ignoredPath path))
                    |> Array.toList
                    |> Ok
            else
                let manifest =
                    if File.Exists(manifestPath context.Root) then
                        try
                            File.ReadAllText(manifestPath context.Root)
                            |> fun json -> JsonSerializer.Deserialize<Map<string, string>> json
                            |> Option.ofObj
                            |> Option.defaultValue Map.empty
                        with _ ->
                            Map.empty
                    else
                        Map.empty

                copyManifest context.Root
                |> Map.toList
                |> List.choose (fun (path, hash) ->
                    match manifest.TryFind path with
                    | Some previous when previous = hash -> None
                    | _ -> Some path)
                |> Ok
        with error ->
            Error error.Message

    let diff (context: TaskWorkspaceContext) =
        try
            if context.IsGit then
                let status =
                    gitText context.Root [ "status"; "--short"; "--untracked-files=all"; "--"; "." ]

                for line in status.Split('\n', StringSplitOptions.RemoveEmptyEntries) do
                    if line.StartsWith("??", StringComparison.Ordinal) then
                        let path = line.Substring(2).Trim().Trim('"')

                        if path <> "" && not (ignoredPath path) && not (secretFile path) then
                            runGit context.Root [ "add"; "-N"; "--"; path ] |> ignore

                let result = runGit context.Root [ "diff"; "--binary"; "HEAD"; "--"; "." ]

                if result.ExitCode = 0 then
                    let patch =
                        result.Output
                        |> List.map (fun line -> line.Text)
                        |> String.concat "\n"
                        |> fun value -> value + "\n"

                    Ok patch
                else
                    Error(result.Output |> List.map (fun line -> line.Text) |> String.concat "\n")
            else
                let originalManifest =
                    if File.Exists(manifestPath context.Root) then
                        try
                            File.ReadAllText(manifestPath context.Root)
                            |> JsonSerializer.Deserialize<Map<string, string>>
                        with _ ->
                            Map.empty
                    else
                        Map.empty

                let current = copyManifest context.Root

                let blocks =
                    current
                    |> Map.toList
                    |> List.choose (fun (path, hash) ->
                        match originalManifest.TryFind path with
                        | Some previous when previous = hash -> None
                        | _ ->
                            let full = Path.Combine(context.Root, path)

                            let content = if File.Exists full then File.ReadAllText full else ""

                            let before =
                                match originalManifest.TryFind path with
                                | Some _ when File.Exists(Path.Combine(context.MainRoot, path)) ->
                                    Some(File.ReadAllText(Path.Combine(context.MainRoot, path)))
                                | _ -> None

                            Some(
                                StudioAi.diff
                                    { Id = Guid.NewGuid()
                                      Path = path
                                      Original = before
                                      Content = content
                                      Reason = ""
                                      Applied = false }
                            ))

                blocks |> List.concat |> String.concat "\n" |> Ok
        with error ->
            Error error.Message

    let applyToMain (context: TaskWorkspaceContext) =
        if context.Root = context.MainRoot then
            Error "La edición rápida se aplica por archivo desde Revisar; no hay worktree que integrar."
        else
            try
                if context.IsGit then
                    let patch = diff context

                    match patch with
                    | Error error -> Error error
                    | Ok patch when String.IsNullOrWhiteSpace patch -> Error "No hay cambios para aplicar."
                    | Ok patch ->
                        let temporary =
                            Path.Combine(Path.GetTempPath(), "fenix-task-" + Guid.NewGuid().ToString("N") + ".patch")

                        try
                            File.WriteAllText(temporary, patch, UTF8Encoding(false))
                            let check = runGit context.MainRoot [ "apply"; "--check"; temporary ]

                            if check.ExitCode <> 0 then
                                Error(
                                    "El workspace principal cambió o tiene conflictos; no se aplicó nada.\n"
                                    + (check.Output |> List.map (fun line -> line.Text) |> String.concat "\n")
                                )
                            else
                                let result = runGit context.MainRoot [ "apply"; temporary ]

                                if result.ExitCode = 0 then
                                    Ok()
                                else
                                    Error(result.Output |> List.map (fun line -> line.Text) |> String.concat "\n")
                        finally
                            if File.Exists temporary then
                                File.Delete temporary
                else
                    let manifest =
                        if File.Exists(manifestPath context.Root) then
                            try
                                File.ReadAllText(manifestPath context.Root)
                                |> JsonSerializer.Deserialize<Map<string, string>>
                            with _ ->
                                Map.empty
                        else
                            Map.empty

                    let current = copyManifest context.Root

                    let changed =
                        current
                        |> Map.toList
                        |> List.filter (fun (path, hash) ->
                            match manifest.TryFind path with
                            | Some previous when previous = hash -> false
                            | _ -> true)

                    for (path, _) in changed do
                        let destination = Path.Combine(context.MainRoot, path)

                        if File.Exists destination then
                            let expected =
                                match manifest.TryFind path with
                                | Some hash -> hash
                                | None -> ""

                            if expected <> "" && fileHash destination <> expected then
                                failwith ("Conflicto en " + path)

                    let backups = ResizeArray<string * byte[] option>()

                    try
                        for (path, _) in changed do
                            let source = Path.Combine(context.Root, path)
                            let destination = Path.Combine(context.MainRoot, path)

                            let backup =
                                if File.Exists destination then
                                    Some(File.ReadAllBytes destination)
                                else
                                    None

                            backups.Add(destination, backup)
                            Directory.CreateDirectory(Path.GetDirectoryName destination) |> ignore
                            File.Copy(source, destination, true)

                        Ok()
                    with error ->
                        for (destination, backup) in backups |> Seq.rev do
                            try
                                match backup with
                                | Some bytes -> File.WriteAllBytes(destination, bytes)
                                | None ->
                                    if File.Exists destination then
                                        File.Delete destination
                            with _ ->
                                ()

                        Error error.Message
            with error ->
                Error error.Message

    let revertFromMain (context: TaskWorkspaceContext) =
        if context.Root = context.MainRoot then
            Error "La edición rápida se revierte por archivo desde Revisar."
        elif not context.IsGit then
            Error "La copia sin Git no tiene un revert automático seguro; usá el diff para revertir a mano."
        else
            let patch = diff context

            match patch with
            | Error error -> Error error
            | Ok patch when String.IsNullOrWhiteSpace patch -> Error "No hay cambios para revertir."
            | Ok patch ->
                let temporary =
                    Path.Combine(Path.GetTempPath(), "fenix-revert-" + Guid.NewGuid().ToString("N") + ".patch")

                try
                    File.WriteAllText(temporary, patch, UTF8Encoding(false))
                    let check = runGit context.MainRoot [ "apply"; "--reverse"; "--check"; temporary ]

                    if check.ExitCode <> 0 then
                        Error(
                            "No se puede revertir: main cambió desde la aplicación.\n"
                            + (check.Output |> List.map (fun line -> line.Text) |> String.concat "\n")
                        )
                    else
                        let result = runGit context.MainRoot [ "apply"; "--reverse"; temporary ]

                        if result.ExitCode = 0 then
                            Ok()
                        else
                            Error(result.Output |> List.map (fun line -> line.Text) |> String.concat "\n")
                finally
                    if File.Exists temporary then
                        File.Delete temporary

    let projectFilePath (context: TaskWorkspaceContext) = context.ProjectFile

    let testProjectPath (context: TaskWorkspaceContext) (configured: string) =
        if String.IsNullOrWhiteSpace configured then
            let projectName = Path.GetFileNameWithoutExtension(context.ProjectFile)

            let conventional =
                Path.Combine(context.Root, "tests", projectName + ".Tests", projectName + ".Tests.fsproj")

            if File.Exists conventional then
                Ok conventional
            else
                Ok(context.ProjectFile)
        else
            let full =
                if Path.IsPathRooted configured then
                    configured
                else
                    Path.Combine(context.MainRoot, configured)

            let relative = Path.GetRelativePath(context.RepositoryRoot, full)
            Ok(Path.Combine(context.Root, relative))

    let candidateProject (context: TaskWorkspaceContext) =
        if File.Exists context.ProjectFile then
            context.ProjectFile
        else
            let ide = Path.Combine(context.Root, "src", "Fenix.IDE", "Fenix.IDE.fsproj")
            if File.Exists ide then ide else context.ProjectFile

    let readFile (context: TaskWorkspaceContext) (path: string) =
        safeRelative context.Root path
        |> Result.bind (fun full ->
            try
                if not (File.Exists full) then
                    Ok None
                elif (FileInfo full).Length > 192_000L then
                    Error "El archivo supera el límite de lectura (192 KB)."
                else
                    let text = File.ReadAllText full

                    if text.Contains '\u0000' then
                        Error "Archivo binario excluido."
                    elif Regex.IsMatch(text, "sk-[A-Za-z0-9_-]{20,}|-----BEGIN [A-Z ]*PRIVATE KEY-----") then
                        Error "El archivo parece contener una credencial y se excluyó del contexto."
                    else
                        Ok(Some text)
            with error ->
                Error error.Message)

    let writeFile (context: TaskWorkspaceContext) (path: string) (expected: string option) (content: string) =
        safeRelative context.Root path
        |> Result.bind (fun full ->
            try
                let current =
                    if File.Exists full then
                        Some(File.ReadAllText full)
                    else
                        None

                if current <> expected then
                    Error "Conflicto: el archivo cambió desde que se leyó. No se escribió."
                else
                    writeAtomic full content
            with error ->
                Error error.Message)

    let deleteFile (context: TaskWorkspaceContext) (path: string) =
        safeRelative context.Root path
        |> Result.bind (fun full ->
            try
                if File.Exists full then
                    File.Delete full
                    Ok()
                else
                    Error "El archivo no existe."
            with error ->
                Error error.Message)

    let moveFile (context: TaskWorkspaceContext) (path: string) (newPath: string) =
        safeRelative context.Root path
        |> Result.bind (fun source ->
            safeRelative context.Root newPath
            |> Result.bind (fun destination ->
                try
                    if not (File.Exists source) then
                        Error "El archivo de origen no existe."
                    elif File.Exists destination then
                        Error "El archivo de destino ya existe."
                    else
                        Directory.CreateDirectory(Path.GetDirectoryName destination) |> ignore
                        File.Move(source, destination)
                        Ok()
                with error ->
                    Error error.Message))

    let candidateArguments (project: string) =
        if project.EndsWith("Fenix.IDE.fsproj", StringComparison.OrdinalIgnoreCase) then
            [ "--studio" ]
        else
            []
