namespace Fenix.IDE

open System
open System.IO
open System.Text.Json
open System.Text.Json.Nodes
open System.Threading
open Fenix.Ai
open Fenix.Controls.Editor
open Fenix.Designer

type CommandParamType =
    | TextParameter
    | BooleanParameter
    | JsonParameter

type CommandParam =
    { Name: string
      Type: CommandParamType
      Required: bool
      Description: string }

type Command =
    { Id: string
      Summary: string
      Parameters: CommandParam list
      Validate: JsonElement -> Result<unit, string>
      Execute: JsonElement -> Result<JsonElement, string> }

type CommandError = { Code: string; Message: string }

module TextSearch =
    let findMatches (query: string) (caseSensitive: bool) (lines: string array) : Position list =
        if String.IsNullOrEmpty query then
            []
        else
            let comparison =
                if caseSensitive then
                    StringComparison.Ordinal
                else
                    StringComparison.OrdinalIgnoreCase

            [ for lineIndex = 0 to lines.Length - 1 do
                  let line = lines.[lineIndex]
                  let mutable startIndex = 0
                  let mutable matchIndex = line.IndexOf(query, startIndex, comparison)

                  while matchIndex >= 0 do
                      yield
                          { Line = lineIndex
                            Column = matchIndex }

                      startIndex <- matchIndex + max 1 query.Length
                      matchIndex <- line.IndexOf(query, startIndex, comparison) ]

module Commands =
    let private parseJson (text: string) =
        try
            let text = if String.IsNullOrWhiteSpace text then "{}" else text

            use document = JsonDocument.Parse text
            Ok(document.RootElement.Clone())
        with :? JsonException as ex ->
            Error ex.Message

    let private parseElement (json: string) =
        use document = JsonDocument.Parse json
        document.RootElement.Clone()

    let private jsonString (value: string) = JsonSerializer.SerializeToElement value
    let private jsonInt (value: int) = JsonSerializer.SerializeToElement value
    let private jsonBool (value: bool) = JsonSerializer.SerializeToElement value

    let private jsonStringOption value =
        match value with
        | Some text -> jsonString text
        | None -> parseElement "null"

    let private jsonObject (fields: (string * JsonElement) list) =
        let result = JsonObject()

        for name, value in fields do
            result.[name] <- JsonNode.Parse(value.GetRawText())

        parseElement (result.ToJsonString())

    let private jsonArray (items: JsonElement list) =
        let result = JsonArray()

        for item in items do
            result.Add(JsonNode.Parse(item.GetRawText()))

        parseElement (result.ToJsonString())

    let private tryProperty (name: string) (input: JsonElement) =
        match input.TryGetProperty name with
        | true, value when value.ValueKind <> JsonValueKind.Null -> Some value
        | _ -> None

    let private parameter (name: string) (kind: CommandParamType) (required: bool) (description: string) =
        { Name = name
          Type = kind
          Required = required
          Description = description }

    let private validateParameter (parameter: CommandParam) (input: JsonElement) =
        match tryProperty parameter.Name input with
        | None when parameter.Required -> Error(sprintf "Falta el parametro obligatorio '%s'." parameter.Name)
        | None -> Ok()
        | Some value ->
            match parameter.Type, value.ValueKind with
            | TextParameter, JsonValueKind.String -> Ok()
            | BooleanParameter, (JsonValueKind.True | JsonValueKind.False) -> Ok()
            | JsonParameter, _ -> Ok()
            | TextParameter, _ -> Error(sprintf "El parametro '%s' debe ser texto." parameter.Name)
            | BooleanParameter, _ -> Error(sprintf "El parametro '%s' debe ser booleano." parameter.Name)

    let private validateParameters (parameters: CommandParam list) (input: JsonElement) =
        if input.ValueKind <> JsonValueKind.Object then
            Error "Los parametros deben ser un objeto JSON."
        else
            let known = parameters |> List.map (fun parameter -> parameter.Name) |> Set.ofList

            let unknown =
                input.EnumerateObject()
                |> Seq.map (fun property -> property.Name)
                |> Seq.filter (fun name -> not (Set.contains name known))
                |> Seq.sort
                |> Seq.truncate 1
                |> Seq.toList

            match unknown with
            | name :: _ -> Error(sprintf "Parametro desconocido: '%s'." name)
            | [] ->
                parameters
                |> List.fold
                    (fun result parameter -> result |> Result.bind (fun () -> validateParameter parameter input))
                    (Ok())

    let private command
        (id: string)
        (summary: string)
        (parameters: CommandParam list)
        (validate: JsonElement -> Result<unit, string>)
        (execute: JsonElement -> Result<JsonElement, string>)
        =
        { Id = id
          Summary = summary
          Parameters = parameters
          Validate = fun input -> validateParameters parameters input |> Result.bind (fun () -> validate input)
          Execute = execute }

    let rec private countNodes (node: DesignerNode) =
        1 + (node.Children |> List.sumBy countNodes)

    let private workspaceName (path: string) =
        let name = Path.GetFileName path

        if name.EndsWith(".fenix.json", StringComparison.OrdinalIgnoreCase) then
            name.Substring(0, name.Length - ".fenix.json".Length)
        else
            Path.GetFileNameWithoutExtension name

    module ProjectActions =
        let private recordRecent projectRoot =
            ProjectSystem.Recent.add (ProjectSystem.Recent.defaultPath ()) ProjectSystem.maxRecentProjects projectRoot
            |> ignore

            IdeRuntime.setActiveProject (Some projectRoot)

        let createProject (path: string) (name: string option) =
            ProjectSystem.createProjectAt path name
            |> Result.map (fun opened ->
                recordRecent opened.Snapshot.RootPath
                opened)

        let createDesktopProject path name =
            DesktopWorkspace.create path name
            |> Result.map (fun opened ->
                recordRecent opened.Snapshot.RootPath
                opened)

        let openProject (path: string) =
            ProjectSystem.openProject path
            |> Result.map (fun opened ->
                recordRecent opened.Snapshot.RootPath
                opened)

        let saveWorkspace (path: string) (state: WorkspaceState) =
            ProjectSystem.projectRootOf path
            |> Result.bind (fun root -> ProjectSystem.Workspace.save root state |> Result.map (fun () -> root))

        let applyFileOperation (projectRoot: string) (operation: FileOperation) =
            ProjectSystem.applyFileOperation projectRoot operation

    let private projectSnapshotJson (snapshot: ProjectSnapshot) (workspace: WorkspaceState) =
        jsonObject
            [ "kind", jsonString "project"
              "name", jsonString snapshot.Name
              "root", jsonString snapshot.RootPath
              "projectFile", jsonString snapshot.ProjectFilePath
              "files", jsonArray (snapshot.Files |> List.map jsonString)
              "designDocument", jsonStringOption snapshot.DesignDocument
              "workspace", parseElement (ProjectSystem.Workspace.toJsonString workspace) ]

    let private projectCreate =
        command
            "project.create"
            "Crea un proyecto F# con Program.fs, .fsproj y estado de workspace."
            [ parameter "path" TextParameter true "Directorio destino del proyecto."
              parameter "name" TextParameter false "Nombre del proyecto (por defecto el del directorio)." ]
            (fun input ->
                if String.IsNullOrWhiteSpace(input.GetProperty("path").GetString()) then
                    Error "El parametro 'path' no puede estar vacio."
                else
                    match tryProperty "name" input with
                    | Some value when String.IsNullOrWhiteSpace(value.GetString()) ->
                        Error "El parametro 'name' no puede estar vacio."
                    | _ -> Ok())
            (fun input ->
                let path = input.GetProperty("path").GetString()

                let name =
                    match tryProperty "name" input with
                    | Some value -> Some(value.GetString())
                    | None -> None

                ProjectActions.createProject path name
                |> Result.map (fun opened -> projectSnapshotJson opened.Snapshot opened.Workspace))

    let private projectCreateDesktop =
        { projectCreate with
            Id = "project.createDesktop"
            Summary = "Crea una aplicacion Fenix nativa con diseño y vista generada separada."
            Execute =
                fun input ->
                    let path = input.GetProperty("path").GetString()
                    let name = tryProperty "name" input |> Option.map (fun value -> value.GetString())

                    ProjectActions.createDesktopProject path name
                    |> Result.map (fun opened -> projectSnapshotJson opened.Snapshot opened.Workspace) }

    let private projectOpenProject (path: string) =
        ProjectActions.openProject path
        |> Result.map (fun opened -> projectSnapshotJson opened.Snapshot opened.Workspace)

    let private projectOpen =
        command
            "project.open"
            "Abre un documento de diseno o un proyecto .fsproj y devuelve su contenido."
            [ parameter "path" TextParameter true "Ruta del documento (.fenix.json) o del proyecto." ]
            (fun input ->
                if String.IsNullOrWhiteSpace(input.GetProperty("path").GetString()) then
                    Error "El parametro 'path' no puede estar vacio."
                else
                    Ok())
            (fun input ->
                let path = input.GetProperty("path").GetString()

                if path.EndsWith(".fenix.json", StringComparison.OrdinalIgnoreCase) then
                    DesignCli.loadDocument path
                    |> Result.bind (fun root ->
                        DesignCli.serializeDocument root
                        |> Result.bind (fun json ->
                            parseJson json
                            |> Result.map (fun document ->
                                jsonObject
                                    [ "path", jsonString (Path.GetFullPath path)
                                      "name", jsonString (workspaceName path)
                                      "document", document ])))
                else
                    projectOpenProject path)

    let private projectSaveWorkspace =
        command
            "project.saveWorkspace"
            "Guarda el estado del workspace del proyecto de forma atomica."
            [ parameter "path" TextParameter true "Directorio del proyecto o su archivo .fsproj."
              parameter "openTabs" JsonParameter false "Lista JSON de rutas relativas de pestanas abiertas."
              parameter "activeFile" TextParameter false "Ruta relativa del archivo activo." ]
            (fun input ->
                let validTabs =
                    match tryProperty "openTabs" input with
                    | None -> Ok()
                    | Some value when value.ValueKind <> JsonValueKind.Array ->
                        Error "El parametro 'openTabs' debe ser una lista JSON."
                    | Some value ->
                        let invalid =
                            value.EnumerateArray()
                            |> Seq.tryFind (fun item -> item.ValueKind <> JsonValueKind.String)

                        match invalid with
                        | Some _ -> Error "El parametro 'openTabs' debe contener solo textos."
                        | None -> Ok()

                validTabs
                |> Result.bind (fun () ->
                    match tryProperty "activeFile" input with
                    | Some value when String.IsNullOrWhiteSpace(value.GetString()) ->
                        Error "El parametro 'activeFile' no puede estar vacio."
                    | _ -> Ok()))
            (fun input ->
                let path = input.GetProperty("path").GetString()

                let workspace =
                    ProjectSystem.projectRootOf path
                    |> Result.map ProjectSystem.Workspace.load
                    |> Result.defaultValue ProjectSystem.Workspace.empty

                let openTabs =
                    match tryProperty "openTabs" input with
                    | Some value ->
                        [ for item in value.EnumerateArray() do
                              yield item.GetString() ]
                    | None -> workspace.OpenTabs

                let activeFile =
                    match tryProperty "activeFile" input with
                    | Some value -> Some(value.GetString())
                    | None -> workspace.ActiveFile

                let state =
                    { Version = ProjectSystem.workspaceVersion
                      OpenTabs = openTabs
                      ActiveFile = activeFile }

                ProjectActions.saveWorkspace path state
                |> Result.map (fun root ->
                    let saved = ProjectSystem.Workspace.load root

                    jsonObject
                        [ "path", jsonString (ProjectSystem.workspacePath root)
                          "version", jsonInt ProjectSystem.workspaceVersion
                          "openTabs", jsonArray (saved.OpenTabs |> List.map jsonString)
                          "activeFile", jsonStringOption saved.ActiveFile ]))

    let private projectSave =
        command
            "project.save"
            "Guarda un documento de diseño Fenix en disco con escritura atomica."
            [ parameter "path" TextParameter true "Ruta del documento de diseño."
              parameter "document" JsonParameter true "Documento de diseño serializado como objeto JSON." ]
            (fun input ->
                input.GetProperty("document").GetRawText()
                |> DesignerSerializer.deserialize
                |> Result.map ignore)
            (fun input ->
                let path = input.GetProperty("path").GetString()

                input.GetProperty("document").GetRawText()
                |> DesignerSerializer.deserialize
                |> Result.bind (DesignCli.saveDocument path)
                |> Result.map (fun (fullPath, _) -> jsonObject [ "path", jsonString fullPath ]))

    let private validateModuleName (input: JsonElement) =
        match tryProperty "moduleName" input with
        | Some value when String.IsNullOrWhiteSpace(value.GetString()) ->
            Error "El parametro 'moduleName' no puede estar vacio."
        | _ -> Ok()

    let private exportCommand =
        command
            "export"
            "Genera la vista F# de un diseño sin escribir archivos."
            [ parameter "document" TextParameter false "Ruta del documento de diseño."
              parameter "design" JsonParameter false "Documento de diseño serializado como objeto JSON."
              parameter "moduleName" TextParameter false "Nombre del modulo F# generado (por defecto MainFormView)." ]
            (fun input ->
                let source =
                    match tryProperty "document" input, tryProperty "design" input with
                    | Some _, Some _ -> Error "Usa 'document' o 'design', no ambos."
                    | None, None -> Error "Falta el parametro 'document' o 'design'."
                    | Some _, None -> Ok()
                    | None, Some design -> DesignerSerializer.deserialize (design.GetRawText()) |> Result.map ignore

                source |> Result.bind (fun () -> validateModuleName input))
            (fun input ->
                let moduleName =
                    match tryProperty "moduleName" input with
                    | Some value -> value.GetString()
                    | None -> "MainFormView"

                let root =
                    match tryProperty "design" input with
                    | Some design -> DesignerSerializer.deserialize (design.GetRawText())
                    | None -> DesignCli.loadDocument (input.GetProperty("document").GetString())

                root
                |> Result.bind (CodeGenerator.generateViewModule moduleName)
                |> Result.map (fun code -> jsonObject [ "moduleName", jsonString moduleName; "code", jsonString code ]))

    let private designValidate =
        command
            "design.validate"
            "Valida un documento de diseño y cuenta sus nodos."
            [ parameter "document" TextParameter true "Ruta del documento de diseño." ]
            (fun _ -> Ok())
            (fun input ->
                let path = input.GetProperty("document").GetString()

                DesignCli.loadDocument path
                |> Result.map (fun root ->
                    jsonObject
                        [ "valid", jsonBool true
                          "path", jsonString (Path.GetFullPath path)
                          "nodes", jsonInt (countNodes root) ]))

    let private designSchema =
        command
            "design.schema"
            "Devuelve el catalogo tipado de controles, propiedades y operaciones de diseno."
            [ parameter "control" TextParameter false "Filtra por nombre de ControlKind (por ejemplo Button)." ]
            (fun _ -> Ok())
            (fun input ->
                let control =
                    tryProperty "control" input |> Option.map (fun value -> value.GetString())

                DesignCatalog.schemaJson control |> parseJson)

    let private designInspect =
        command
            "design.inspect"
            "Devuelve el documento de diseño normalizado."
            [ parameter "document" TextParameter true "Ruta del documento de diseño." ]
            (fun _ -> Ok())
            (fun input ->
                let path = input.GetProperty("document").GetString()

                DesignCli.loadDocument path
                |> Result.bind DesignCli.serializeDocument
                |> Result.bind (fun json ->
                    parseJson json
                    |> Result.map (fun document ->
                        jsonObject [ "path", jsonString (Path.GetFullPath path); "document", document ])))

    let private designApply =
        command
            "design.apply"
            "Aplica operaciones al documento de diseño y lo guarda."
            [ parameter "document" TextParameter true "Ruta del documento de diseño."
              parameter "operations" JsonParameter true "Lista JSON de operaciones del documento." ]
            (fun input ->
                let operations = input.GetProperty("operations")

                if operations.ValueKind <> JsonValueKind.Array then
                    Error "El parametro 'operations' debe ser una lista JSON."
                else
                    DesignerCommands.deserialize (operations.GetRawText()) |> Result.map ignore)
            (fun input ->
                let path = input.GetProperty("document").GetString()
                let operations = input.GetProperty("operations").GetRawText()

                DesignCli.loadDocument path
                |> Result.bind (fun root -> DesignCli.applyOperationsJson operations root)
                |> Result.bind (DesignCli.saveDocument path)
                |> Result.map (fun (fullPath, json) ->
                    jsonObject [ "path", jsonString fullPath; "document", parseElement json ]))

    let private designExport =
        command
            "design.export"
            "Genera la vista F# de un documento y la escribe en un archivo nuevo."
            [ parameter "document" TextParameter true "Ruta del documento de diseño."
              parameter "output" TextParameter true "Ruta del archivo F# de salida; no debe existir." ]
            (fun _ -> Ok())
            (fun input ->
                let path = input.GetProperty("document").GetString()
                let output = input.GetProperty("output").GetString()

                DesignCli.exportView path output
                |> Result.map (fun fullPath -> jsonObject [ "path", jsonString fullPath ]))

    let private inspectApp =
        command
            "inspect.app"
            "Ejecuta una app Fenix en modo inspeccion y devuelve su arbol semantico, medida y captura opcional."
            [ parameter "project" TextParameter true "Archivo .fsproj de la app candidata."
              parameter "output" TextParameter false "Ruta del reporte JSON (por defecto temporal)."
              parameter "size" TextParameter false "Tamano de layout WxH para el fallback headless."
              parameter "capture" TextParameter false "Ruta PPM opcional de captura." ]
            (fun input ->
                if String.IsNullOrWhiteSpace(input.GetProperty("project").GetString()) then
                    Error "El parametro 'project' no puede estar vacio."
                else
                    Ok())
            (fun input ->
                let project = input.GetProperty("project").GetString()

                let optional name =
                    tryProperty name input |> Option.map (fun value -> value.GetString())

                AppInspection.run project (optional "output") (optional "size") (optional "capture")
                |> Result.bind (fun report -> report.ToJsonString() |> parseJson))

    let private search =
        command
            "search"
            "Busca texto literal en un archivo y devuelve linea y columna."
            [ parameter "document" TextParameter true "Ruta del archivo donde buscar."
              parameter "query" TextParameter true "Texto literal a buscar."
              parameter "caseSensitive" BooleanParameter false "Distingue mayusculas y minusculas (por defecto false)." ]
            (fun input ->
                if String.IsNullOrEmpty(input.GetProperty("query").GetString()) then
                    Error "El parametro 'query' no puede estar vacio."
                else
                    Ok())
            (fun input ->
                let path = input.GetProperty("document").GetString()
                let query = input.GetProperty("query").GetString()

                let caseSensitive =
                    match tryProperty "caseSensitive" input with
                    | Some value -> value.GetBoolean()
                    | None -> false

                let matches = File.ReadAllLines path |> TextSearch.findMatches query caseSensitive

                let items =
                    matches
                    |> List.map (fun position ->
                        jsonObject [ "line", jsonInt position.Line; "column", jsonInt position.Column ])

                Ok(
                    jsonObject
                        [ "document", jsonString (Path.GetFullPath path)
                          "query", jsonString query
                          "caseSensitive", jsonBool caseSensitive
                          "count", jsonInt (List.length matches)
                          "matches", jsonArray items ]
                ))

    let private processOperationName operation =
        match operation with
        | BuildOperation -> "build"
        | RunOperation -> "run"

    let private processTarget (input: JsonElement) =
        let path =
            match tryProperty "project" input with
            | Some value -> value.GetString()
            | None ->
                IdeRuntime.activeProject ()
                |> Option.defaultValue (Directory.GetCurrentDirectory())

        ProcessRunner.resolveProject path

    let private processResultJson operation projectFile (result: ProcessResult) =
        let output =
            result.Output
            |> List.map (fun line ->
                jsonObject
                    [ "stream", jsonString (ProcessRunner.streamName line.Stream)
                      "text", jsonString line.Text ])

        let summaryLines =
            result.Output
            |> List.map (fun line -> line.Text)
            |> List.filter (String.IsNullOrWhiteSpace >> not)
            |> List.rev
            |> List.truncate 12
            |> List.rev

        let summary =
            match result.Error with
            | Some message -> message
            | None when result.Cancelled -> "Proceso cancelado."
            | None when result.ExitCode = 0 -> sprintf "%s completado." (processOperationName operation)
            | None -> summaryLines |> String.concat Environment.NewLine

        jsonObject
            [ "command", jsonString (processOperationName operation)
              "project", jsonString (Path.GetFullPath projectFile)
              "root", jsonString (Path.GetDirectoryName(Path.GetFullPath projectFile))
              "exitCode", jsonInt result.ExitCode
              "success", jsonBool (result.ExitCode = 0 && result.Error.IsNone && not result.Cancelled)
              "cancelled", jsonBool result.Cancelled
              "truncatedLines", jsonInt result.DroppedLines
              "summary", jsonString summary
              "output", jsonArray output ]

    let private runProcess (operation: ProcessOperation) (input: JsonElement) =
        processTarget input
        |> Result.bind (fun projectFile ->
            let token = IdeRuntime.beginRun ()

            try
                let result =
                    let configuration =
                        tryProperty "configuration" input
                        |> Option.map (fun value -> value.GetString())
                        |> Option.defaultValue "Debug"

                    ProcessRunner.run
                        ignore
                        token
                        (ProcessRunner.configuredRequest operation projectFile configuration)

                Ok(processResultJson operation projectFile result)
            finally
                IdeRuntime.completeRun token)

    let private validateProjectParameter (input: JsonElement) =
        match tryProperty "project" input with
        | Some value when String.IsNullOrWhiteSpace(value.GetString()) ->
            Error "El parametro 'project' no puede estar vacio."
        | _ -> Ok()

    let private buildCommand =
        command
            "build"
            "Compila el proyecto activo con dotnet build y devuelve el codigo de salida y la salida."
            [ parameter
                  "project"
                  TextParameter
                  false
                  "Directorio del proyecto o archivo .fsproj; por defecto el proyecto activo."
              parameter "configuration" TextParameter false "Configuracion MSBuild (por defecto Debug)." ]
            validateProjectParameter
            (fun input -> runProcess BuildOperation input)

    let private runCommand =
        command
            "run"
            "Ejecuta el proyecto activo con dotnet run y devuelve el codigo de salida y la salida."
            [ parameter
                  "project"
                  TextParameter
                  false
                  "Directorio del proyecto o archivo .fsproj; por defecto el proyecto activo."
              parameter "configuration" TextParameter false "Configuracion MSBuild (por defecto Debug)." ]
            validateProjectParameter
            (fun input -> runProcess RunOperation input)

    let private stopCommand =
        command "stop" "Detiene el proceso de compilacion o ejecucion activo." [] (fun _ -> Ok()) (fun _ ->
            let stopped = IdeRuntime.cancelRun ()

            Ok(
                jsonObject
                    [ "stopped", jsonBool stopped
                      "state", jsonString (if stopped then "stopping" else "idle") ]
            ))

    let private localCommand id summary parameters createRequest =
        command id summary parameters (fun _ -> Ok()) (fun input ->
            createRequest input |> Result.bind LocalTools.execute)

    let private localCommands =
        let projectParameter =
            parameter "project" TextParameter true "Archivo .fsproj seleccionado."

        let directoryParameter =
            parameter "directory" TextParameter true "Directorio de trabajo."

        let value name (input: JsonElement) =
            input.GetProperty(name: string).GetString()

        [ command
              "project.addDesign"
              "Agrega diseño y vista generada sin modificar la logica existente."
              [ projectParameter ]
              (fun _ -> Ok())
              (fun input ->
                  ProjectSystem.openProject (value "project" input)
                  |> Result.bind (fun opened ->
                      let project =
                          { ProjectSystem.createProject opened.Snapshot.RootPath opened.Snapshot.Name with
                              ProjectFilePath = Some opened.Snapshot.ProjectFilePath }

                      DesignerWorkspace.add project)
                  |> Result.map (fun opened -> projectSnapshotJson opened.Snapshot opened.Workspace))
          localCommand "tests" "Ejecuta el runner declarado; Expecto usa dotnet run." [ projectParameter ] (fun input ->
              ProcessRunner.resolveProject (value "project" input)
              |> Result.bind LocalTools.testRequest)
          localCommand "git.status" "Lista cambios locales, sin modificar Git." [ directoryParameter ] (fun input ->
              Ok(LocalTools.gitStatus (value "directory" input)))
          localCommand
              "git.diff"
              "Diff local contra HEAD, sin herramientas externas."
              [ directoryParameter ]
              (fun input -> Ok(LocalTools.gitDiff (value "directory" input)))
          localCommand "packages.list" "Lista dependencias directas y transitivas." [ projectParameter ] (fun input ->
              ProcessRunner.resolveProject (value "project" input)
              |> Result.map LocalTools.packageList)
          localCommand
              "packages.search"
              "Busca paquetes en los feeds NuGet configurados."
              [ directoryParameter; parameter "query" TextParameter true "Consulta NuGet." ]
              (fun input -> Ok(LocalTools.packageSearch (value "directory" input) (value "query" input)))
          command
              "packages.change"
              "Modifica una referencia NuGet con aprobacion explicita. Puede ejecutar codigo de terceros."
              [ projectParameter
                parameter "action" TextParameter true "add, update o remove."
                parameter "package" TextParameter true "Identificador del paquete."
                parameter "version" TextParameter false "Version exacta para add/update."
                parameter "approved" BooleanParameter true "Confirmacion explicita del cambio." ]
              (fun input ->
                  if input.GetProperty("approved").GetBoolean() then
                      Ok()
                  else
                      Error "El cambio requiere aprobacion explicita.")
              (fun input ->
                  ProcessRunner.resolveProject (value "project" input)
                  |> Result.bind (fun project ->
                      let version =
                          tryProperty "version" input
                          |> Option.map (fun v -> v.GetString())
                          |> Option.defaultValue ""

                      LocalTools.packageRequest project (value "action" input) (value "package" input) version)
                  |> Result.bind LocalTools.execute) ]

    let private commands =
        [ projectCreate
          projectCreateDesktop
          projectOpen
          projectSaveWorkspace
          projectSave
          exportCommand
          designValidate
          designSchema
          designInspect
          designApply
          designExport
          inspectApp
          search
          buildCommand
          runCommand
          stopCommand ]
        @ localCommands

    module Registry =
        let all = commands

        let tryFind id =
            all |> List.tryFind (fun command -> command.Id = id)

        let executeDetailed id json =
            match tryFind id with
            | None ->
                Error
                    { Code = "unknown_command"
                      Message = sprintf "Comando desconocido: %s." id }
            | Some command ->
                parseJson json
                |> Result.mapError (fun message ->
                    { Code = "invalid_json"
                      Message = message })
                |> Result.bind (fun input ->
                    try
                        command.Validate input
                        |> Result.mapError (fun message ->
                            { Code = "invalid_parameters"
                              Message = message })
                        |> Result.bind (fun () ->
                            command.Execute input
                            |> Result.mapError (fun message ->
                                { Code = "execution_failed"
                                  Message = message }))
                    with ex ->
                        Error
                            { Code = "execution_failed"
                              Message = ex.Message })

        let execute id json =
            executeDetailed id json |> Result.mapError (fun error -> error.Message)

    module Agent =
        type AgentTool =
            { Name: string
              CommandId: string
              Description: string
              ParametersSchema: string
              ResolvePaths: string list
              RequiresProject: bool }

        let private toolName (commandId: string) =
            "fenix_" + commandId.Replace('.', '_').Replace('-', '_')

        let private schemaFor (command: Command) (omitRequired: string list) =
            let root = JsonObject()
            root.["type"] <- JsonValue.Create "object"

            let properties = JsonObject()

            for parameter in command.Parameters do
                let property = JsonObject()

                match parameter.Type with
                | TextParameter -> property.["type"] <- JsonValue.Create "string"
                | BooleanParameter -> property.["type"] <- JsonValue.Create "boolean"
                | JsonParameter -> ()

                property.["description"] <- JsonValue.Create parameter.Description
                properties.[parameter.Name] <- property

            root.["properties"] <- properties

            let required = JsonArray()

            command.Parameters
            |> List.filter (fun parameter -> parameter.Required && not (List.contains parameter.Name omitRequired))
            |> List.iter (fun parameter -> required.Add(JsonValue.Create parameter.Name) |> ignore)

            root.["required"] <- required
            root.["additionalProperties"] <- JsonValue.Create false
            root.ToJsonString()

        let private tool commandId resolvePaths omitRequired requiresProject =
            let command =
                Registry.tryFind commandId
                |> Option.defaultWith (fun () -> failwithf "Comando de agente inexistente: %s" commandId)

            { Name = toolName commandId
              CommandId = commandId
              Description = command.Summary
              ParametersSchema = schemaFor command omitRequired
              ResolvePaths = resolvePaths
              RequiresProject = requiresProject }

        let definitions =
            [ tool "design.schema" [] [] false
              tool "design.inspect" [ "document" ] [] false
              tool "design.validate" [ "document" ] [] false
              tool "design.apply" [ "document" ] [] false
              tool "export" [ "document" ] [] false
              tool "search" [ "document" ] [] false
              tool "project.open" [ "path" ] [] false
              { tool "inspect.app" [ "output"; "capture" ] [ "project" ] true with
                  Description =
                      "Ejecuta la app candidata en modo inspeccion y devuelve su arbol semantico con roles, nombres, estados y bounds. Usalo antes y despues de cambios de UI." } ]

        let tryFind name =
            definitions |> List.tryFind (fun tool -> tool.Name = name)

        let private resolvePath (root: string) (value: string) =
            if String.IsNullOrWhiteSpace value then
                Error "La ruta no puede estar vacia."
            else
                let relative =
                    if Path.IsPathRooted value then
                        Path.GetRelativePath(Path.GetFullPath root, Path.GetFullPath value)
                    else
                        value

                ProjectSystem.resolvePath root relative

        let private prepare (root: string) (defaults: Map<string, string>) (tool: AgentTool) (input: JsonElement) =
            if input.ValueKind <> JsonValueKind.Object then
                Error "Los argumentos deben ser un objeto JSON."
            else
                let result = JsonObject()

                for property in input.EnumerateObject() do
                    result.[property.Name] <- JsonNode.Parse(property.Value.GetRawText())

                let allowed =
                    Registry.tryFind tool.CommandId
                    |> Option.map (fun command ->
                        command.Parameters |> List.map (fun parameter -> parameter.Name) |> Set.ofList)
                    |> Option.defaultValue Set.empty

                for KeyValue(name, value) in defaults do
                    if allowed.Contains name && not (result.ContainsKey name) then
                        result.[name] <- JsonValue.Create value

                let rec rewrite (index: int) =
                    if index >= tool.ResolvePaths.Length then
                        Ok()
                    else
                        let name = tool.ResolvePaths.[index]

                        match result.[name] with
                        | null -> rewrite (index + 1)
                        | node when node.GetValueKind() = JsonValueKind.String ->
                            resolvePath root (node.GetValue<string>())
                            |> Result.bind (fun fullPath ->
                                result.[name] <- JsonValue.Create fullPath
                                rewrite (index + 1))
                        | _ -> Error(sprintf "%s debe ser texto." name)

                rewrite 0
                |> Result.bind (fun () ->
                    if tool.RequiresProject && not (result.ContainsKey "project") then
                        Error "La inspeccion requiere un proyecto candidato."
                    else
                        parseJson (result.ToJsonString()))

        let execute
            (root: string)
            (defaults: Map<string, string>)
            (name: string)
            (argumentsJson: string)
            : Result<string, string> =
            match tryFind name with
            | None -> Error(sprintf "Herramienta de agente desconocida: %s." name)
            | Some tool ->
                parseJson argumentsJson
                |> Result.bind (prepare root defaults tool)
                |> Result.bind (fun input ->
                    Registry.execute tool.CommandId (input.GetRawText())
                    |> Result.map (fun data -> data.GetRawText()))

    module CommandCli =
        let usage =
            [ "Uso:"
              "  Fenix.IDE commands"
              "  Fenix.IDE command <id> ['<json>']"
              "  Fenix.IDE --design validate|inspect|apply|export ..."
              "  Fenix.IDE --capture-studio SALIDA.ppm [PROYECTO MODO]"
              "  Fenix.IDE --semantics-studio [PROYECTO MODO]"
              "  Fenix.IDE --inspect-app PROYECTO REPORTE.json"
              "  Fenix.IDE --ai-run WORKSPACE OBJETIVO [MODELO]"
              "  Fenix.IDE --ai-eval evals/ai-loop.json [--fake] [--output REPORTE.json]"
              "  Fenix.IDE --help"
              "  Fenix.IDE" ]
            |> String.concat Environment.NewLine

        let list (output: TextWriter) =
            for command in Registry.all do
                output.WriteLine(sprintf "%s\t%s" command.Id command.Summary)

        let private serializeSuccess (id: string) (data: JsonElement) =
            let result = JsonObject()
            result.["ok"] <- JsonValue.Create true
            result.["command"] <- JsonValue.Create id
            result.["data"] <- JsonNode.Parse(data.GetRawText())
            result.ToJsonString()

        let private serializeFailure (id: string) (error: CommandError) =
            let details = JsonObject()
            details.["code"] <- JsonValue.Create error.Code
            details.["message"] <- JsonValue.Create error.Message

            let result = JsonObject()
            result.["ok"] <- JsonValue.Create false
            result.["command"] <- JsonValue.Create id
            result.["error"] <- details
            result.ToJsonString()

        let private execute (id: string) (json: string) (stdout: TextWriter) (stderr: TextWriter) =
            match Registry.executeDetailed id json with
            | Ok data ->
                stdout.WriteLine(serializeSuccess id data)
                0
            | Error error ->
                stderr.WriteLine(serializeFailure id error)
                1

        let run args (stdout: TextWriter) (stderr: TextWriter) =
            match args with
            | [| "commands" |] ->
                list stdout
                0
            | [| "command"; id |] -> execute id "{}" stdout stderr
            | [| "command"; id; json |] -> execute id json stdout stderr
            | _ ->
                stderr.WriteLine usage
                2
