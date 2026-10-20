namespace Fenix.Core

open System
open System.IO

type StdErrSink(minLevel: LogLevel, areas: string list) =
    let areaSet = Set.ofList areas
    let hasAreas = not (List.isEmpty areas)

    interface ILogSink with
        member _.IsEnabled(level, area) =
            if int level < int minLevel then false
            elif hasAreas then Set.contains area areaSet
            else true

        member _.Log(evt) =
            let areaTag =
                if String.IsNullOrEmpty(evt.Area) then
                    ""
                else
                    $"[{evt.Area}] "

            let srcTag =
                match evt.Source with
                | None -> ""
                | Some s -> $"({s.GetType().Name}) "

            let propsTag =
                if Map.isEmpty evt.Properties then
                    ""
                else
                    evt.Properties
                    |> Map.toList
                    |> List.map (fun (k, v) -> $"{k}={v}")
                    |> String.concat " "
                    |> fun s -> $" {s}"

            eprintfn "[%O] %s%s%s%s" evt.Level areaTag srcTag evt.Message propsTag

type FileSink(filePath: string, minLevel: LogLevel, areas: string list) =
    let areaSet = Set.ofList areas
    let hasAreas = not (List.isEmpty areas)
    let writer = new StreamWriter(filePath, true)

    do writer.AutoFlush <- true

    interface ILogSink with
        member _.IsEnabled(level, area) =
            if int level < int minLevel then false
            elif hasAreas then Set.contains area areaSet
            else true

        member _.Log(evt) =
            let areaTag =
                if String.IsNullOrEmpty(evt.Area) then
                    ""
                else
                    $"[{evt.Area}] "

            let propsTag =
                if Map.isEmpty evt.Properties then
                    ""
                else
                    evt.Properties
                    |> Map.toList
                    |> List.map (fun (k, v) -> $"{k}={v}")
                    |> String.concat " "
                    |> fun s -> $" {s}"

            writer.WriteLine($"[{evt.Timestamp:O}] [{evt.Level}] {areaTag}{evt.Message}{propsTag}")

    interface IDisposable with
        member _.Dispose() = writer.Dispose()

type DelegateSink(filter: LogEvent -> bool, handler: LogEvent -> unit) =
    interface ILogSink with
        member _.IsEnabled(_level, _area) = true

        member _.Log(evt) =
            if filter evt then
                handler evt

type CompositeSink(sinks: ILogSink list) =
    interface ILogSink with
        member _.IsEnabled(level, area) =
            sinks |> List.exists (fun s -> s.IsEnabled(level, area))

        member _.Log(evt) =
            sinks |> List.iter (fun s -> s.Log(evt))
