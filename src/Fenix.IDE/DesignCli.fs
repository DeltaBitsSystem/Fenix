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
              ToolkitRootPath = None
              Files = []
              ActiveFile = None }

        ProjectSystem.saveFile (Path.GetFileName fullPath) content project

    let execute args =
        let load path =
            readFile path |> Result.bind DesignerSerializer.deserialize

        match args with
        | [| "--design"; ("validate" | "inspect"); path |] -> load path |> Result.bind DesignerSerializer.serialize
        | [| "--design"; "apply"; path; operationsPath |] ->
            load path
            |> Result.bind (fun root ->
                readFile operationsPath
                |> Result.bind DesignerCommands.deserialize
                |> Result.bind (fun operations -> DesignerDocument.transact operations root)
                |> Result.bind DesignerSerializer.serialize
                |> Result.bind (fun json -> writeFile path json |> Result.map (fun () -> json)))
        | [| "--design"; "export"; path; outputPath |] ->
            load path
            |> Result.bind (CodeGenerator.generateViewModule "MainFormView")
            |> Result.bind (fun code ->
                if Path.GetFullPath path = Path.GetFullPath outputPath then
                    Error "La exportacion no puede sobrescribir el documento de diseño."
                elif File.Exists outputPath then
                    Error "La exportacion requiere un archivo de salida nuevo para no sobrescribir trabajo existente."
                else
                    writeFile outputPath code
                    |> Result.map (fun () -> JsonSerializer.Serialize {| path = Path.GetFullPath outputPath |}))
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
