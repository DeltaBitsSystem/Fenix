module Fenix.Benchmarks.BudgetReport

open System
open System.Globalization
open System.IO
open System.Text
open System.Text.Json
open System.Text.Json.Nodes

type Thresholds =
    { TimePercent: float
      AllocationPercent: float }

type Calibration =
    { At: string
      Command: string
      Job: string
      Machine: string
      Dotnet: string }

type BudgetEntry =
    { Benchmark: string
      Parameters: string option
      Category: string
      BaselineMeanMicroseconds: float option
      MeanMicroseconds: float
      BaselineAllocatedBytes: float option
      AllocatedBytes: float }

type BudgetDocument =
    { SchemaVersion: int
      Thresholds: Thresholds
      Calibration: Calibration
      Budgets: BudgetEntry list }

type BenchmarkResult =
    { Benchmark: string
      Parameters: string option
      MeanMicroseconds: float
      AllocatedBytes: float
      Gen0Collections: int64
      Gen1Collections: int64
      Gen2Collections: int64
      TotalOperations: int64 }

type CheckStatus =
    | Pass
    | TimeRegression
    | AllocationRegression
    | TimeAndAllocationRegression
    | MissingBudget

type CheckedResult =
    { Result: BenchmarkResult
      Budget: BudgetEntry option
      Status: CheckStatus
      TimeOverBudgetPercent: float option
      AllocationOverBudgetPercent: float option }

type ReportOptions =
    { Artifacts: string
      Budgets: string
      Output: string
      RequireAll: bool }

type ReportSummary =
    { Total: int
      Passed: int
      Failed: int
      MissingBudgets: int
      BudgetsWithoutResults: int
      PassedAll: bool }

type CommandLine =
    | RunBenchmarks
    | RunReport of ReportOptions
    | InvalidCommandLine of string

let usage =
    """Benchmark budget report:
  dotnet run --project benchmarks/Fenix.Benchmarks -c Release -- --report <artifacts-dir> [--budgets <budgets.json>] [--output <report-dir>] [--require-all]

Benchmark suite:
  dotnet run --project benchmarks/Fenix.Benchmarks -c Release -- [BenchmarkDotNet options]
  Example: --anyCategories Paint --artifacts BenchmarkDotNet.Artifacts"""

let private invariant = CultureInfo.InvariantCulture

let private formatFloat digits (value: float) =
    value.ToString("F" + string digits, invariant)

let private formatPercent value = formatFloat 1 value + "%"

let private property (element: JsonElement) (name: string) =
    match element.TryGetProperty name with
    | true, value -> Some value
    | false, _ -> None

let private stringProperty (element: JsonElement) (name: string) =
    property element name
    |> Option.bind (fun value ->
        if value.ValueKind = JsonValueKind.String then
            Some(value.GetString())
        else
            None)

let private optionalString (element: JsonElement) (name: string) =
    stringProperty element name |> Option.filter (fun value -> value.Trim() <> "")

let private requiredString (element: JsonElement) (name: string) =
    stringProperty element name
    |> Option.defaultWith (fun () -> failwithf "Missing required string property '%s'" name)

let private requiredFloat (element: JsonElement) (name: string) =
    match property element name with
    | Some value when value.ValueKind = JsonValueKind.Number -> value.GetDouble()
    | _ -> failwithf "Missing required numeric property '%s'" name

let private optionalFloat (element: JsonElement) (name: string) =
    match property element name with
    | Some value when value.ValueKind = JsonValueKind.Number -> Some(value.GetDouble())
    | _ -> None

let private optionalInt64 (element: JsonElement) (name: string) =
    match property element name with
    | Some value when value.ValueKind = JsonValueKind.Number -> Some(value.GetInt64())
    | _ -> None

let private keyOf benchmark parameters =
    benchmark + "\u0000" + defaultArg parameters ""

let private displayName benchmark parameters =
    match parameters with
    | Some value when value <> "" -> benchmark + "(" + value + ")"
    | _ -> benchmark

let private perThousand count total =
    if total <= 0L then
        0.0
    else
        float count * 1000.0 / float total

let private budgetKey (budget: BudgetEntry) =
    keyOf budget.Benchmark budget.Parameters

let private resultKey (result: BenchmarkResult) =
    keyOf result.Benchmark result.Parameters

let private ensureNoDuplicates keys description =
    let duplicates =
        keys
        |> List.countBy id
        |> List.filter (fun (_, count) -> count > 1)
        |> List.map fst

    if not duplicates.IsEmpty then
        failwithf "Duplicate %s: %s" description (String.concat ", " duplicates)

let parseBudgetFile (path: string) =
    if not (File.Exists path) then
        failwithf "Budget file not found: %s" path

    use document = JsonDocument.Parse(File.ReadAllText path)
    let root = document.RootElement

    let schemaVersion =
        match optionalInt64 root "schemaVersion" with
        | Some value -> int value
        | None -> failwith "Budget file is missing schemaVersion"

    if schemaVersion <> 1 then
        failwithf "Unsupported budget schemaVersion %d" schemaVersion

    let thresholdsElement = root.GetProperty "thresholds"

    let thresholds =
        { TimePercent = requiredFloat thresholdsElement "timePercent"
          AllocationPercent = requiredFloat thresholdsElement "allocationPercent" }

    let calibrationElement = root.GetProperty "calibration"

    let calibration =
        { At = requiredString calibrationElement "at"
          Command = requiredString calibrationElement "command"
          Job = requiredString calibrationElement "job"
          Machine = requiredString calibrationElement "machine"
          Dotnet = requiredString calibrationElement "dotnet" }

    let budgets =
        [ for entry in (root.GetProperty "budgets").EnumerateArray() ->
              { Benchmark = requiredString entry "benchmark"
                Parameters = optionalString entry "parameters"
                Category = requiredString entry "category"
                BaselineMeanMicroseconds = optionalFloat entry "baselineMeanMicroseconds"
                MeanMicroseconds = requiredFloat entry "meanMicroseconds"
                BaselineAllocatedBytes = optionalFloat entry "baselineAllocatedBytes"
                AllocatedBytes = requiredFloat entry "allocatedBytes" } ]

    ensureNoDuplicates (budgets |> List.map budgetKey) "budget entries"

    budgets
    |> List.iter (fun budget ->
        if
            Double.IsNaN budget.MeanMicroseconds
            || Double.IsInfinity budget.MeanMicroseconds
            || budget.MeanMicroseconds <= 0.0
        then
            failwithf
                "Budget for %s must have a positive meanMicroseconds"
                (displayName budget.Benchmark budget.Parameters)

        if
            Double.IsNaN budget.AllocatedBytes
            || Double.IsInfinity budget.AllocatedBytes
            || budget.AllocatedBytes < 0.0
        then
            failwithf
                "Budget for %s must have a non-negative allocatedBytes"
                (displayName budget.Benchmark budget.Parameters))

    { SchemaVersion = schemaVersion
      Thresholds = thresholds
      Calibration = calibration
      Budgets = budgets }

let private parseArtifactFile (path: string) =
    use document = JsonDocument.Parse(File.ReadAllText path)
    let benchmarks = document.RootElement.GetProperty "Benchmarks"

    [ for benchmark in benchmarks.EnumerateArray() ->
          let typeName = requiredString benchmark "Type"

          let methodName =
              stringProperty benchmark "Method"
              |> Option.orElseWith (fun () -> stringProperty benchmark "MethodTitle")
              |> Option.defaultWith (fun () -> failwithf "Benchmark in %s has no method name" path)

          let statistics = benchmark.GetProperty "Statistics"
          let meanNanoseconds = requiredFloat statistics "Mean"
          let memory = property benchmark "Memory"

          let memoryValue name =
              memory
              |> Option.bind (fun value -> optionalInt64 value name)
              |> Option.defaultValue 0L

          { Benchmark = typeName + "." + methodName
            Parameters = optionalString benchmark "Parameters"
            MeanMicroseconds = meanNanoseconds / 1000.0
            AllocatedBytes = float (memoryValue "BytesAllocatedPerOperation")
            Gen0Collections = memoryValue "Gen0Collections"
            Gen1Collections = memoryValue "Gen1Collections"
            Gen2Collections = memoryValue "Gen2Collections"
            TotalOperations = memoryValue "TotalOperations" } ]

let parseArtifacts (directory: string) : BenchmarkResult list =
    if not (Directory.Exists directory) then
        failwithf "Artifacts directory not found: %s" directory

    let files =
        Directory.GetFiles(directory, "*-report-full.json", SearchOption.AllDirectories)
        |> Array.sort

    if files.Length = 0 then
        failwithf "No BenchmarkDotNet full reports found under %s; run the suite with JsonExporter.Full" directory

    let results =
        [ for file in files do
              yield! parseArtifactFile file ]

    ensureNoDuplicates (results |> List.map resultKey) "benchmark results"

    results

let private percentOver measured budget =
    if budget <= 0.0 then
        None
    else
        Some((measured / budget - 1.0) * 100.0)

let private statusOf (budget: BudgetEntry option) timeExceeded allocationExceeded =
    match budget, timeExceeded, allocationExceeded with
    | None, _, _ -> MissingBudget
    | Some _, true, true -> TimeAndAllocationRegression
    | Some _, true, false -> TimeRegression
    | Some _, false, true -> AllocationRegression
    | Some _, false, false -> Pass

let checkResults (budgetDocument: BudgetDocument) (results: BenchmarkResult list) =
    let budgetMap =
        budgetDocument.Budgets
        |> List.map (fun budget -> budgetKey budget, budget)
        |> Map.ofList

    let checkedResults =
        results
        |> List.map (fun result ->
            let budget = Map.tryFind (resultKey result) budgetMap

            let timeExceeded =
                budget
                |> Option.exists (fun value -> result.MeanMicroseconds > value.MeanMicroseconds)

            let allocationExceeded =
                budget
                |> Option.exists (fun value -> result.AllocatedBytes > value.AllocatedBytes)

            { Result = result
              Budget = budget
              Status = statusOf budget timeExceeded allocationExceeded
              TimeOverBudgetPercent =
                budget
                |> Option.bind (fun value -> percentOver result.MeanMicroseconds value.MeanMicroseconds)
              AllocationOverBudgetPercent =
                budget
                |> Option.bind (fun value -> percentOver result.AllocatedBytes value.AllocatedBytes) })
        |> List.sortBy (fun checkedResult ->
            (checkedResult.Budget
             |> Option.map (fun budget -> budget.Category)
             |> Option.defaultValue "unbudgeted"),
            checkedResult.Result.Benchmark,
            defaultArg checkedResult.Result.Parameters "")

    checkedResults

let private budgetsWithoutResults (budgetDocument: BudgetDocument) (results: BenchmarkResult list) =
    let resultKeys = results |> List.map resultKey |> Set.ofList

    budgetDocument.Budgets
    |> List.filter (fun budget -> not (Set.contains (budgetKey budget) resultKeys))
    |> List.sortBy (fun budget -> budget.Category, budget.Benchmark, defaultArg budget.Parameters "")

let private summarize
    (budgetDocument: BudgetDocument)
    (results: BenchmarkResult list)
    (checkedResults: CheckedResult list)
    requireAll
    =
    let failed = checkedResults |> List.filter (fun result -> result.Status <> Pass)

    let missingBudgets =
        failed |> List.filter (fun result -> result.Status = MissingBudget)

    let withoutResults = budgetsWithoutResults budgetDocument results

    { Total = checkedResults.Length
      Passed = checkedResults.Length - failed.Length
      Failed = failed.Length
      MissingBudgets = missingBudgets.Length
      BudgetsWithoutResults = withoutResults.Length
      PassedAll =
        checkedResults.Length > 0
        && failed.IsEmpty
        && (not requireAll || withoutResults.IsEmpty) }

let private statusText status =
    match status with
    | Pass -> "pass"
    | TimeRegression -> "FAIL time"
    | AllocationRegression -> "FAIL alloc"
    | TimeAndAllocationRegression -> "FAIL time+alloc"
    | MissingBudget -> "FAIL no budget"

let private statusJson status =
    match status with
    | Pass -> "pass"
    | TimeRegression -> "time-regression"
    | AllocationRegression -> "allocation-regression"
    | TimeAndAllocationRegression -> "time-and-allocation-regression"
    | MissingBudget -> "missing-budget"

let private escapeCell (value: string) = value.Replace("|", "\\|")

let private budgetCell digits (budget: BudgetEntry option) selector =
    budget
    |> Option.map selector
    |> Option.map (formatFloat digits)
    |> Option.defaultValue "missing"

let private failureText (checkedResult: CheckedResult) (thresholds: Thresholds) =
    let result = checkedResult.Result
    let name = displayName result.Benchmark result.Parameters

    match checkedResult.Budget with
    | None ->
        sprintf
            "- `%s`: no budget entry; measured %s us and %s B. Add a reviewed budget to budgets.json."
            name
            (formatFloat 3 result.MeanMicroseconds)
            (formatFloat 0 result.AllocatedBytes)
    | Some budget ->
        let timePart =
            match checkedResult.Status with
            | TimeRegression
            | TimeAndAllocationRegression ->
                let baselinePart =
                    match budget.BaselineMeanMicroseconds with
                    | Some baseline ->
                        sprintf
                            ", budget = baseline %s us + %s time threshold"
                            (formatFloat 3 baseline)
                            (formatPercent thresholds.TimePercent)
                    | None -> sprintf " (%s time threshold)" (formatPercent thresholds.TimePercent)

                Some(
                    sprintf
                        "mean %s us exceeds budget %s us (measured %s over budget%s)"
                        (formatFloat 3 result.MeanMicroseconds)
                        (formatFloat 3 budget.MeanMicroseconds)
                        (checkedResult.TimeOverBudgetPercent
                         |> Option.map formatPercent
                         |> Option.defaultValue "?")
                        baselinePart
                )
            | _ -> None

        let allocationPart =
            match checkedResult.Status with
            | AllocationRegression
            | TimeAndAllocationRegression ->
                let baselinePart =
                    match budget.BaselineAllocatedBytes with
                    | Some baseline ->
                        sprintf
                            ", budget = baseline %s B + %s allocation threshold"
                            (formatFloat 0 baseline)
                            (formatPercent thresholds.AllocationPercent)
                    | None -> sprintf " (%s allocation threshold)" (formatPercent thresholds.AllocationPercent)

                Some(
                    sprintf
                        "allocated %s B exceeds budget %s B (measured %s over budget%s)"
                        (formatFloat 0 result.AllocatedBytes)
                        (formatFloat 0 budget.AllocatedBytes)
                        (checkedResult.AllocationOverBudgetPercent
                         |> Option.map formatPercent
                         |> Option.defaultValue "?")
                        baselinePart
                )
            | _ -> None

        let parts = [ timePart; allocationPart ] |> List.choose id
        sprintf "- `%s`: %s." name (String.concat "; " parts)

let private buildMarkdown
    (budgetDocument: BudgetDocument)
    (options: ReportOptions)
    (checkedResults: CheckedResult list)
    (summary: ReportSummary)
    =
    let joinedWithoutResults =
        budgetsWithoutResults budgetDocument (checkedResults |> List.map (fun result -> result.Result))

    let failures = checkedResults |> List.filter (fun result -> result.Status <> Pass)
    let builder = StringBuilder()

    builder.AppendLine("# Fenix benchmark budget report") |> ignore
    builder.AppendLine() |> ignore

    builder.AppendLine(sprintf "- Result: **%s**" (if summary.PassedAll then "PASS" else "FAIL"))
    |> ignore

    builder.AppendLine(sprintf "- Measured: %d" summary.Total) |> ignore
    builder.AppendLine(sprintf "- Within budget: %d" summary.Passed) |> ignore
    builder.AppendLine(sprintf "- Failed: %d" summary.Failed) |> ignore

    builder.AppendLine(sprintf "- Missing budget entries: %d" summary.MissingBudgets)
    |> ignore

    builder.AppendLine(sprintf "- Budgets without results: %d" summary.BudgetsWithoutResults)
    |> ignore

    builder.AppendLine(sprintf "- Artifacts: `%s`" options.Artifacts) |> ignore
    builder.AppendLine(sprintf "- Budgets: `%s`" options.Budgets) |> ignore

    builder.AppendLine(sprintf "- Generated: %s" (DateTime.UtcNow.ToString("O", invariant)))
    |> ignore

    builder.AppendLine() |> ignore

    builder.AppendLine(
        sprintf
            "- Calibration: %s on %s, .NET %s, %s"
            budgetDocument.Calibration.At
            budgetDocument.Calibration.Machine
            budgetDocument.Calibration.Dotnet
            budgetDocument.Calibration.Job
    )
    |> ignore

    builder.AppendLine(
        sprintf
            "- Thresholds: time +%s, allocations +%s (already applied to the budget values)"
            (formatPercent budgetDocument.Thresholds.TimePercent)
            (formatPercent budgetDocument.Thresholds.AllocationPercent)
    )
    |> ignore

    builder.AppendLine() |> ignore

    builder.AppendLine(
        "| Benchmark | Category | Mean (us) | Budget (us) | Allocated (B) | Budget (B) | Gen0/1/2 per 1k ops | Status |"
    )
    |> ignore

    builder.AppendLine("|---|---|---:|---:|---:|---:|---:|---|") |> ignore

    for checkedResult in checkedResults do
        let result = checkedResult.Result

        builder.AppendLine(
            sprintf
                "| %s | %s | %s | %s | %s | %s | %s/%s/%s | %s |"
                (escapeCell (displayName result.Benchmark result.Parameters))
                (escapeCell (
                    checkedResult.Budget
                    |> Option.map (fun budget -> budget.Category)
                    |> Option.defaultValue "unbudgeted"
                ))
                (formatFloat 3 result.MeanMicroseconds)
                (budgetCell 3 checkedResult.Budget (fun budget -> budget.MeanMicroseconds))
                (formatFloat 0 result.AllocatedBytes)
                (budgetCell 0 checkedResult.Budget (fun budget -> budget.AllocatedBytes))
                (formatFloat 3 (perThousand result.Gen0Collections result.TotalOperations))
                (formatFloat 3 (perThousand result.Gen1Collections result.TotalOperations))
                (formatFloat 3 (perThousand result.Gen2Collections result.TotalOperations))
                (statusText checkedResult.Status)
        )
        |> ignore

    builder.AppendLine() |> ignore
    builder.AppendLine("## Failures") |> ignore
    builder.AppendLine() |> ignore

    if failures.IsEmpty then
        builder.AppendLine("Every measured benchmark is within budget.") |> ignore
    else
        for failure in failures do
            builder.AppendLine(failureText failure budgetDocument.Thresholds) |> ignore

    if not joinedWithoutResults.IsEmpty then
        builder.AppendLine() |> ignore
        builder.AppendLine("## Budgets without results") |> ignore
        builder.AppendLine() |> ignore

        for missing in joinedWithoutResults do
            builder.AppendLine(
                sprintf "- `%s` (%s)" (displayName missing.Benchmark missing.Parameters) missing.Category
            )
            |> ignore

        if options.RequireAll then
            builder.AppendLine() |> ignore

            builder.AppendLine("The run was marked `--require-all`, so missing results fail the gate.")
            |> ignore

    builder.ToString()

let private jsonValue (value: string) = JsonValue.Create(value) :> JsonNode

let private jsonFloat (value: float) = JsonValue.Create(value) :> JsonNode

let private jsonInt (value: int64) = JsonValue.Create(value) :> JsonNode

let private jsonBool (value: bool) = JsonValue.Create(value) :> JsonNode

let private resultJson (checkedResult: CheckedResult) =
    let result = checkedResult.Result
    let node = JsonObject()
    node.Add("benchmark", jsonValue result.Benchmark)

    match result.Parameters with
    | Some parameters -> node.Add("parameters", jsonValue parameters)
    | None -> ()

    node.Add(
        "category",
        jsonValue (
            checkedResult.Budget
            |> Option.map (fun budget -> budget.Category)
            |> Option.defaultValue "unbudgeted"
        )
    )

    let measured = JsonObject()
    measured.Add("meanMicroseconds", jsonFloat result.MeanMicroseconds)
    measured.Add("allocatedBytesPerOperation", jsonFloat result.AllocatedBytes)

    measured.Add(
        "gen0CollectionsPer1000Operations",
        jsonFloat (perThousand result.Gen0Collections result.TotalOperations)
    )

    measured.Add(
        "gen1CollectionsPer1000Operations",
        jsonFloat (perThousand result.Gen1Collections result.TotalOperations)
    )

    measured.Add(
        "gen2CollectionsPer1000Operations",
        jsonFloat (perThousand result.Gen2Collections result.TotalOperations)
    )

    measured.Add("gen0Collections", jsonInt result.Gen0Collections)
    measured.Add("gen1Collections", jsonInt result.Gen1Collections)
    measured.Add("gen2Collections", jsonInt result.Gen2Collections)
    measured.Add("totalOperations", jsonInt result.TotalOperations)
    node.Add("measured", measured)

    match checkedResult.Budget with
    | Some budget ->
        let budgetNode = JsonObject()
        budgetNode.Add("meanMicroseconds", jsonFloat budget.MeanMicroseconds)
        budgetNode.Add("allocatedBytes", jsonFloat budget.AllocatedBytes)

        match budget.BaselineMeanMicroseconds with
        | Some value -> budgetNode.Add("baselineMeanMicroseconds", jsonFloat value)
        | None -> ()

        match budget.BaselineAllocatedBytes with
        | Some value -> budgetNode.Add("baselineAllocatedBytes", jsonFloat value)
        | None -> ()

        node.Add("budget", budgetNode)
    | None -> node.Add("budget", null)

    node.Add("status", jsonValue (statusJson checkedResult.Status))

    match checkedResult.TimeOverBudgetPercent with
    | Some value -> node.Add("timeOverBudgetPercent", jsonFloat value)
    | None -> ()

    match checkedResult.AllocationOverBudgetPercent with
    | Some value -> node.Add("allocationOverBudgetPercent", jsonFloat value)
    | None -> ()

    node :> JsonNode

let private buildJson
    (budgetDocument: BudgetDocument)
    (options: ReportOptions)
    (checkedResults: CheckedResult list)
    (summary: ReportSummary)
    =
    let root = JsonObject()
    root.Add("schemaVersion", jsonInt 1)
    root.Add("generatedAtUtc", jsonValue (DateTime.UtcNow.ToString("O", invariant)))
    root.Add("artifacts", jsonValue options.Artifacts)
    root.Add("budgets", jsonValue options.Budgets)
    root.Add("requireAll", jsonBool options.RequireAll)
    root.Add("passed", jsonBool summary.PassedAll)

    let summaryNode = JsonObject()
    summaryNode.Add("total", jsonInt (int64 summary.Total))
    summaryNode.Add("passed", jsonInt (int64 summary.Passed))
    summaryNode.Add("failed", jsonInt (int64 summary.Failed))
    summaryNode.Add("missingBudgets", jsonInt (int64 summary.MissingBudgets))
    summaryNode.Add("budgetsWithoutResults", jsonInt (int64 summary.BudgetsWithoutResults))
    root.Add("summary", summaryNode)

    let thresholds = JsonObject()
    thresholds.Add("timePercent", jsonFloat budgetDocument.Thresholds.TimePercent)
    thresholds.Add("allocationPercent", jsonFloat budgetDocument.Thresholds.AllocationPercent)
    root.Add("thresholds", thresholds)

    let calibration = JsonObject()
    calibration.Add("at", jsonValue budgetDocument.Calibration.At)
    calibration.Add("command", jsonValue budgetDocument.Calibration.Command)
    calibration.Add("job", jsonValue budgetDocument.Calibration.Job)
    calibration.Add("machine", jsonValue budgetDocument.Calibration.Machine)
    calibration.Add("dotnet", jsonValue budgetDocument.Calibration.Dotnet)
    root.Add("calibration", calibration)

    let results = JsonArray()

    for checkedResult in checkedResults do
        results.Add(resultJson checkedResult)

    root.Add("results", results)

    let withoutResults = JsonArray()

    for budget in budgetsWithoutResults budgetDocument (checkedResults |> List.map (fun result -> result.Result)) do
        let item = JsonObject()
        item.Add("benchmark", jsonValue budget.Benchmark)

        match budget.Parameters with
        | Some parameters -> item.Add("parameters", jsonValue parameters)
        | None -> ()

        item.Add("category", jsonValue budget.Category)
        withoutResults.Add(item)

    root.Add("budgetsWithoutResults", withoutResults)

    let failures = JsonArray()

    for checkedResult in checkedResults |> List.filter (fun result -> result.Status <> Pass) do
        failures.Add(jsonValue (failureText checkedResult budgetDocument.Thresholds))

    root.Add("failures", failures)

    let jsonOptions = JsonSerializerOptions()
    jsonOptions.WriteIndented <- true
    root.ToJsonString(jsonOptions)

let private writeReports (options: ReportOptions) (markdown: string) (json: string) =
    Directory.CreateDirectory options.Output |> ignore
    let markdownPath = Path.Combine(options.Output, "benchmark-report.md")
    let jsonPath = Path.Combine(options.Output, "benchmark-report.json")
    File.WriteAllText(markdownPath, markdown)
    File.WriteAllText(jsonPath, json)
    markdownPath, jsonPath

let private defaultBudgetPath () =
    let candidates =
        [ Path.Combine(Directory.GetCurrentDirectory(), "benchmarks", "Fenix.Benchmarks", "budgets.json")
          Path.Combine(AppContext.BaseDirectory, "budgets.json") ]

    candidates |> List.tryFind File.Exists |> Option.defaultValue candidates.Head

let parseCommandLine (args: string[]) =
    let reportRequested =
        args
        |> Array.exists (fun argument ->
            argument = "--report"
            || argument.StartsWith("--report=", StringComparison.Ordinal))

    if not reportRequested then
        RunBenchmarks
    else
        let mutable artifacts = None
        let mutable budgets = None
        let mutable output = None
        let mutable requireAll = false
        let mutable error = None
        let mutable index = 0

        let valueAfter name =
            if index + 1 >= args.Length then
                error <- Some(sprintf "Missing value for %s" name)
                None
            else
                index <- index + 1
                Some args[index]

        while index < args.Length && error.IsNone do
            let argument = args[index]

            match argument with
            | "--report" -> artifacts <- valueAfter argument
            | "--budgets" -> budgets <- valueAfter argument
            | "--output" -> output <- valueAfter argument
            | "--require-all" -> requireAll <- true
            | value when value.StartsWith("--report=", StringComparison.Ordinal) ->
                artifacts <- Some(value.Substring("--report=".Length))
            | value when value.StartsWith("--budgets=", StringComparison.Ordinal) ->
                budgets <- Some(value.Substring("--budgets=".Length))
            | value when value.StartsWith("--output=", StringComparison.Ordinal) ->
                output <- Some(value.Substring("--output=".Length))
            | other -> error <- Some(sprintf "Unknown report option: %s\n\n%s" other usage)

            index <- index + 1

        match error, artifacts with
        | Some message, _ -> InvalidCommandLine message
        | None, None -> InvalidCommandLine("--report requires an artifacts directory\n\n" + usage)
        | None, Some artifactsPath ->
            let budgetsPath = budgets |> Option.defaultWith defaultBudgetPath
            let outputPath = output |> Option.defaultValue "benchmark-report"

            RunReport
                { Artifacts = artifactsPath
                  Budgets = budgetsPath
                  Output = outputPath
                  RequireAll = requireAll }

let run (options: ReportOptions) =
    try
        let budgetDocument = parseBudgetFile options.Budgets
        let results = parseArtifacts options.Artifacts
        let checkedResults = checkResults budgetDocument results
        let summary = summarize budgetDocument results checkedResults options.RequireAll

        let markdown = buildMarkdown budgetDocument options checkedResults summary
        let json = buildJson budgetDocument options checkedResults summary
        let markdownPath, jsonPath = writeReports options markdown json

        printfn
            "Benchmark budgets: %s (measured %d, failed %d, missing budgets %d, budgets without results %d)"
            (if summary.PassedAll then "PASS" else "FAIL")
            summary.Total
            summary.Failed
            summary.MissingBudgets
            summary.BudgetsWithoutResults

        for checkedResult in checkedResults |> List.filter (fun result -> result.Status <> Pass) do
            printfn "%s" (failureText checkedResult budgetDocument.Thresholds)

        printfn "Markdown: %s" markdownPath
        printfn "JSON: %s" jsonPath

        if summary.PassedAll then 0 else 1
    with ex ->
        eprintfn "Benchmark budget report failed: %s" ex.Message
        2
