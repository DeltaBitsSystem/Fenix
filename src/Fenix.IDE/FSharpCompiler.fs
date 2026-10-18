namespace Fenix.IDE

open System
open System.Diagnostics
open System.IO
open Fenix.Core

type ErrorSeverity =
    | SeverityError
    | SeverityWarning
    | SeverityInfo

type CompileError = {
    FileName: string
    Line: int
    Column: int
    EndLine: int
    EndColumn: int
    Severity: ErrorSeverity
    Message: string
}

type CompileResult = {
    Success: bool
    Errors: CompileError list
    Warnings: CompileError list
    OutputAssembly: string option
}

module FSharpCompiler =
    let private parseOutputLine (line: string) : CompileError option =
        if line.Contains("error FS") || line.Contains("warning FS") then
            let severity =
                if line.Contains("error FS") then SeverityError
                elif line.Contains("warning FS") then SeverityWarning
                else SeverityInfo
            Some
                { FileName = ""
                  Line = 0
                  Column = 0
                  EndLine = 0
                  EndColumn = 0
                  Severity = severity
                  Message = line.Trim() }
        else
            None

    let checkProject (project: FenixProject) : Async<CompileResult> =
        async {
            try
                let projectDir = project.RootPath
                let fsprojPath = Directory.GetFiles(projectDir, "*.fsproj") |> Array.tryHead

                match fsprojPath with
                | None ->
                    return
                        { Success = false
                          Errors =
                            [ { FileName = ""
                                Line = 0
                                Column = 0
                                EndLine = 0
                                EndColumn = 0
                                Severity = SeverityError
                                Message = "No .fsproj file found" } ]
                          Warnings = []
                          OutputAssembly = None }
                | Some fsproj ->
                    let psi =
                        ProcessStartInfo(
                            FileName = "dotnet",
                            Arguments = sprintf "build \"%s\" --no-restore" fsproj,
                            WorkingDirectory = projectDir,
                            RedirectStandardOutput = true,
                            RedirectStandardError = true,
                            UseShellExecute = false,
                            CreateNoWindow = true
                        )

                    let proc = Process.Start(psi)
                    let stdout = proc.StandardOutput.ReadToEnd()
                    let stderr = proc.StandardError.ReadToEnd()
                    proc.WaitForExit()
                    let errors = ResizeArray()
                    let warnings = ResizeArray()

                    for line in (stdout + "\n" + stderr).Split([| '\n' |]) do
                        match parseOutputLine line with
                        | Some e when e.Severity = SeverityError -> errors.Add(e)
                        | Some e when e.Severity = SeverityWarning -> warnings.Add(e)
                        | Some _ -> ()
                        | None -> ()

                    return
                        { Success = proc.ExitCode = 0
                          Errors = errors |> Seq.toList
                          Warnings = warnings |> Seq.toList
                          OutputAssembly = None }
            with ex ->
                return
                    { Success = false
                      Errors =
                        [ { FileName = ""
                            Line = 0
                            Column = 0
                            EndLine = 0
                            EndColumn = 0
                            Severity = SeverityError
                            Message = ex.Message } ]
                      Warnings = []
                      OutputAssembly = None }
        }

    let compileAndRun (project: FenixProject) : Async<Result<string, string>> =
        async {
            let! result = checkProject project

            if result.Success then
                try
                    let fsprojPath =
                        Directory.GetFiles(project.RootPath, "*.fsproj") |> Array.tryHead

                    match fsprojPath with
                    | None -> return Result.Error "No .fsproj found"
                    | Some fsproj ->
                        let psi =
                            ProcessStartInfo(
                                FileName = "dotnet",
                                Arguments = sprintf "run --project \"%s\"" fsproj,
                                WorkingDirectory = project.RootPath,
                                RedirectStandardOutput = true,
                                RedirectStandardError = true,
                                UseShellExecute = false,
                                CreateNoWindow = true
                            )

                        let proc = Process.Start(psi)
                        let stdout = proc.StandardOutput.ReadToEnd()
                        let stderr = proc.StandardError.ReadToEnd()
                        proc.WaitForExit(10000) |> ignore

                        if proc.HasExited then
                            return Ok(stdout + stderr)
                        else
                            proc.Kill() |> ignore
                            return Result.Error "Process timed out"
                with ex -> return Result.Error ex.Message
            else
                let errorSummary =
                    result.Errors
                    |> List.map (fun e -> e.Message)
                    |> String.concat "\n"

                return Result.Error errorSummary
        }
