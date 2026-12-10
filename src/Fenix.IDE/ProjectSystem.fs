namespace Fenix.IDE

open System
open System.IO
open System.Text.Json
open System.Text.Json.Nodes
open System.Xml.Linq
open Fenix.Core

type FileKind =
    | FSharp
    | Designer
    | Resource

type ProjectFile =
    { RelativePath: string
      Kind: FileKind
      IsOpen: bool
      IsDirty: bool }

type FenixProject =
    { Name: string
      RootPath: string
      ProjectFilePath: string option
      ToolkitRootPath: string option
      Files: ProjectFile list
      ActiveFile: string option }

type ProjectSnapshot =
    { Name: string
      RootPath: string
      ProjectFilePath: string
      Files: string list
      DesignDocument: string option }

type ProjectOpenResult =
    { Snapshot: ProjectSnapshot
      Workspace: WorkspaceState }

and WorkspaceState =
    { Version: int
      OpenTabs: string list
      ActiveFile: string option }

type FileOperation =
    | CreateFile of path: string
    | RenameFile of path: string * newPath: string
    | DeleteFile of path: string

module ProjectSystem =
    let workspaceVersion = 1
    let maxRecentProjects = 10

    let private comparison =
        if OperatingSystem.IsWindows() then
            StringComparison.OrdinalIgnoreCase
        else
            StringComparison.Ordinal

    let private separator = string Path.DirectorySeparatorChar

    let private samePath left right = String.Equals(left, right, comparison)

    let private normalizeRelative (path: string) = path.Replace('\\', '/').Trim()

    let private isSafeRelative (path: string) =
        if String.IsNullOrWhiteSpace path then
            false
        elif Path.IsPathRooted path then
            false
        else
            let segments = path.Split([| '/'; '\\' |], StringSplitOptions.RemoveEmptyEntries)

            not (segments |> Array.exists (fun segment -> segment = ".." || segment = ".fenix"))

    let private isWithin (rootPath: string) (fullPath: string) =
        let root =
            Path.GetFullPath(rootPath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)

        let rootPrefix = root + separator
        fullPath.StartsWith(rootPrefix, comparison) || samePath fullPath root

    let private resolveSymlinks (fullPath: string) =
        let pathRoot = Path.GetPathRoot fullPath

        let segments =
            fullPath
                .Substring(pathRoot.Length)
                .Split(
                    [| Path.DirectorySeparatorChar; Path.AltDirectorySeparatorChar |],
                    StringSplitOptions.RemoveEmptyEntries
                )

        let mutable current = pathRoot

        for segment in segments do
            let next = Path.Combine(current, segment)

            let info =
                if Directory.Exists next then
                    Some(DirectoryInfo(next) :> FileSystemInfo)
                elif File.Exists next then
                    Some(FileInfo(next) :> FileSystemInfo)
                else
                    None

            match info with
            | Some info ->
                match info.ResolveLinkTarget true with
                | null -> current <- next
                | target -> current <- Path.GetFullPath target.FullName
            | None -> current <- next

        Path.GetFullPath current

    let resolvePath (rootPath: string) (relativePath: string) : Result<string, string> =
        if String.IsNullOrWhiteSpace relativePath then
            Error "La ruta del archivo no puede estar vacia."
        elif Path.IsPathRooted relativePath then
            Error "La ruta del archivo debe ser relativa al proyecto."
        elif not (isSafeRelative relativePath) then
            Error "La ruta del archivo sale de la raiz del proyecto."
        else
            try
                let root = Path.GetFullPath rootPath
                let fullPath = Path.GetFullPath(Path.Combine(root, relativePath))

                if samePath fullPath root || not (isWithin root fullPath) then
                    Error "La ruta del archivo sale de la raiz del proyecto."
                else
                    let realRoot = resolveSymlinks root
                    let realFullPath = resolveSymlinks fullPath

                    if isWithin realRoot realFullPath then
                        Ok fullPath
                    else
                        Error "La ruta del archivo sale de la raiz del proyecto a traves de un enlace simbolico."
            with ex ->
                Error ex.Message

    let metadataPath rootPath fileName =
        try
            if Path.GetFileName(fileName: string) <> fileName then
                Error "Nombre de metadatos no válido."
            else
                let path = Path.GetFullPath(Path.Combine(rootPath, ".fenix", fileName))

                if isWithin (resolveSymlinks rootPath) (resolveSymlinks path) then
                    Ok path
                else
                    Error "El directorio de metadatos sale del proyecto por un enlace simbolico."
        with ex ->
            Error ex.Message

    let private writeTextAtomic (path: string) (content: string) : Result<unit, string> =
        try
            let fullPath = Path.GetFullPath path
            let directory = Path.GetDirectoryName fullPath
            Directory.CreateDirectory directory |> ignore

            let temporaryPath =
                Path.Combine(directory, "." + Path.GetFileName(fullPath) + "." + Guid.NewGuid().ToString("N") + ".tmp")

            try
                File.WriteAllText(temporaryPath, content)
                File.Move(temporaryPath, fullPath, true)
                Ok()
            finally
                if File.Exists temporaryPath then
                    File.Delete temporaryPath
        with ex ->
            Error ex.Message

    let createProject (rootPath: string) (name: string) : FenixProject =
        Directory.CreateDirectory(rootPath) |> ignore

        { Name = name
          RootPath = rootPath
          ProjectFilePath = None
          ToolkitRootPath = None
          Files = []
          ActiveFile = None }

    let addFile (relativePath: string) (kind: FileKind) (project: FenixProject) : FenixProject =
        let file =
            { RelativePath = relativePath
              Kind = kind
              IsOpen = false
              IsDirty = false }

        { project with
            Files = project.Files @ [ file ] }

    let removeFile (relativePath: string) (project: FenixProject) : FenixProject =
        { project with
            Files = project.Files |> List.filter (fun file -> file.RelativePath <> relativePath) }

    let fileKind (relativePath: string) =
        if relativePath.EndsWith(".fenix.json", StringComparison.OrdinalIgnoreCase) then
            Designer
        elif relativePath.EndsWith(".fs", StringComparison.OrdinalIgnoreCase) then
            FSharp
        else
            Resource

    let saveFile (relativePath: string) (content: string) (project: FenixProject) : Result<unit, string> =
        resolvePath project.RootPath relativePath
        |> Result.bind (fun fullPath -> writeTextAtomic fullPath content)

    let loadFile (relativePath: string) (project: FenixProject) : Result<string, string> =
        try
            resolvePath project.RootPath relativePath
            |> Result.bind (fun fullPath -> Ok(File.ReadAllText fullPath))
        with ex ->
            Error ex.Message

    let loadOptionalFile relativePath (project: FenixProject) =
        try
            resolvePath project.RootPath relativePath
            |> Result.bind (fun fullPath ->
                try
                    Ok(Some(File.ReadAllText fullPath))
                with
                | :? FileNotFoundException -> Ok None
                | :? DirectoryNotFoundException -> Ok None
                | ex -> Error ex.Message)
        with ex ->
            Error ex.Message

    let generateFsproj (project: FenixProject) : string =
        let element name (value: string) = XElement(XName.Get name, value)

        let fsFiles =
            project.Files
            |> List.filter (fun file -> file.Kind = FSharp)
            |> List.map (fun file -> XElement(XName.Get "Compile", XAttribute(XName.Get "Include", file.RelativePath)))

        let document =
            XElement(
                XName.Get "Project",
                XAttribute(XName.Get "Sdk", "Microsoft.NET.Sdk"),
                XElement(XName.Get "PropertyGroup", element "OutputType" "WinExe", element "TargetFramework" "net11.0"),
                XElement(XName.Get "ItemGroup", fsFiles)
            )

        match project.ToolkitRootPath with
        | None -> ()
        | Some toolkitRoot ->
            document.AddFirst(
                XElement(
                    XName.Get "Import",
                    XAttribute(XName.Get "Project", Path.Combine(toolkitRoot, "Directory.Packages.props"))
                )
            )

            let references =
                [ "src/Packages/Fenix.Desktop/Fenix.Desktop.fsproj" ]
                |> List.map (fun path ->
                    XElement(
                        XName.Get "ProjectReference",
                        XAttribute(XName.Get "Include", Path.Combine(toolkitRoot, path))
                    ))

            document.Add(XElement(XName.Get "ItemGroup", references))

        document.ToString()

    module FenixPackages =
        let packageId = "Fenix.Desktop"
        let versionRange = "0.1.0-dev.*"

        let feedPath () =
            match Environment.GetEnvironmentVariable "FENIX_FEED" with
            | feed when not (String.IsNullOrWhiteSpace feed) -> Path.GetFullPath feed
            | _ -> Path.Combine(Environment.GetFolderPath Environment.SpecialFolder.UserProfile, ".fenix", "packages")

        let tryFeed () =
            let feed = feedPath ()

            if
                Directory.Exists feed
                && not (Seq.isEmpty (Directory.EnumerateFiles(feed, packageId + ".*.nupkg")))
            then
                Some feed
            else
                None

        /// True when the project consumes Fenix packages and the feed has a
        /// pack newer than the last restore. NuGet skips restore when the
        /// project did not change, so a floating version would keep the old
        /// pack; the caller then forces re-evaluation.
        let needsRefreshFrom (feed: string option) (projectFile: string) =
            try
                let assets =
                    Path.Combine(Path.GetDirectoryName(Path.GetFullPath projectFile), "obj", "project.assets.json")

                match feed with
                | Some feed when File.Exists assets ->
                    (File.ReadAllText projectFile).Contains("\"" + packageId + "\"")
                    && Directory.EnumerateFiles(feed, packageId + ".*.nupkg")
                       |> Seq.exists (fun package -> File.GetLastWriteTimeUtc package > File.GetLastWriteTimeUtc assets)
                | _ -> false
            with _ ->
                false

        let needsRefresh (projectFile: string) =
            needsRefreshFrom (tryFeed ()) projectFile

        let fsproj (project: FenixProject) =
            let element name (value: string) = XElement(XName.Get name, value)

            let fsFiles =
                project.Files
                |> List.filter (fun file -> file.Kind = FSharp)
                |> List.map (fun file ->
                    XElement(XName.Get "Compile", XAttribute(XName.Get "Include", file.RelativePath)))

            XElement(
                XName.Get "Project",
                XAttribute(XName.Get "Sdk", "Microsoft.NET.Sdk"),
                XElement(XName.Get "PropertyGroup", element "OutputType" "WinExe", element "TargetFramework" "net11.0"),
                XElement(XName.Get "ItemGroup", fsFiles),
                XElement(
                    XName.Get "ItemGroup",
                    XElement(
                        XName.Get "PackageReference",
                        XAttribute(XName.Get "Include", packageId),
                        XAttribute(XName.Get "Version", versionRange)
                    )
                )
            )
                .ToString()

        let nugetConfig (feed: string) =
            XElement(
                XName.Get "configuration",
                XElement(
                    XName.Get "packageSources",
                    XElement(
                        XName.Get "add",
                        XAttribute(XName.Get "key", "fenix-local"),
                        XAttribute(XName.Get "value", feed)
                    )
                )
            )
                .ToString()

    let saveProject (project: FenixProject) : Result<unit, string> =
        match project.ProjectFilePath with
        | Some _ -> Ok()
        | None ->
            try
                saveFile (project.Name + ".fsproj") (generateFsproj project) project
            with ex ->
                Error ex.Message

    let workspacePath (projectRoot: string) =
        Path.Combine(Path.GetFullPath projectRoot, ".fenix", "workspace.json")

    module Workspace =
        let empty =
            { Version = workspaceVersion
              OpenTabs = []
              ActiveFile = None }

        let private toJson (state: WorkspaceState) =
            let root = JsonObject()
            root.["version"] <- JsonValue.Create workspaceVersion

            let tabs = JsonArray()

            for tab in state.OpenTabs do
                tabs.Add(JsonValue.Create tab)

            root.["openTabs"] <- tabs

            match state.ActiveFile with
            | Some active -> root.["activeFile"] <- JsonValue.Create active
            | None -> root.["activeFile"] <- null

            root.ToJsonString()

        let toJsonString (state: WorkspaceState) = toJson state

        let private readStringArray (element: JsonElement) =
            if element.ValueKind = JsonValueKind.Array then
                [ for item in element.EnumerateArray() do
                      if item.ValueKind = JsonValueKind.String then
                          yield item.GetString() ]
            else
                []

        let load (projectRoot: string) : WorkspaceState =
            try
                let path = metadataPath projectRoot "workspace.json" |> Result.defaultWith invalidOp

                if not (File.Exists path) then
                    empty
                else
                    use document = JsonDocument.Parse(File.ReadAllText path)
                    let root = document.RootElement

                    let version =
                        match root.TryGetProperty "version" with
                        | true, value when value.ValueKind = JsonValueKind.Number -> value.GetInt32()
                        | _ -> 0

                    if version <> workspaceVersion then
                        empty
                    else
                        let openTabs =
                            match root.TryGetProperty "openTabs" with
                            | true, value -> readStringArray value
                            | _ -> []

                        let activeFile =
                            match root.TryGetProperty "activeFile" with
                            | true, value when value.ValueKind = JsonValueKind.String -> Some(value.GetString())
                            | _ -> None

                        { Version = workspaceVersion
                          OpenTabs =
                            openTabs
                            |> List.map normalizeRelative
                            |> List.filter isSafeRelative
                            |> List.distinct
                          ActiveFile = activeFile |> Option.map normalizeRelative |> Option.filter isSafeRelative }
            with _ ->
                empty

        let save (projectRoot: string) (state: WorkspaceState) : Result<unit, string> =
            let unsafePath =
                (state.OpenTabs @ Option.toList state.ActiveFile)
                |> List.tryFind (fun path -> not (isSafeRelative path))

            match unsafePath with
            | Some path -> Error(sprintf "La ruta '%s' no es segura dentro del proyecto." path)
            | None ->
                try
                    let path = metadataPath projectRoot "workspace.json" |> Result.defaultWith invalidOp

                    if not (isWithin projectRoot path) then
                        Error "El estado del workspace solo puede guardarse dentro del proyecto."
                    else
                        let state =
                            { state with
                                Version = workspaceVersion
                                OpenTabs = state.OpenTabs |> List.map normalizeRelative |> List.distinct
                                ActiveFile = state.ActiveFile |> Option.map normalizeRelative }

                        writeTextAtomic path (toJson state)
                with ex ->
                    Error ex.Message

    module Recent =
        let version = 1

        let defaultPath () =
            match Environment.GetEnvironmentVariable "FENIX_RECENT_PATH" with
            | null
            | "" ->
                let basePath =
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)

                let basePath =
                    if String.IsNullOrWhiteSpace basePath then
                        Path.Combine(Path.GetTempPath(), "fenix")
                    else
                        Path.Combine(basePath, "fenix")

                Path.Combine(basePath, "recent.json")
            | path -> Path.GetFullPath path

        let private normalize (maxProjects: int) (projects: string list) =
            let seen =
                Collections.Generic.HashSet<string>(
                    if OperatingSystem.IsWindows() then
                        StringComparer.OrdinalIgnoreCase
                    else
                        StringComparer.Ordinal
                )

            projects
            |> List.choose (fun project ->
                if String.IsNullOrWhiteSpace project then
                    None
                else
                    try
                        let fullPath = Path.GetFullPath project

                        if seen.Add fullPath then Some fullPath else None
                    with _ ->
                        None)
            |> List.truncate (max 0 maxProjects)

        let load (path: string) : string list =
            try
                if not (File.Exists path) then
                    []
                else
                    use document = JsonDocument.Parse(File.ReadAllText path)
                    let root = document.RootElement

                    match root.TryGetProperty "projects" with
                    | true, value when value.ValueKind = JsonValueKind.Array ->
                        [ for item in value.EnumerateArray() do
                              if item.ValueKind = JsonValueKind.String then
                                  yield item.GetString() ]
                        |> normalize maxRecentProjects
                    | _ -> []
            with _ ->
                []

        let save (path: string) (maxProjects: int) (projects: string list) : Result<unit, string> =
            let normalized = projects |> normalize maxProjects

            let root = JsonObject()
            root.["version"] <- JsonValue.Create version

            let items = JsonArray()

            for project in normalized do
                items.Add(JsonValue.Create project)

            root.["projects"] <- items

            writeTextAtomic path (root.ToJsonString())

        let add (path: string) (maxProjects: int) (projectRoot: string) : Result<unit, string> =
            let existing = load path
            save path maxProjects (projectRoot :: existing)

    let private findProjectFile (rootPath: string) : Result<string, string> =
        try
            let root = Path.GetFullPath rootPath

            match Directory.GetFiles(root, "*.fsproj") |> Array.sort with
            | [| projectFile |] -> Ok projectFile
            | [||] -> Error(sprintf "No se encontro un archivo .fsproj en '%s'." root)
            | files -> Error(sprintf "Hay varios archivos .fsproj en '%s': %s." root (String.Join(", ", files)))
        with ex ->
            Error ex.Message

    let projectRootOf (path: string) : Result<string, string> =
        try
            let fullPath = Path.GetFullPath path

            if Directory.Exists fullPath then
                Ok fullPath
            elif fullPath.EndsWith(".fsproj", StringComparison.OrdinalIgnoreCase) then
                Ok(Path.GetDirectoryName fullPath)
            else
                Error(sprintf "La ruta '%s' no es un proyecto Fenix." path)
        with ex ->
            Error ex.Message

    let private parseCompileItems (rootPath: string) (projectFile: string) =
        let root = Path.GetFullPath rootPath
        let document = XDocument.Load projectFile

        document.Descendants()
        |> Seq.filter (fun element -> element.Name.LocalName = "Compile")
        |> Seq.choose (fun element ->
            match element.Attribute(XName.Get "Include") with
            | null -> None
            | attribute ->
                let includePath = attribute.Value.Replace('\\', '/').Trim()

                if
                    String.IsNullOrWhiteSpace includePath
                    || includePath.Contains "*"
                    || includePath.Contains "?"
                then
                    None
                else
                    let fullPath =
                        if Path.IsPathRooted includePath then
                            Path.GetFullPath includePath
                        else
                            Path.GetFullPath(Path.Combine(root, includePath))

                    if not (isWithin root fullPath) then
                        None
                    else
                        let relativePath = Path.GetRelativePath(root, fullPath).Replace('\\', '/')

                        if isSafeRelative relativePath then
                            Some relativePath
                        else
                            None)
        |> Seq.distinct
        |> Seq.toList

    let private findDesignDocument (rootPath: string) (files: string list) =
        let root = Path.GetFullPath rootPath

        let fromCompile =
            files
            |> List.tryFind (fun file -> file.EndsWith(".fenix.json", StringComparison.OrdinalIgnoreCase))

        match fromCompile with
        | Some file -> Some file
        | None ->
            try
                let documents = Directory.GetFiles(root, "*.fenix.json")

                documents
                |> Array.tryFind (fun path -> Path.GetFileName path = "MainForm.fenix.json")
                |> Option.orElse (Array.sort documents |> Array.tryHead)
                |> Option.map (fun path -> Path.GetRelativePath(root, path).Replace('\\', '/'))
            with _ ->
                None

    let openProject (path: string) : Result<ProjectOpenResult, string> =
        try
            let fullPath = Path.GetFullPath path

            let projectFile =
                if Directory.Exists fullPath then
                    findProjectFile fullPath
                elif String.Equals(Path.GetExtension fullPath, ".fsproj", StringComparison.OrdinalIgnoreCase) then
                    if File.Exists fullPath then
                        Ok fullPath
                    else
                        Error(sprintf "No se encontro el proyecto '%s'." fullPath)
                else
                    Error(sprintf "La ruta '%s' no es un proyecto Fenix." path)

            projectFile
            |> Result.bind (fun projectFile ->
                let root = Path.GetDirectoryName projectFile
                let files = parseCompileItems root projectFile

                let snapshot =
                    { Name = Path.GetFileNameWithoutExtension projectFile
                      RootPath = root
                      ProjectFilePath = projectFile
                      Files = files
                      DesignDocument = findDesignDocument root files }

                Ok
                    { Snapshot = snapshot
                      Workspace = Workspace.load root })
        with ex ->
            Error ex.Message

    let private validProjectName (name: string) =
        not (String.IsNullOrWhiteSpace name)
        && name <> "."
        && name <> ".."
        && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0
        && not (name.Contains "/")
        && not (name.Contains "\\")

    let private programModule =
        String.concat
            Environment.NewLine
            [ "module Program"
              ""
              "[<EntryPoint>]"
              "let main _ ="
              "    printfn \"Hello from Fenix\""
              "    0"
              "" ]

    let createProjectAt (rootPath: string) (name: string option) : Result<ProjectOpenResult, string> =
        try
            let root = Path.GetFullPath rootPath

            let projectName =
                name
                |> Option.filter (fun value -> not (String.IsNullOrWhiteSpace value))
                |> Option.defaultValue (Path.GetFileName(Path.TrimEndingDirectorySeparator root))

            if not (validProjectName projectName) then
                Error(sprintf "El nombre de proyecto '%s' no es válido." projectName)
            elif
                Directory.Exists root
                && Directory.EnumerateFileSystemEntries root |> Seq.isEmpty |> not
            then
                Error(sprintf "El directorio '%s' no está vacío." root)
            else
                Directory.CreateDirectory root |> ignore
                let projectFile = Path.Combine(root, projectName + ".fsproj")

                let projectXml =
                    XElement(
                        XName.Get "Project",
                        XAttribute(XName.Get "Sdk", "Microsoft.NET.Sdk"),
                        XElement(
                            XName.Get "PropertyGroup",
                            XElement(XName.Get "OutputType", "Exe"),
                            XElement(XName.Get "TargetFramework", "net11.0")
                        ),
                        XElement(
                            XName.Get "ItemGroup",
                            XElement(XName.Get "Compile", XAttribute(XName.Get "Include", "Program.fs"))
                        )
                    )

                let workspace =
                    { Version = workspaceVersion
                      OpenTabs = [ "Program.fs" ]
                      ActiveFile = Some "Program.fs" }

                writeTextAtomic projectFile (projectXml.ToString())
                |> Result.bind (fun () -> writeTextAtomic (Path.Combine(root, "Program.fs")) programModule)
                |> Result.bind (fun () -> writeTextAtomic (Path.Combine(root, ".gitignore")) "bin/\nobj/\n.fenix/\n")
                |> Result.bind (fun () -> Workspace.save root workspace)
                |> Result.bind (fun () -> openProject root)
        with ex ->
            Error ex.Message

    let private projectDocumentPath (projectRoot: string) = findProjectFile projectRoot

    let private updateCompileItems (projectFile: string) (update: XDocument -> unit) =
        try
            let document = XDocument.Load projectFile
            update document
            writeTextAtomic projectFile (document.ToString())
        with ex ->
            Error ex.Message

    let private compileInclude (element: XElement) =
        match element.Attribute(XName.Get "Include") with
        | null -> None
        | attribute -> Some(normalizeRelative attribute.Value)

    let private addCompileItem (projectRoot: string) (projectFile: string) (relativePath: string) =
        let relativePath = normalizeRelative relativePath

        updateCompileItems projectFile (fun document ->
            let exists =
                document.Descendants()
                |> Seq.exists (fun element ->
                    element.Name.LocalName = "Compile"
                    && (compileInclude element
                        |> Option.exists (fun includePath -> String.Equals(includePath, relativePath, comparison))))

            if not exists then
                let item =
                    XElement(XName.Get "Compile", XAttribute(XName.Get "Include", relativePath))

                let itemGroup =
                    document.Descendants()
                    |> Seq.filter (fun element -> element.Name.LocalName = "ItemGroup")
                    |> Seq.toList
                    |> List.tryLast

                match itemGroup with
                | Some group -> group.Add item
                | None -> document.Root.Add(XElement(XName.Get "ItemGroup", item)))

    let private renameCompileItem (projectFile: string) (oldPath: string) (newPath: string) =
        let oldPath = normalizeRelative oldPath
        let newPath = normalizeRelative newPath

        updateCompileItems projectFile (fun document ->
            document.Descendants()
            |> Seq.filter (fun element ->
                element.Name.LocalName = "Compile"
                && (compileInclude element
                    |> Option.exists (fun includePath -> String.Equals(includePath, oldPath, comparison))))
            |> Seq.iter (fun element -> element.SetAttributeValue(XName.Get "Include", newPath)))

    let private removeCompileItem (projectFile: string) (relativePath: string) =
        let relativePath = normalizeRelative relativePath

        updateCompileItems projectFile (fun document ->
            document.Descendants()
            |> Seq.filter (fun element ->
                element.Name.LocalName = "Compile"
                && (compileInclude element
                    |> Option.exists (fun includePath -> String.Equals(includePath, relativePath, comparison))))
            |> Seq.toList
            |> List.iter (fun element -> element.Remove()))

    let private applyFileOperationUnchecked
        (projectRoot: string)
        (operation: FileOperation)
        : Result<ProjectSnapshot, string> =
        let resolve = resolvePath projectRoot

        let finish (result: Result<unit, string>) =
            result
            |> Result.bind (fun () -> openProject projectRoot |> Result.map (fun opened -> opened.Snapshot))

        match operation with
        | CreateFile path ->
            resolve path
            |> Result.bind (fun fullPath ->
                if File.Exists fullPath || Directory.Exists fullPath then
                    Error(sprintf "El archivo '%s' ya existe." path)
                else
                    let directory = Path.GetDirectoryName fullPath
                    Directory.CreateDirectory directory |> ignore

                    finish (
                        writeTextAtomic fullPath ""
                        |> Result.bind (fun () ->
                            if Path.GetExtension(path).Equals(".fs", StringComparison.OrdinalIgnoreCase) then
                                projectDocumentPath projectRoot
                                |> Result.bind (fun projectFile -> addCompileItem projectRoot projectFile path)
                            else
                                Ok())
                    ))
        | RenameFile(path, newPath) ->
            resolve path
            |> Result.bind (fun fullPath ->
                resolve newPath
                |> Result.bind (fun newFullPath ->
                    if not (File.Exists fullPath) then
                        Error(sprintf "El archivo '%s' no existe." path)
                    elif File.Exists newFullPath || Directory.Exists newFullPath then
                        Error(sprintf "El archivo '%s' ya existe." newPath)
                    else
                        let directory = Path.GetDirectoryName newFullPath
                        Directory.CreateDirectory directory |> ignore
                        File.Move(fullPath, newFullPath)

                        if
                            Path.GetExtension(path).Equals(".fs", StringComparison.OrdinalIgnoreCase)
                            || Path.GetExtension(newPath).Equals(".fs", StringComparison.OrdinalIgnoreCase)
                        then
                            projectDocumentPath projectRoot
                            |> Result.bind (fun projectFile -> renameCompileItem projectFile path newPath)
                        else
                            Ok()
                        |> finish))
        | DeleteFile path ->
            resolve path
            |> Result.bind (fun fullPath ->
                if not (File.Exists fullPath) then
                    Error(sprintf "El archivo '%s' no existe." path)
                else
                    File.Delete fullPath

                    if Path.GetExtension(path).Equals(".fs", StringComparison.OrdinalIgnoreCase) then
                        projectDocumentPath projectRoot
                        |> Result.bind (fun projectFile -> removeCompileItem projectFile path)
                    else
                        Ok()
                    |> finish)

    let applyFileOperation projectRoot operation =
        try
            applyFileOperationUnchecked projectRoot operation
        with ex ->
            Error ex.Message
