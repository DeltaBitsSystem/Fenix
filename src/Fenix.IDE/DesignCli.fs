namespace Fenix.IDE

open System.IO
open System.Text.Json
open Fenix.Designer

module DesignCli =
    let private readFile path =
        try
            Ok(File.ReadAllText(path: string))
        with ex ->
            Error ex.Message

    let private writeFile path content =
        let fullPath = Path.GetFullPath(path: string)

        let project =
            { Name = "Design"
              RootPath = Path.GetDirectoryName fullPath
              ProjectFilePath = None
              ToolkitRootPath = None
              Files = []
              ActiveFile = None }

        ProjectSystem.saveFile (Path.GetFileName fullPath) content project

    let loadDocument path =
        readFile path |> Result.bind DesignerSerializer.deserialize

    let serializeDocument root = DesignerSerializer.serialize root

    let applyOperationsJson operationsJson root =
        DesignerCommands.deserialize operationsJson
        |> Result.bind (fun operations -> DesignerDocument.transact operations root)

    let applyOperationsFile operationsPath root =
        readFile operationsPath
        |> Result.bind (fun json -> applyOperationsJson json root)

    let saveDocument path root =
        serializeDocument root
        |> Result.bind (fun json -> writeFile path json |> Result.map (fun () -> Path.GetFullPath path, json))

    let exportView documentPath outputPath =
        loadDocument documentPath
        |> Result.bind (CodeGenerator.generateViewModule "MainFormView")
        |> Result.bind (fun code ->
            if Path.GetFullPath documentPath = Path.GetFullPath outputPath then
                Error "La exportacion no puede sobrescribir el documento de diseño."
            elif File.Exists outputPath then
                Error "La exportacion requiere un archivo de salida nuevo para no sobrescribir trabajo existente."
            else
                writeFile outputPath code |> Result.map (fun () -> Path.GetFullPath outputPath))

    let execute args =
        match args with
        | [| "--design"; ("validate" | "inspect"); path |] -> loadDocument path |> Result.bind serializeDocument
        | [| "--design"; "apply"; path; operationsPath |] ->
            loadDocument path
            |> Result.bind (fun root ->
                applyOperationsFile operationsPath root
                |> Result.bind (saveDocument path)
                |> Result.map snd)
        | [| "--design"; "export"; path; outputPath |] ->
            exportView path outputPath
            |> Result.map (fun output -> JsonSerializer.Serialize {| path = output |})
        | _ ->
            Error
                "Uso: --design validate|inspect DOCUMENTO; --design apply DOCUMENTO OPERACIONES.json; --design export DOCUMENTO VISTA.fs"

    let run args (output: TextWriter) =
        let result =
            try
                execute args
            with ex ->
                Error ex.Message

        match result with
        | Ok json ->
            use data = JsonDocument.Parse json
            output.WriteLine(JsonSerializer.Serialize {| ok = true; data = data.RootElement |})
            0
        | Error message ->
            output.WriteLine(JsonSerializer.Serialize {| ok = false; error = message |})
            1
