module Fenix.Benchmarks.Program

open BenchmarkDotNet.Running
open BenchmarkDotNet.Configs
open BenchmarkDotNet.Jobs
open BenchmarkDotNet.Exporters.Json

[<EntryPoint>]
let main args =
    match BudgetReport.parseCommandLine args with
    | BudgetReport.RunReport options -> BudgetReport.run options
    | BudgetReport.InvalidCommandLine message ->
        eprintfn "%s" message
        2
    | BudgetReport.RunBenchmarks ->
        let config =
            DefaultConfig.Instance
                .WithOptions(ConfigOptions.DisableOptimizationsValidator)
                .AddJob(Job.ShortRun.WithWarmupCount(3).WithIterationCount(5))
                .AddExporter(JsonExporter.Full)

        let _ =
            BenchmarkSwitcher
                .FromAssembly(typeof<LayoutBenchmarks.LayoutBench>.Assembly)
                .RunAll(config, args)

        0
