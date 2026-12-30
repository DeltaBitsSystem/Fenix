namespace Fenix.Core

open System

type LogLevel =
    | Verbose = 0
    | Debug = 1
    | Information = 2
    | Warning = 3
    | Error = 4
    | Fatal = 5

module LogArea =
    let Layout = "Layout"
    let Paint = "Paint"
    let Input = "Input"
    let HitTest = "HitTest"
    let Control = "Control"
    let Platform = "Platform"
    let Render = "Render"
    let Elmish = "Elmish"
    let Dsl = "Dsl"
    let Cache = "Cache"

type LogEvent =
    { Level: LogLevel
      Area: string
      Source: obj option
      Message: string
      Timestamp: DateTime
      Properties: Map<string, obj> }

type ILogSink =
    abstract member IsEnabled: LogLevel * string -> bool
    abstract member Log: LogEvent -> unit

module Logger =
    let mutable private sink: ILogSink option = None

    let setSink (s: ILogSink) = sink <- Some s
    let clearSink () = sink <- None
    let getSink () = sink

    let isEnabled (level: LogLevel) (area: string) =
        match sink with
        | Some s -> s.IsEnabled(level, area)
        | None -> false

    let log (level: LogLevel) (area: string) (source: obj option) (message: string) (props: Map<string, obj>) =
        match sink with
        | Some s ->
            if s.IsEnabled(level, area) then
                s.Log
                    { Level = level
                      Area = area
                      Source = source
                      Message = message
                      Timestamp = DateTime.UtcNow
                      Properties = props }
        | None -> ()

    let logf (level: LogLevel) (area: string) (source: obj) (format: string) =
        log level area (Some source) format Map.empty

    let verbose area source msg =
        log LogLevel.Verbose area (Some source) msg Map.empty

    let debug area source msg =
        log LogLevel.Debug area (Some source) msg Map.empty

    let private logLazy level (area: string) (source: obj) (message: unit -> string) =
        if isEnabled level area then
            log level area (Some source) (message ()) Map.empty

    /// The message is built only when somebody listens, so a frame can log without allocating text.
    let debugLazy (area: string) (source: obj) (message: unit -> string) =
        logLazy LogLevel.Debug area source message

    let verboseLazy (area: string) (source: obj) (message: unit -> string) =
        logLazy LogLevel.Verbose area source message

    let infoLazy (area: string) (source: obj) (message: unit -> string) =
        logLazy LogLevel.Information area source message

    let info area source msg =
        log LogLevel.Information area (Some source) msg Map.empty

    let warn area source msg =
        log LogLevel.Warning area (Some source) msg Map.empty

    let error area source msg =
        log LogLevel.Error area (Some source) msg Map.empty

    let fatal area source msg =
        log LogLevel.Fatal area (Some source) msg Map.empty
