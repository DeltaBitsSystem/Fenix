namespace Fenix.IDE

open System
open System.IO
open System.Text.Json
open System.Xml.Linq
open System.Threading
open System.Text.RegularExpressions
open Fenix.Designer
open Fenix.Dsl

module LocalTools =
    let request executable arguments directory =
        { FileName = executable
          Arguments = arguments
          WorkingDirectory = directory
          MaxRetainedLines = ProcessRunner.defaultMaxRetainedLines
          Environment = Map.empty }

    let testRequestWith (filter: string option) (project: string) =
        try
            let directory = Path.GetDirectoryName(Path.GetFullPath project)

            let rec nearestProps directory =
                let candidate = Path.Combine(directory, "Directory.Build.props")

                if File.Exists candidate then
                    [ candidate ]
                else
                    match Directory.GetParent directory with
                    | null -> []
                    | parent -> nearestProps parent.FullName

            let documents = project :: nearestProps directory |> List.map XDocument.Load

            let packages =
                documents
                |> Seq.collect (fun document -> document.Descendants())
                |> Seq.filter (fun item -> item.Name.LocalName = "PackageReference")
                |> Seq.choose (fun item ->
                    match item.Attribute(XName.Get "Include") with
                    | null -> None
                    | value -> Some value.Value)
                |> Set.ofSeq


            let filterArguments =
                match filter with
                | Some value when not (String.IsNullOrWhiteSpace value) -> [ "--filter"; value.Trim() ]
                | _ -> []

            if packages.Contains "Expecto" then
                Ok(
                    request
                        "dotnet"
                        ([ "run"; "--project"; project; "--" ] @ filterArguments @ [ "--summary" ])
                        directory
                )
            elif packages.Contains "Microsoft.NET.Test.Sdk" then
                Ok(request "dotnet" ([ "test"; project; "--nologo" ] @ filterArguments) directory)
            else
                Error
                    "No hay runner declarado: selecciona un .fsproj con Expecto o Microsoft.NET.Test.Sdk. No se ejecutaron tests."
        with ex ->
            Error ex.Message

    let testRequest (project: string) = testRequestWith None project

    let gitRequest directory arguments =
        request "git" ([ "--no-pager"; "-C"; directory ] @ arguments) directory

    let gitStatus directory =
        gitRequest directory [ "status"; "--short"; "--untracked-files=normal"; "--"; "." ]

    let gitDiff directory =
        gitRequest directory [ "diff"; "--no-ext-diff"; "--no-textconv"; "HEAD"; "--"; "." ]

    let packageRequest project action package version =
        let directory = Path.GetDirectoryName(Path.GetFullPath project)

        let valid (value: string) =
            not (String.IsNullOrWhiteSpace value)
            && (value |> Seq.forall (fun c -> Char.IsLetterOrDigit c || ".-_+".Contains c))

        if not (valid package) then
            Error "Identificador de paquete inválido."
        elif action = "remove" then
            Ok(request "dotnet" [ "remove"; project; "package"; package ] directory)
        elif (action = "add" || action = "update") && valid version then
            Ok(request "dotnet" [ "add"; project; "package"; package; "--version"; version ] directory)
        else
            Error "Seleccioná add, update o remove y una versión exacta."

    let packageList project =
        request "dotnet" [ "list"; project; "package"; "--include-transitive" ] (Path.GetDirectoryName project)

    let packageSearch directory query =
        request "dotnet" [ "package"; "search"; query; "--take"; "20"; "--format"; "json" ] directory

    let verifyTestResult request (result: ProcessResult) =
        let expecto = request.Arguments |> List.contains "--summary"
        let vstest = request.Arguments |> List.tryHead = Some "test"

        if expecto || vstest then
            let output = result.Output |> List.map (fun line -> line.Text) |> String.concat "\n"
            let output = Regex.Replace(output, "\u001b\\[[0-9;?]*[A-Za-z]", "")
            let pattern = if expecto then @"(\d+)\s+tests run" else @"Total:\s*(\d+)"

            let count =
                Regex.Match(output, pattern, RegexOptions.CultureInvariant ||| RegexOptions.IgnoreCase)

            if
                result.ExitCode = 0
                && not result.Cancelled
                && (not count.Success || count.Groups.[1].Value = "0")
            then
                { result with
                    ExitCode = -1
                    Error = Some "El runner no informo tests ejecutados; no se considera exito." }
            else
                result
        else
            result

    let run onOutput cancellation request =
        let first =
            ProcessRunner.run onOutput cancellation request |> verifyTestResult request

        match request.FileName, request.Arguments with
        | "dotnet", ("add" | "remove") :: project :: "package" :: _ when
            first.ExitCode = 0 && not first.Cancelled && first.Error.IsNone
            ->
            let followup arguments previous =
                if previous.ExitCode <> 0 || previous.Cancelled || previous.Error.IsSome then
                    previous
                else
                    onOutput
                        { Stream = StandardOutput
                          Text = "$ dotnet " + String.concat " " arguments }

                    let next =
                        ProcessRunner.run onOutput cancellation { request with Arguments = arguments }

                    { next with
                        Output =
                            (previous.Output @ next.Output)
                            |> List.rev
                            |> List.truncate request.MaxRetainedLines
                            |> List.rev }

            first
            |> followup [ "restore"; project; "--nologo" ]
            |> followup [ "build"; project; "--no-restore"; "--nologo" ]
        | _ -> first

    let resultJson (result: ProcessResult) =
        JsonSerializer.SerializeToElement
            {| exitCode = result.ExitCode
               success = result.ExitCode = 0 && not result.Cancelled && result.Error.IsNone
               cancelled = result.Cancelled
               error = result.Error |> Option.toObj
               output = result.Output |> List.map (fun line -> line.Text) |}

    let execute request =
        run ignore CancellationToken.None request |> resultJson |> Ok

type WorkspaceWrite =
    { Path: string
      ExpectedText: string option
      Text: string }

module BufferProtection =
    let saveBatch (writes: WorkspaceWrite list) (project: FenixProject) =
        let validate write =
            ProjectSystem.loadOptionalFile write.Path project
            |> Result.bind (fun current ->
                if current = write.ExpectedText then
                    Ok()
                else
                    Error(sprintf "Conflicto externo en %s; guardado bloqueado." write.Path))

        let rec rollback written errors =
            match written with
            | [] -> errors
            | write :: rest ->
                let result =
                    ProjectSystem.loadOptionalFile write.Path project
                    |> Result.bind (fun current ->
                        if current <> Some write.Text then
                            Error(sprintf "No se revirtio %s: cambio despues del guardado." write.Path)
                        else
                            match write.ExpectedText with
                            | Some previous -> ProjectSystem.saveFile write.Path previous project
                            | None ->
                                ProjectSystem.resolvePath project.RootPath write.Path
                                |> Result.bind (fun path ->
                                    try
                                        File.Delete path
                                        Ok()
                                    with ex ->
                                        Error ex.Message))

                rollback
                    rest
                    (match result with
                     | Ok() -> errors
                     | Error message -> message :: errors)

        let rec commit written pending =
            match pending with
            | [] -> Ok()
            | write :: rest ->
                match
                    validate write
                    |> Result.bind (fun () -> ProjectSystem.saveFile write.Path write.Text project)
                with
                | Ok() -> commit (write :: written) rest
                | Error message ->
                    let errors = rollback written [ message ]
                    Error(String.concat "\n" (List.rev errors))

        let paths =
            Collections.Generic.HashSet<string>(
                if OperatingSystem.IsWindows() then
                    StringComparer.OrdinalIgnoreCase
                else
                    StringComparer.Ordinal
            )

        writes
        |> List.fold
            (fun result write ->
                result
                |> Result.bind (fun () ->
                    ProjectSystem.resolvePath project.RootPath write.Path
                    |> Result.bind (fun path ->
                        if paths.Add path then
                            validate write
                        else
                            Error "La transaccion contiene rutas duplicadas.")))
            (Ok())
        |> Result.bind (fun () -> commit [] writes)

    let save relativePath expected content project =
        saveBatch
            [ { Path = relativePath
                ExpectedText = expected
                Text = content } ]
            project

module LocalFormatter =
    let workingDirectory projectRoot =
        let rec hasManifest directory =
            let manifest = Path.Combine(directory, ".config", "dotnet-tools.json")

            if File.Exists manifest then
                try
                    use document = JsonDocument.Parse(File.ReadAllText manifest)

                    match document.RootElement.GetProperty("tools").TryGetProperty "fantomas" with
                    | true, _ -> true
                    | _ -> false
                with _ ->
                    false
            else
                match Directory.GetParent directory with
                | null -> false
                | parent -> hasManifest parent.FullName

        if hasManifest projectRoot then
            projectRoot
        else
            Path.GetFullPath(Path.Combine(__SOURCE_DIRECTORY__, "../.."))

    let formatWithCancellation cancellation (project: FenixProject) relativePath (text: string) =
        ProjectSystem.resolvePath project.RootPath relativePath
        |> Result.bind (fun source ->
            let extension =
                match Path.GetExtension source with
                | ".fsi" -> ".fsi"
                | ".fsx" -> ".fsx"
                | _ -> ".fs"

            let temporary =
                Path.Combine(Path.GetDirectoryName source, ".fenix-format-" + Guid.NewGuid().ToString("N") + extension)

            try
                try
                    File.WriteAllText(temporary, text)

                    let request =
                        LocalTools.request "dotnet" [ "fantomas"; temporary ] (workingDirectory project.RootPath)

                    let result = ProcessRunner.run ignore cancellation request

                    if result.ExitCode = 0 && result.Error.IsNone && not result.Cancelled then
                        Ok(File.ReadAllText temporary)
                    elif result.Cancelled then
                        Error "El formato excedio el limite de 30 segundos y fue cancelado."
                    else
                        Error(
                            "Fantomas local no disponible o fallo: "
                            + (result.Output |> List.map (fun line -> line.Text) |> String.concat "\n")
                        )
                finally
                    if File.Exists temporary then
                        File.Delete temporary
            with ex ->
                Error ex.Message)

    let format project relativePath text =
        use timeout = new CancellationTokenSource(TimeSpan.FromSeconds 30.0)
        formatWithCancellation timeout.Token project relativePath text

module DesktopWorkspace =
    let private createUnchecked path name =
        ProjectSystem.createProjectAt path name
        |> Result.bind (fun opened ->
            let snapshot = opened.Snapshot
            let toolkit = Path.GetFullPath(Path.Combine(__SOURCE_DIRECTORY__, "../.."))
            let feed = ProjectSystem.FenixPackages.tryFeed ()

            let file path kind =
                { RelativePath = path
                  Kind = kind
                  IsOpen = path = "Program.fs"
                  IsDirty = false }

            let project =
                { Name = snapshot.Name
                  RootPath = snapshot.RootPath
                  ProjectFilePath = None
                  ToolkitRootPath = if feed.IsSome then None else Some toolkit
                  Files =
                    [ file "MainFormView.Generated.fs" FSharp
                      file "Program.fs" FSharp
                      file "MainForm.fenix.json" Designer ]
                  ActiveFile = Some "Program.fs" }

            DesignerSerializer.serialize DesignerState.initial.RootNode
            |> Result.bind (fun design ->
                CodeGenerator.generateViewModule "MainFormView" DesignerState.initial.RootNode
                |> Result.bind (fun code ->
                    let writes =
                        [ { Path = "MainForm.fenix.json"
                            ExpectedText = None
                            Text = design }
                          { Path = "MainFormView.Generated.fs"
                            ExpectedText = None
                            Text = code }
                          { Path = "Program.fs"
                            ExpectedText = Some(File.ReadAllText(Path.Combine(project.RootPath, "Program.fs")))
                            Text = CodeGenerator.applicationModuleFor snapshot.Name }
                          { Path = Path.GetFileName snapshot.ProjectFilePath
                            ExpectedText = Some(File.ReadAllText snapshot.ProjectFilePath)
                            Text =
                              match feed with
                              | Some _ -> ProjectSystem.FenixPackages.fsproj project
                              | None -> ProjectSystem.generateFsproj project } ]
                        @ (feed
                           |> Option.map (fun feed ->
                               { Path = "nuget.config"
                                 ExpectedText = None
                                 Text = ProjectSystem.FenixPackages.nugetConfig feed })
                           |> Option.toList)

                    BufferProtection.saveBatch writes project
                    |> Result.bind (fun () -> ProjectSystem.openProject snapshot.ProjectFilePath))))

    let create path name =
        try
            createUnchecked path name
        with ex ->
            Error ex.Message

module DesignerWorkspace =
    let add (project: FenixProject) =
        try
            let designPath, generatedPath = "MainForm.fenix.json", "MainFormView.Generated.fs"

            if
                [ designPath; generatedPath ]
                |> List.exists (fun path -> File.Exists(Path.Combine(project.RootPath, path)))
            then
                Error "El diseño o la vista generada ya existen; no se sobrescribieron."
            else
                match project.ProjectFilePath with
                | None -> Error "Guarda el proyecto antes de agregar un diseño."
                | Some projectFile ->
                    let root = DesignerState.initial.RootNode

                    DesignerSerializer.serialize root
                    |> Result.bind (fun design ->
                        CodeGenerator.generateViewModule "MainFormView" root
                        |> Result.bind (fun code ->
                            let originalProject = File.ReadAllText projectFile
                            let document = XDocument.Parse originalProject

                            let item =
                                XElement(XName.Get "Compile", XAttribute(XName.Get "Include", generatedPath))

                            match
                                document.Descendants()
                                |> Seq.tryFind (fun element -> element.Name.LocalName = "Compile")
                            with
                            | Some first -> first.AddBeforeSelf item
                            | None -> document.Root.Add(XElement(XName.Get "ItemGroup", item))

                            let toolkit = Path.GetFullPath(Path.Combine(__SOURCE_DIRECTORY__, "../.."))
                            let reference = Path.Combine(toolkit, "src/Fenix.Controls/Fenix.Controls.fsproj")

                            let referencesFenixPackage =
                                document.Descendants()
                                |> Seq.exists (fun element ->
                                    element.Name.LocalName = "PackageReference"
                                    && (string (element.Attribute(XName.Get "Include")))
                                        .StartsWith("Fenix", StringComparison.Ordinal))

                            if not referencesFenixPackage && not (File.Exists reference) then
                                Error "No se encontro Fenix.Controls para compilar la vista."
                            else
                                if not referencesFenixPackage then
                                    document.Root.Add(
                                        XElement(
                                            XName.Get "ItemGroup",
                                            XElement(
                                                XName.Get "ProjectReference",
                                                XAttribute(XName.Get "Include", reference)
                                            )
                                        )
                                    )

                                BufferProtection.saveBatch
                                    [ { Path = designPath
                                        ExpectedText = None
                                        Text = design }
                                      { Path = generatedPath
                                        ExpectedText = None
                                        Text = code }
                                      { Path = Path.GetFileName projectFile
                                        ExpectedText = Some originalProject
                                        Text = document.ToString() } ]
                                    project
                                |> Result.bind (fun () -> ProjectSystem.openProject projectFile)))
        with ex ->
            Error ex.Message

type WorkspaceMatch =
    { Path: string
      Line: int
      Column: int
      Preview: string }

module WorkspaceSearch =
    let find query (files: (string * string) list) =
        if String.IsNullOrWhiteSpace query then
            []
        else
            [ for path, content in files do
                  let lines = content.Replace("\r\n", "\n").Split '\n'

                  for index = 0 to lines.Length - 1 do
                      let mutable offset = 0
                      let mutable searching = true

                      while searching do
                          let found = lines.[index].IndexOf(query, offset, StringComparison.OrdinalIgnoreCase)

                          if found < 0 then
                              searching <- false
                          else
                              yield
                                  { Path = path
                                    Line = index + 1
                                    Column = found + 1
                                    Preview = lines.[index].Trim() }

                              offset <- found + query.Length ]
            |> List.truncate 1000

type StudioLayout =
    { SidebarWidth: float32
      RightPanelWidth: float32
      BottomHeight: float32
      Editor: float32
      BottomVisible: bool
      AgentVisible: bool
      FontSize: float32
      ThemeRecipe: string
      ThemeAccent: string
      ThemeDensity: string
      TestProject: string
      Configuration: string
      DesignerZoom: float32
      ShowGrid: bool
      WorkspaceMode: string
      SidePanel: string
      Language: string
      TaskRounds: int
      TaskOutputTokens: int
      TaskMinutes: int
      TaskPatches: int }

module StudioLayout =
    let private accentHex (color: Fenix.Core.Color) =
        sprintf "#%02X%02X%02X" color.R color.G color.B

    let defaults =
        { SidebarWidth = 260f
          RightPanelWidth = 340f
          BottomHeight = 200f
          Editor = 0.5f
          BottomVisible = true
          AgentVisible = true
          FontSize = 14f
          ThemeRecipe = ThemeRecipe.ember.Name
          ThemeAccent = accentHex ThemeRecipe.ember.Accent
          ThemeDensity = "Comfortable"
          TestProject = ""
          Configuration = "Debug"
          DesignerZoom = 1f
          ShowGrid = true
          WorkspaceMode = "CodeView"
          SidePanel = "TasksPanel"
          Language = "es"
          TaskRounds = TaskLimits.defaults.MaxRounds
          TaskOutputTokens = TaskLimits.defaults.MaxOutputTokens
          TaskMinutes = TaskLimits.defaults.MaxMinutes
          TaskPatches = TaskLimits.defaults.MaxPatches }

    let private path root =
        ProjectSystem.metadataPath root "studio.json" |> Result.defaultWith invalidOp

    let private valid ratio =
        Single.IsFinite ratio && ratio >= 0.1f && ratio <= 0.9f

    let load root =
        try
            let json = File.ReadAllText(path root)
            let layout = JsonSerializer.Deserialize<StudioLayout>(json)
            use document = JsonDocument.Parse json

            let layout =
                match document.RootElement.TryGetProperty "ShowGrid" with
                | true, _ -> layout
                | _ -> { layout with ShowGrid = true }

            let layout =
                match document.RootElement.TryGetProperty "AgentVisible" with
                | true, _ -> layout
                | _ -> { layout with AgentVisible = true }

            let layout =
                { layout with
                    Language = Loc.code (Loc.ofCode layout.Language) }

            let recipe =
                match document.RootElement.TryGetProperty "ThemeRecipe" with
                | true, value when value.ValueKind = JsonValueKind.String ->
                    ThemeRecipe.tryFind (value.GetString()) |> Option.defaultValue ThemeRecipe.ember
                | _ ->
                    match document.RootElement.TryGetProperty "ThemeVariant" with
                    | true, value when value.ValueKind = JsonValueKind.String && value.GetString() = "Light" ->
                        ThemeRecipe.paper
                    | _ -> ThemeRecipe.ember

            let layout =
                { layout with
                    ThemeRecipe = recipe.Name
                    ThemeAccent =
                        if Themes.tryAccent layout.ThemeAccent |> Option.isSome then
                            layout.ThemeAccent
                        else
                            accentHex recipe.Accent
                    ThemeDensity =
                        if layout.ThemeDensity = "Compact" then
                            "Compact"
                        else
                            "Comfortable" }

            let layout =
                { layout with
                    TaskRounds =
                        if layout.TaskRounds >= 4 then
                            layout.TaskRounds
                        else
                            TaskLimits.defaults.MaxRounds
                    TaskOutputTokens =
                        if layout.TaskOutputTokens >= 4_000 then
                            layout.TaskOutputTokens
                        else
                            TaskLimits.defaults.MaxOutputTokens
                    TaskMinutes =
                        if layout.TaskMinutes >= 1 then
                            layout.TaskMinutes
                        else
                            TaskLimits.defaults.MaxMinutes
                    TaskPatches =
                        if layout.TaskPatches >= 4 then
                            layout.TaskPatches
                        else
                            TaskLimits.defaults.MaxPatches }

            let pixels value fallback =
                if Single.IsFinite value && value >= 120f && value <= 4000f then
                    value
                else
                    fallback

            { layout with
                SidebarWidth = pixels layout.SidebarWidth defaults.SidebarWidth
                RightPanelWidth = pixels layout.RightPanelWidth defaults.RightPanelWidth
                BottomHeight = pixels layout.BottomHeight defaults.BottomHeight
                Editor =
                    if valid layout.Editor then
                        layout.Editor
                    else
                        defaults.Editor }
        with _ ->
            defaults

    let save root layout =
        try
            let destination = path root
            Directory.CreateDirectory(Path.GetDirectoryName destination) |> ignore
            let temporary = destination + "." + Guid.NewGuid().ToString("N") + ".tmp"

            try
                File.WriteAllText(temporary, JsonSerializer.Serialize layout)
                File.Move(temporary, destination, true)
                Ok()
            finally
                if File.Exists temporary then
                    File.Delete temporary
        with ex ->
            Error ex.Message
