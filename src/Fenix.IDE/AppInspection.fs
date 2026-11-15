namespace Fenix.IDE

open System
open System.IO
open System.Text.Json
open System.Text.Json.Nodes

module AppInspection =
    let rec private countNodes (node: JsonElement) =
        let mutable count = 1

        match node.TryGetProperty "children" with
        | true, children when children.ValueKind = JsonValueKind.Array ->
            count <- count + (children.EnumerateArray() |> Seq.sumBy countNodes)
        | _ -> ()

        count

    let private report (entry: string) (semantic: JsonElement) =
        let root = JsonObject()
        root.["formatVersion"] <- JsonValue.Create(1: int)

        let app = JsonObject()
        app.["entry"] <- JsonValue.Create entry
        root.["app"] <- app
        root.["measurement"] <- JsonValue.Create "approximate"
        root.["semantic"] <- JsonNode.Parse(semantic.GetRawText())

        let stats = JsonObject()
        stats.["nodes"] <- JsonValue.Create(countNodes semantic)
        root.["stats"] <- stats
        root

    let private processTail (result: ProcessResult) =
        result.Output
        |> List.rev
        |> List.truncate 30
        |> List.rev
        |> List.map (fun line -> line.Text)
        |> String.concat "\n"

    let private environment () =
        if OperatingSystem.IsLinux() then
            Map.ofList [ "SDL_VIDEODRIVER", "dummy" ]
        else
            Map.empty

    let run (project: string) (output: string option) (size: string option) (capture: string option) =
        try
            let project = ProcessRunner.resolveProject project

            match project with
            | Error message -> Error message
            | Ok project ->
                let directory = Path.GetDirectoryName project

                let fullOutput =
                    output
                    |> Option.map Path.GetFullPath
                    |> Option.defaultValue (
                        Path.Combine(Path.GetTempPath(), "fenix-inspection-" + Guid.NewGuid().ToString("N") + ".json")
                    )

                match Path.GetDirectoryName fullOutput with
                | null -> ()
                | outputDirectory -> Directory.CreateDirectory outputDirectory |> ignore

                use cancellation =
                    new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds 90.0)

                let isIde =
                    Path
                        .GetFileName(project)
                        .Equals("Fenix.IDE.fsproj", StringComparison.OrdinalIgnoreCase)

                if isIde then
                    let request =
                        LocalTools.request
                            "dotnet"
                            [ "run"; "--project"; project; "--"; "--semantics-studio"; project; "code" ]
                            directory

                    let result = ProcessRunner.run ignore cancellation.Token request

                    if result.ExitCode <> 0 || result.Error.IsSome || result.Cancelled then
                        Error("La inspección del IDE falló.\n" + processTail result)
                    else
                        let semantic =
                            result.Output |> List.map (fun line -> line.Text) |> String.concat "\n"

                        use document = JsonDocument.Parse(semantic)
                        let root = report "Fenix Studio" (document.RootElement.Clone())
                        root.["report"] <- JsonValue.Create fullOutput
                        File.WriteAllText(fullOutput, root.ToJsonString(JsonSerializerOptions(WriteIndented = true)))
                        Ok(root :> JsonNode)
                else
                    let arguments =
                        [ "run"; "--project"; project; "--"; "--fenix-inspect"; fullOutput ]
                        @ (size
                           |> Option.map (fun value -> [ "--fenix-inspect-size"; value ])
                           |> Option.defaultValue [])
                        @ (capture
                           |> Option.map (fun value -> [ "--fenix-inspect-capture"; Path.GetFullPath value ])
                           |> Option.defaultValue [])

                    let request =
                        { LocalTools.request "dotnet" arguments directory with
                            Environment = environment () }

                    let result = ProcessRunner.run ignore cancellation.Token request

                    if result.ExitCode <> 0 || result.Error.IsSome || result.Cancelled then
                        Error("La inspección de la app falló.\n" + processTail result)
                    elif not (File.Exists fullOutput) then
                        Error("La app no produjo el reporte de inspección.")
                    else
                        let json = File.ReadAllText fullOutput
                        let report = JsonNode.Parse json
                        report.["report"] <- JsonValue.Create fullOutput
                        Ok report
        with error ->
            Error error.Message
