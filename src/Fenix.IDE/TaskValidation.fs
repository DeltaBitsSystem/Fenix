namespace Fenix.IDE

open System
open System.Diagnostics
open System.IO
open System.Threading
open System.Text.RegularExpressions
open Fenix.Designer

module TaskValidationRunner =
    let private tailLines (count: int) (result: ProcessResult) =
        result.Output
        |> List.map (fun line -> line.Text)
        |> List.rev
        |> List.truncate count
        |> List.rev
        |> String.concat "\n"

    let private parseDiagnostics (output: string) : TaskDiagnostic list =
        output.Split('\n', StringSplitOptions.RemoveEmptyEntries)
        |> Array.choose (fun line ->
            let match' =
                Regex.Match(
                    line.Trim(),
                    @"^(.*?)\((\d+),(\d+)\):\s*(error|warning)\s+(FS\d+):\s*(.*)$",
                    RegexOptions.IgnoreCase
                )

            if match'.Success then
                let lineNumber =
                    match Int32.TryParse(match'.Groups[2].Value) with
                    | true, value -> value
                    | _ -> 1

                let column =
                    match Int32.TryParse(match'.Groups[3].Value) with
                    | true, value -> value
                    | _ -> 1

                Some(
                    ({ File = match'.Groups[1].Value.Trim()
                       Line = lineNumber
                       Column = column
                       Severity = match'.Groups[4].Value.ToLowerInvariant()
                       Code = match'.Groups[5].Value
                       Message = match'.Groups[6].Value.Trim() }
                    : TaskDiagnostic)
                )
            else
                None)
        |> Array.toList

    let private summarize (kind: string) (result: ProcessResult) =
        let output = result.Output |> List.map (fun line -> line.Text) |> String.concat "\n"
        let clean = Regex.Replace(output, "\u001b\\[[0-9;?]*[A-Za-z]", "")

        if result.Cancelled then
            "cancelado"
        elif result.Error.IsSome then
            result.Error.Value
        else
            let lines =
                clean.Split('\n', StringSplitOptions.RemoveEmptyEntries)
                |> Array.map (fun line -> line.Trim())
                |> Array.filter (fun line -> line <> "")

            let important =
                lines
                |> Array.filter (fun line ->
                    line.Contains("error", StringComparison.OrdinalIgnoreCase)
                    || line.Contains("warning", StringComparison.OrdinalIgnoreCase)
                    || line.Contains("Build succeeded", StringComparison.OrdinalIgnoreCase)
                    || line.Contains("tests run", StringComparison.OrdinalIgnoreCase)
                    || line.Contains("Total:", StringComparison.OrdinalIgnoreCase))
                |> Array.truncate 8

            let text =
                if important.Length > 0 then String.concat "\n" important
                elif lines.Length > 0 then lines[lines.Length - 1]
                else kind + " sin salida"

            if result.ExitCode = 0 then
                text
            else
                sprintf "código %d: %s" result.ExitCode text

    let private execute (kind: string) (request: ProcessRequest) (cancellation: CancellationToken) : TaskValidation =
        let watch = Stopwatch.StartNew()
        let result = LocalTools.run ignore cancellation request
        watch.Stop()

        let output = result.Output |> List.map (fun line -> line.Text) |> String.concat "\n"

        { Kind = kind
          Command = request.FileName + " " + String.concat " " request.Arguments
          ExitCode = result.ExitCode
          Success = result.ExitCode = 0 && not result.Cancelled && result.Error.IsNone
          Summary = summarize kind result
          OutputTail = tailLines 80 result
          Diagnostics = parseDiagnostics output
          DurationMs = watch.ElapsedMilliseconds }

    let private validateDesigns (context: TaskWorkspaceContext) =
        try
            Directory.EnumerateFiles(context.Root, "*.fenix.json", SearchOption.AllDirectories)
            |> Seq.filter (fun path ->
                let relative = Path.GetRelativePath(context.Root, path).Replace('\\', '/')
                let parts = relative.Split('/')

                parts
                |> Array.exists (fun part -> part = "bin" || part = "obj" || part.StartsWith ".")
                |> not)
            |> Seq.truncate 100
            |> Seq.tryPick (fun path ->
                match DesignerSerializer.load path with
                | Ok _ -> None
                | Error message -> Some(Path.GetRelativePath(context.Root, path) + ": " + message))
        with _ ->
            None

    let build (context: TaskWorkspaceContext) (cancellation: CancellationToken) : TaskValidation =
        match validateDesigns context with
        | Some error ->
            { Kind = "design"
              Command = "design validate"
              ExitCode = -1
              Success = false
              Summary = error
              OutputTail = error
              Diagnostics = []
              DurationMs = 0L }
        | None ->
            ProcessRunner.request BuildOperation context.ProjectFile
            |> fun request -> execute "build" request cancellation

    let testWithFilter
        (context: TaskWorkspaceContext)
        (testProject: string)
        (filter: string option)
        (cancellation: CancellationToken)
        : TaskValidation =
        match LocalTools.testRequestWith filter testProject with
        | Error error ->
            { Kind = "test"
              Command = "dotnet run --project " + testProject
              ExitCode = -1
              Success = false
              Summary = error
              OutputTail = ""
              Diagnostics = []
              DurationMs = 0L }
        | Ok request -> execute "test" request cancellation

    let test (context: TaskWorkspaceContext) (testProject: string) (cancellation: CancellationToken) =
        testWithFilter context testProject None cancellation

    let format (context: TaskWorkspaceContext) (files: string list) (cancellation: CancellationToken) : TaskValidation =
        if files.IsEmpty then
            { Kind = "format"
              Command = "dotnet fantomas"
              ExitCode = -1
              Success = false
              Summary = "No hay archivos cambiados para formatear."
              OutputTail = ""
              Diagnostics = []
              DurationMs = 0L }
        else
            let relative =
                files
                |> List.map (fun path -> Path.GetRelativePath(context.Root, path))
                |> List.distinct

            LocalTools.request "dotnet" ([ "fantomas" ] @ relative) context.Root
            |> fun request -> execute "format" request cancellation

    let command
        (kind: string)
        (context: TaskWorkspaceContext)
        (arguments: string list)
        (cancellation: CancellationToken)
        : TaskValidation =
        LocalTools.request "dotnet" arguments context.Root
        |> fun request -> execute kind request cancellation
