namespace Fenix.IDE

open System
open System.IO
open System.Text
open System.Text.Json
open System.Text.RegularExpressions
open System.Threading
open FSharp.Compiler.CodeAnalysis
open FSharp.Compiler.Symbols

type SemanticSymbol =
    { Name: string
      FullName: string
      Kind: string
      Signature: string
      File: string
      Line: int
      Column: int }

type SemanticReference =
    { File: string
      Line: int
      Column: int
      Preview: string }

type SemanticEdit =
    { Path: string
      Original: string
      Content: string }

type private ProjectInfo =
    { OutputType: string
      Compile: string list
      References: string list }

module private SemanticProject =
    let private output (result: ProcessResult) =
        result.Output |> List.map (fun line -> line.Text) |> String.concat "\n"

    let private json (text: string) =
        let starts =
            [ for index in 0 .. text.Length - 1 do
                  if text[index] = '{' then
                      index ]

        let mutable parsed = None

        for start in starts do
            if parsed.IsNone then
                try
                    use document = JsonDocument.Parse(text.Substring start)
                    parsed <- Some(document.RootElement.Clone())
                with _ ->
                    ()

        match parsed with
        | Some value -> Ok value
        | None -> Error "MSBuild no devolvió JSON válido para el proyecto."

    let private evaluateOnce (projectFile: string) (cancellation: CancellationToken) =
        let request =
            { LocalTools.request
                  "dotnet"
                  [ "msbuild"
                    projectFile
                    "-t:ResolveReferences"
                    "-getItem:Compile"
                    "-getItem:ReferencePath"
                    "-getProperty:OutputType"
                    "-nologo" ]
                  (Path.GetDirectoryName projectFile) with
                MaxRetainedLines = 60_000 }

        ProcessRunner.run ignore cancellation request

    let evaluate (projectFile: string) (cancellation: CancellationToken) =
        try
            let mutable result = evaluateOnce projectFile cancellation

            if result.ExitCode <> 0 then
                let restore =
                    LocalTools.request "dotnet" [ "restore"; projectFile; "-q" ] (Path.GetDirectoryName projectFile)
                    |> ProcessRunner.run ignore cancellation

                if restore.ExitCode = 0 then
                    result <- evaluateOnce projectFile cancellation

            if result.ExitCode <> 0 then
                Error("MSBuild no pudo evaluar el proyecto.\n" + output result)
            else
                match json (output result) with
                | Error error -> Error error
                | Ok root ->
                    try
                        let properties = root.GetProperty "Properties"
                        let outputType = properties.GetProperty("OutputType").GetString()

                        let compile =
                            root.GetProperty("Items").GetProperty("Compile").EnumerateArray()
                            |> Seq.map (fun item -> item.GetProperty("FullPath").GetString())
                            |> Seq.toList

                        let references =
                            root.GetProperty("Items").GetProperty("ReferencePath").EnumerateArray()
                            |> Seq.map (fun item -> item.GetProperty("FullPath").GetString())
                            |> Seq.toList

                        Ok
                            { OutputType = outputType
                              Compile = compile
                              References = references }
                    with error ->
                        Error("El JSON de MSBuild no tiene la forma esperada: " + error.Message)
        with error ->
            Error error.Message

    let options (checker: FSharpChecker) (projectFile: string) (cancellation: CancellationToken) =
        evaluate projectFile cancellation
        |> Result.bind (fun info ->
            let arguments =
                [ "--target:" + (if info.OutputType = "Exe" then "exe" else "library")
                  "--targetprofile:netcore"
                  "--noframework"
                  "--debug:portable"
                  "--optimize-"
                  "--tailcalls-"
                  "--simpleresolution"
                  "--langversion:preview" ]
                @ (info.References |> List.map (sprintf "-r:%s"))
                @ info.Compile

            try
                Ok(checker.GetProjectOptionsFromCommandLineArgs(projectFile, arguments |> List.toArray))
            with error ->
                Error("FCS no pudo construir las opciones del proyecto: " + error.Message))

type FSharpSemantic(projectFile: string, root: string) =
    let projectFile = Path.GetFullPath projectFile
    let root = Path.GetFullPath root

    let checker =
        FSharpChecker.Create(projectCacheSize = 3, keepAssemblyContents = true)

    let mutable cachedOptions: FSharpProjectOptions option = None
    let mutable cached: FSharpCheckProjectResults option = None

    let relative (path: string) =
        if String.IsNullOrWhiteSpace path then
            ""
        else
            let full = Path.GetFullPath path

            if full.StartsWith(root, StringComparison.Ordinal) then
                Path.GetRelativePath(root, full).Replace('\\', '/')
            else
                full

    let results (cancellation: CancellationToken) =
        match cached with
        | Some value -> Ok value
        | None ->
            let options =
                match cachedOptions with
                | Some value -> Ok value
                | None -> SemanticProject.options checker projectFile cancellation

            match options with
            | Error error -> Error error
            | Ok options ->
                cachedOptions <- Some options

                try
                    let value =
                        checker.ParseAndCheckProject(options)
                        |> fun work ->
                            Async
                                .StartAsTask(work, cancellationToken = cancellation)
                                .GetAwaiter()
                                .GetResult()

                    cached <- Some value
                    Ok value
                with error ->
                    Error("FCS no pudo analizar el proyecto: " + error.Message)

    let fullPath (path: string) =
        if Path.IsPathRooted path then
            Path.GetFullPath path
        else
            Path.GetFullPath(Path.Combine(root, path))

    let symbolAt (checkResults: FSharpCheckProjectResults) (path: string) (line: int) (column: int) =
        let target = fullPath path
        let column = max 1 column - 1

        checkResults.GetAllUsesOfAllSymbols()
        |> Array.filter (fun use' ->
            let file = fullPath use'.Range.FileName

            file = target
            && use'.Range.StartLine = line
            && use'.Range.StartColumn <= column
            && column < use'.Range.EndColumn)
        |> Array.sortBy (fun use' -> use'.Range.EndColumn - use'.Range.StartColumn)
        |> Array.tryHead

    let describe (use': FSharpSymbolUse) =
        let symbol = use'.Symbol
        let displayName = if isNull symbol.DisplayName then "" else symbol.DisplayName

        let fullName =
            if isNull symbol.FullName then
                displayName
            else
                symbol.FullName

        let signature =
            match symbol with
            | :? FSharpMemberOrFunctionOrValue as value ->
                try
                    value.FullType.Format FSharpDisplayContext.Empty
                with _ ->
                    ""
            | :? FSharpField as field ->
                try
                    field.FieldType.Format FSharpDisplayContext.Empty
                with _ ->
                    ""
            | _ -> ""

        { Name = displayName
          FullName = fullName
          Kind = symbol.GetType().Name
          Signature = signature
          File = relative use'.Range.FileName
          Line = use'.Range.StartLine
          Column = use'.Range.StartColumn + 1 }

    let preview (path: string) (line: int) =
        try
            let full = fullPath path

            if File.Exists full then
                let lines = File.ReadAllLines full

                if line > 0 && line <= lines.Length then
                    lines[line - 1].Trim()
                else
                    ""
            else
                ""
        with _ ->
            ""

    member _.Invalidate() = cached <- None

    member _.Diagnostics(cancellation: CancellationToken) : Result<TaskDiagnostic list, string> =
        results cancellation
        |> Result.map (fun checkResults ->
            checkResults.Diagnostics
            |> Array.toList
            |> List.map (fun diagnostic ->
                ({ File = relative diagnostic.FileName
                   Line = diagnostic.StartLine
                   Column = diagnostic.StartColumn + 1
                   Severity = diagnostic.Severity.ToString().ToLowerInvariant()
                   Code = diagnostic.ErrorNumberText
                   Message = diagnostic.Message }
                : TaskDiagnostic)))

    member _.SymbolInfo(path: string, line: int, column: int, cancellation: CancellationToken) =
        results cancellation
        |> Result.bind (fun checkResults ->
            match symbolAt checkResults path line column with
            | None -> Error "No hay un símbolo F# en esa posición."
            | Some use' -> Ok(describe use'))

    member this.References(path: string, line: int, column: int, cancellation: CancellationToken) =
        results cancellation
        |> Result.bind (fun checkResults ->
            match symbolAt checkResults path line column with
            | None -> Error "No hay un símbolo F# en esa posición."
            | Some use' ->
                try
                    checkResults.GetUsesOfSymbol(use'.Symbol, cancellation)
                    |> Array.map (fun reference ->
                        { File = relative reference.Range.FileName
                          Line = reference.Range.StartLine
                          Column = reference.Range.StartColumn + 1
                          Preview = preview reference.Range.FileName reference.Range.StartLine })
                    |> Array.sortBy (fun reference -> reference.File, reference.Line, reference.Column)
                    |> Array.toList
                    |> Ok
                with error ->
                    Error("FCS no pudo buscar referencias: " + error.Message))

    member _.Rename(path: string, line: int, column: int, newName: string, cancellation: CancellationToken) =
        if not (Regex.IsMatch(newName, "^[A-Za-z_][A-Za-z0-9_']*$")) then
            Error "El nombre nuevo no es un identificador F# válido."
        else
            results cancellation
            |> Result.bind (fun checkResults ->
                match symbolAt checkResults path line column with
                | None -> Error "No hay un símbolo F# en esa posición."
                | Some use' ->
                    if use'.Symbol.DisplayName = newName then
                        Error "El símbolo ya tiene ese nombre."
                    else
                        try
                            let uses = checkResults.GetUsesOfSymbol(use'.Symbol, cancellation)

                            if uses.Length = 0 then
                                Error "FCS no encontró usos para el símbolo."
                            else
                                let byFile =
                                    uses |> Array.groupBy (fun item -> Path.GetFullPath item.Range.FileName)

                                let edits =
                                    byFile
                                    |> Array.map (fun (file, uses) ->
                                        if not (file.StartsWith(root, StringComparison.Ordinal)) then
                                            Error("El símbolo se usa fuera del workspace: " + file)
                                        else
                                            try
                                                let original = File.ReadAllText file

                                                let lineStarts =
                                                    let starts = ResizeArray<int>([ 0 ])

                                                    for index in 0 .. original.Length - 1 do
                                                        if original[index] = '\n' then
                                                            starts.Add(index + 1)

                                                    starts.ToArray()

                                                let offset (line: int) (column: int) =
                                                    if line <= 0 || line > lineStarts.Length then
                                                        None
                                                    else
                                                        let start = lineStarts[line - 1]

                                                        let next =
                                                            if line < lineStarts.Length then
                                                                lineStarts[line]
                                                            else
                                                                original.Length

                                                        if start + column > next then None else Some(start + column)

                                                let replacements =
                                                    uses
                                                    |> Array.choose (fun use' ->
                                                        match
                                                            offset use'.Range.StartLine use'.Range.StartColumn,
                                                            offset use'.Range.EndLine use'.Range.EndColumn
                                                        with
                                                        | Some start, Some finish when finish >= start ->
                                                            Some(start, finish)
                                                        | _ -> None)
                                                    |> Array.sortByDescending fst

                                                if replacements.Length = 0 then
                                                    Error "No se pudieron calcular las ediciones."
                                                else
                                                    let mutable content = original

                                                    for start, finish in replacements do
                                                        content <-
                                                            content.Substring(0, start)
                                                            + newName
                                                            + content.Substring(finish)

                                                    Ok
                                                        { Path = relative file
                                                          Original = original
                                                          Content = content }
                                            with error ->
                                                Error("No se pudo preparar el renombrado: " + error.Message))

                                let errors =
                                    edits
                                    |> Array.choose (function
                                        | Error error -> Some error
                                        | Ok _ -> None)

                                if errors.Length > 0 then
                                    Error(String.concat "\n" errors)
                                else
                                    edits
                                    |> Array.choose (function
                                        | Ok edit -> Some edit
                                        | Error _ -> None)
                                    |> Array.toList
                                    |> Ok
                        with error ->
                            Error("FCS no pudo preparar el renombrado: " + error.Message))
