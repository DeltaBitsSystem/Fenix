module Fenix.Benchmarks.Program

open BenchmarkDotNet.Running
open BenchmarkDotNet.Configs
open BenchmarkDotNet.Jobs

[<EntryPoint>]
let main _ =
    let config =
        DefaultConfig.Instance
            .WithOptions(ConfigOptions.DisableOptimizationsValidator)
            .AddJob(Job.ShortRun.WithWarmupCount(3).WithIterationCount(5))

    let _ =
        BenchmarkSwitcher
            .FromAssembly(typeof<FontBenchmarks.FontBench>.Assembly)
            .RunAll(config)

    0
