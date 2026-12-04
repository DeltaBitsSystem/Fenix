module Fenix.Elmish.Tests.ProfilerTests

open System.Diagnostics
open System.IO
open System.Text.Json
open Expecto
open Fenix.Elmish
open Fenix.Elmish.Diagnostics

type private Msg =
    | Increment
    | SetName of string

let tests =
    testList
        "Profiler"
        [ test "message names are union case names" {
              let profiler = FrameProfiler(true)
              Expect.equal (profiler.MessageName(box Increment)) "Increment" "Fieldless case"
              Expect.equal (profiler.MessageName(box (SetName "x"))) "SetName" "Case with fields"
              Expect.equal (profiler.MessageName(box 42)) "Int32" "Non-union falls back to the type name"
          }

          test "a disabled profiler records nothing but still runs the action" {
              let profiler = FrameProfiler(false)
              let value = profiler.Measure("view", "frame", (fun () -> 3))
              Expect.equal value 3 "Action result is returned"
              Expect.equal profiler.Events.Count 0 "Nothing recorded"
          }

          test "summary reports percentiles per frame phase" {
              let profiler = FrameProfiler(true)
              let ms = Stopwatch.Frequency / 1000L

              for i in 1..100 do
                  profiler.Record("paint", "frame", 0L, int64 i * ms)

              let paint = profiler.Summary() |> List.find (fun summary -> summary.Phase = "paint")
              Expect.equal paint.Samples 100 "All samples"
              Expect.floatClose Accuracy.medium paint.P50Ms 50.0 "Median"
              Expect.floatClose Accuracy.medium paint.P95Ms 95.0 "p95"
              Expect.floatClose Accuracy.medium paint.MaxMs 100.0 "Max"
          }

          test "the trace is valid Chrome trace event JSON" {
              let profiler = FrameProfiler(true)
              profiler.Measure("Increment", "update", ignore)
              profiler.Measure("layout", "frame", ignore)
              let path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".json")

              try
                  profiler.WriteTrace path
                  use document = JsonDocument.Parse(File.ReadAllText path)
                  let events = document.RootElement.GetProperty("traceEvents")
                  Expect.equal (events.GetArrayLength()) 2 "Two complete events"
                  Expect.equal (events.[0].GetProperty("ph").GetString()) "X" "Complete event phase"
                  Expect.stringContains (profiler.SummaryText()) "Increment" "Summary lists messages"
              finally
                  File.Delete path
          } ]
