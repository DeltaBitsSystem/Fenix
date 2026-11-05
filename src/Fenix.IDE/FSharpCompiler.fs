namespace Fenix.IDE

open System
open System.Threading
open Fenix.Core

type ErrorSeverity =
    | SeverityError
    | SeverityWarning
    | SeverityInfo

type CompileError =
    { FileName: string
      Line: int
      Column: int
      EndLine: int
      EndColumn: int
      Severity: ErrorSeverity
      Message: string }

type CompileResult =
    { Success: bool
      Errors: CompileError list
      Warnings: CompileError list
      OutputAssembly: string option }

module FSharpCompiler =
    let private outputText (result: ProcessResult) =
        result.Output |> List.map (fun line -> line.Text) |> String.concat "\n"

    let private diagnostic severity message =
        { FileName = ""
          Line = 0
          Column = 0
          EndLine = 0
          EndColumn = 0
          Severity = severity
          Message = message }

    let private parseOutputLine (line: string) : CompileError option =
        if line.Contains("error FS") || line.Contains("warning FS") then
            let severity =
                if line.Contains("error FS") then SeverityError
                elif line.Contains("warning FS") then SeverityWarning
                else SeverityInfo

            Some(diagnostic severity (line.Trim()))
        else
            None

    let checkProject (project: FenixProject) : Async<CompileResult> =
        async {
            match ProcessRunner.resolveProject project.RootPath with
            | Error message ->
                return
                    { Success = false
                      Errors = [ diagnostic SeverityError message ]
                      Warnings = []
                      OutputAssembly = None }
            | Ok projectFile ->
                let request = ProcessRunner.request BuildOperation projectFile
                let result = ProcessRunner.run ignore CancellationToken.None request
                let errors = ResizeArray()
                let warnings = ResizeArray()

                for line in result.Output do
                    match parseOutputLine line.Text with
                    | Some error when error.Severity = SeverityError -> errors.Add error
                    | Some warning when warning.Severity = SeverityWarning -> warnings.Add warning
                    | _ -> ()

                let failure =
                    result.Error
                    |> Option.map (fun message -> [ diagnostic SeverityError message ])
                    |> Option.defaultValue (List.ofSeq errors)

                return
                    { Success = result.ExitCode = 0 && result.Error.IsNone
                      Errors = failure
                      Warnings = List.ofSeq warnings
                      OutputAssembly = None }
        }

    let compileAndRun (project: FenixProject) : Async<Result<string, string>> =
        async {
            let! check = checkProject project

            if not check.Success then
                let errors =
                    check.Errors |> List.map (fun error -> error.Message) |> String.concat "\n"

                return Result.Error errors
            else
                match ProcessRunner.resolveProject project.RootPath with
                | Error message -> return Result.Error message
                | Ok projectFile ->
                    let request = ProcessRunner.request RunOperation projectFile
                    let result = ProcessRunner.run ignore CancellationToken.None request
                    let text = outputText result

                    return
                        match result.Error with
                        | Some message -> Result.Error message
                        | None when result.ExitCode = 0 -> Ok text
                        | None -> Result.Error text
        }
