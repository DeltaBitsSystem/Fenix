namespace Fenix.Elmish.Diagnostics

open System
open System.Collections.Generic
open System.Diagnostics
open System.IO
open System.Text
open Microsoft.FSharp.Reflection

type ProfileEvent =
    { Name: string
      Category: string
      StartTicks: int64
      DurationTicks: int64 }

type PhaseSummary =
    { Phase: string
      Samples: int
      P50Ms: float
      P95Ms: float
      MaxMs: float
      TotalMs: float }

/// Records frame phases and message updates. Disabled profilers cost one
/// branch per measurement. Enable with FENIX_PROFILE=<trace.json>; the trace
/// uses the Chrome trace event format (open it in ui.perfetto.dev).
type FrameProfiler(enabled: bool, ?capacity: int) =
    let capacity = defaultArg capacity 200_000
    let events = List<ProfileEvent>()
    let origin = Stopwatch.GetTimestamp()
    let caseNames = Dictionary<Type, obj -> string>()
    let mutable dropped = 0

    let ticksToMicros (ticks: int64) =
        float ticks * 1_000_000.0 / float Stopwatch.Frequency

    let ticksToMs (ticks: int64) =
        float ticks * 1000.0 / float Stopwatch.Frequency

    member _.Enabled = enabled

    member _.Events = events :> IReadOnlyList<ProfileEvent>

    member _.Dropped = dropped

    member _.Record(name, category, startTicks, durationTicks) =
        if enabled then
            if events.Count < capacity then
                events.Add
                    { Name = name
                      Category = category
                      StartTicks = startTicks
                      DurationTicks = durationTicks }
            else
                dropped <- dropped + 1

    member this.Measure(name: string, category: string, action: unit -> 'T) : 'T =
        if not enabled then
            action ()
        else
            let start = Stopwatch.GetTimestamp()

            try
                action ()
            finally
                this.Record(name, category, start, Stopwatch.GetTimestamp() - start)

    member _.MessageName(msg: obj) =
        match msg with
        | null -> "null"
        | _ ->
            let messageType = msg.GetType()

            let reader =
                match caseNames.TryGetValue messageType with
                | true, reader -> reader
                | false, _ ->
                    let unionType =
                        if FSharpType.IsUnion(messageType, true) then
                            Some messageType
                        elif
                            not (isNull messageType.BaseType)
                            && FSharpType.IsUnion(messageType.BaseType, true)
                        then
                            Some messageType.BaseType
                        else
                            None

                    let reader: obj -> string =
                        match unionType with
                        | Some unionType ->
                            let cases = FSharpType.GetUnionCases(unionType, true)
                            let tag = FSharpValue.PreComputeUnionTagReader(unionType, true)
                            fun value -> cases.[tag value].Name
                        | None -> fun _ -> messageType.Name

                    caseNames.[messageType] <- reader
                    reader

            reader msg

    member _.Summary() : PhaseSummary list =
        events
        |> Seq.groupBy (fun event -> event.Category, event.Name)
        |> Seq.filter (fun ((category, _), _) -> category = "frame")
        |> Seq.map (fun ((_, name), group) ->
            let durations =
                group
                |> Seq.map (fun event -> ticksToMs event.DurationTicks)
                |> Seq.sort
                |> Seq.toArray

            let percentile p =
                durations.[min (durations.Length - 1) (int (Math.Ceiling(p * float durations.Length)) - 1 |> max 0)]

            { Phase = name
              Samples = durations.Length
              P50Ms = percentile 0.50
              P95Ms = percentile 0.95
              MaxMs = Array.last durations
              TotalMs = Array.sum durations })
        |> Seq.sortByDescending (fun summary -> summary.TotalMs)
        |> Seq.toList

    member this.SlowestMessages(count: int) =
        events
        |> Seq.filter (fun event -> event.Category = "update")
        |> Seq.groupBy (fun event -> event.Name)
        |> Seq.map (fun (name, group) ->
            let durations =
                group |> Seq.map (fun event -> ticksToMs event.DurationTicks) |> Seq.toArray

            name, durations.Length, Array.max durations, Array.sum durations)
        |> Seq.sortByDescending (fun (_, _, _, total) -> total)
        |> Seq.truncate count
        |> Seq.toList

    member this.SummaryText() =
        let builder = StringBuilder()

        let frames = events |> Seq.filter (fun event -> event.Name = "frame") |> Seq.length

        builder.AppendLine(sprintf "Fenix profile: %d frames, %d events, %d dropped" frames events.Count dropped)
        |> ignore

        builder.AppendLine(sprintf "%-12s %7s %9s %9s %9s %10s" "phase" "count" "p50 ms" "p95 ms" "max ms" "total ms")
        |> ignore

        for summary in this.Summary() do
            builder.AppendLine(
                sprintf
                    "%-12s %7d %9.3f %9.3f %9.3f %10.1f"
                    summary.Phase
                    summary.Samples
                    summary.P50Ms
                    summary.P95Ms
                    summary.MaxMs
                    summary.TotalMs
            )
            |> ignore

        match this.SlowestMessages 8 with
        | [] -> ()
        | messages ->
            builder.AppendLine "messages (by total update time)" |> ignore

            for name, count, maxMs, totalMs in messages do
                builder.AppendLine(sprintf "  %-30s %7d x  max %8.3f ms  total %9.1f ms" name count maxMs totalMs)
                |> ignore

        builder.ToString()

    member _.WriteTrace(path: string) =
        let directory = Path.GetDirectoryName(Path.GetFullPath path)

        if not (String.IsNullOrEmpty directory) then
            Directory.CreateDirectory directory |> ignore

        use writer = new StreamWriter(path, false, UTF8Encoding(false))
        writer.Write "{\"traceEvents\":["

        let escape (value: string) =
            value.Replace("\\", "\\\\").Replace("\"", "\\\"")

        events
        |> Seq.iteri (fun index event ->
            if index > 0 then
                writer.Write ','

            writer.Write(
                sprintf
                    "{\"name\":\"%s\",\"cat\":\"%s\",\"ph\":\"X\",\"ts\":%.3f,\"dur\":%.3f,\"pid\":1,\"tid\":1}"
                    (escape event.Name)
                    event.Category
                    (ticksToMicros (event.StartTicks - origin))
                    (ticksToMicros event.DurationTicks)
            ))

        writer.Write "],\"displayTimeUnit\":\"ms\"}"

    static member FromEnvironment() =
        match Environment.GetEnvironmentVariable "FENIX_PROFILE" with
        | null
        | "" -> FrameProfiler(false), None
        | path -> FrameProfiler(true), Some(Path.GetFullPath path)
