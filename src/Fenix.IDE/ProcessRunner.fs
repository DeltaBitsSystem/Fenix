namespace Fenix.IDE

open System
open System.Collections.Generic
open System.Diagnostics
open System.IO
open System.Threading
open System.Threading.Tasks
open Fenix.Platform

type ProcessStream =
    | StandardOutput
    | StandardError

type ProcessOutputLine = { Stream: ProcessStream; Text: string }

type ProcessOperation =
    | BuildOperation
    | RunOperation

type ProcessResult =
    { ExitCode: int
      Cancelled: bool
      Output: ProcessOutputLine list
      DroppedLines: int
      Error: string option }

type ProcessRequest =
    { FileName: string
      Arguments: string list
      WorkingDirectory: string
      MaxRetainedLines: int
      Environment: Map<string, string> }

type LineSplitter = { Pending: string }

module LineSplitter =
    let empty = { Pending = "" }

    let feed (chunk: string) (splitter: LineSplitter) : string list * LineSplitter =
        let combined = splitter.Pending + chunk
        let parts = combined.Split('\n')

        let lines =
            parts
            |> Array.take (parts.Length - 1)
            |> Array.map (fun line -> line.TrimEnd('\r'))
            |> Array.toList

        lines, { Pending = parts.[parts.Length - 1] }

    let flush (splitter: LineSplitter) : string list =
        if String.IsNullOrEmpty splitter.Pending then
            []
        else
            [ splitter.Pending.TrimEnd('\r') ]

module ProcessRunner =
    let defaultMaxRetainedLines = 2000

    let streamName stream =
        match stream with
        | StandardOutput -> "stdout"
        | StandardError -> "stderr"

    let arguments operation projectFile =
        let refresh =
            if ProjectSystem.FenixPackages.needsRefresh projectFile then
                [ "-p:RestoreForceEvaluate=true" ]
            else
                []

        match operation with
        | BuildOperation -> [ "build"; projectFile; "--nologo" ] @ refresh
        | RunOperation -> [ "run"; "--project"; projectFile ] @ refresh

    let request operation projectFile =
        let fullPath = Path.GetFullPath projectFile

        { FileName = "dotnet"
          Arguments = arguments operation fullPath
          WorkingDirectory = Path.GetDirectoryName fullPath
          MaxRetainedLines = defaultMaxRetainedLines
          Environment = Map.empty }

    let configuredRequest operation projectFile configuration =
        let request = request operation projectFile

        { request with
            Arguments = request.Arguments @ [ "--configuration"; configuration ] }

    let resolveProject (path: string) : Result<string, string> =
        if String.IsNullOrWhiteSpace path then
            Error "La ruta del proyecto no puede estar vacia."
        else
            try
                let fullPath = Path.GetFullPath path

                if Directory.Exists fullPath then
                    match Directory.GetFiles(fullPath, "*.fsproj") |> Array.sort with
                    | [| projectFile |] -> Ok projectFile
                    | [||] -> Error(sprintf "No se encontro un archivo .fsproj en '%s'." fullPath)
                    | files ->
                        Error(sprintf "Hay varios archivos .fsproj en '%s': %s." fullPath (String.Join(", ", files)))
                elif
                    fullPath.EndsWith(".fsproj", StringComparison.OrdinalIgnoreCase)
                    && File.Exists fullPath
                then
                    Ok fullPath
                elif File.Exists fullPath then
                    Error(sprintf "La ruta '%s' no es un archivo .fsproj." fullPath)
                else
                    Error(sprintf "No se encontro el proyecto '%s'." fullPath)
            with ex ->
                Error ex.Message

    let private pump (reader: StreamReader) (stream: ProcessStream) (emit: ProcessOutputLine -> unit) =
        try
            let buffer = Array.zeroCreate<char> 4096
            let mutable splitter = LineSplitter.empty
            let mutable finished = false

            while not finished do
                let read = reader.Read(buffer, 0, buffer.Length)

                if read = 0 then
                    finished <- true

                    for line in LineSplitter.flush splitter do
                        emit { Stream = stream; Text = line }
                else
                    let lines, next = LineSplitter.feed (String(buffer, 0, read)) splitter
                    splitter <- next

                    for line in lines do
                        emit { Stream = stream; Text = line }
        with _ ->
            ()

    let run
        (onOutput: ProcessOutputLine -> unit)
        (cancellation: CancellationToken)
        (request: ProcessRequest)
        : ProcessResult =
        if cancellation.IsCancellationRequested then
            { ExitCode = -1
              Cancelled = true
              Output = []
              DroppedLines = 0
              Error = None }
        else
            let retained = Queue<ProcessOutputLine>()
            let maxLines = max 1 request.MaxRetainedLines
            let gate = obj ()
            let mutable dropped = 0
            let cancelled = ref false

            let snapshot () =
                lock gate (fun () -> retained |> Seq.toList)

            let emit line =
                lock gate (fun () ->
                    retained.Enqueue line

                    while retained.Count > maxLines do
                        retained.Dequeue() |> ignore
                        dropped <- dropped + 1

                    try
                        onOutput line
                    with _ ->
                        ())

            let failure (message: string) =
                emit
                    { Stream = StandardError
                      Text = message }

                { ExitCode = -1
                  Cancelled = cancellation.IsCancellationRequested || cancelled.Value
                  Output = snapshot ()
                  DroppedLines = dropped
                  Error = Some message }

            try
                let startInfo =
                    ProcessStartInfo(
                        FileName = request.FileName,
                        WorkingDirectory = request.WorkingDirectory,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true,
                        UseShellExecute = false,
                        CreateNoWindow = true
                    )

                for argument in request.Arguments do
                    startInfo.ArgumentList.Add argument

                for KeyValue(name, value) in request.Environment do
                    startInfo.Environment.[name] <- value

                use child = new Process()
                child.StartInfo <- startInfo

                try
                    if not (child.Start()) then
                        failure (sprintf "No se pudo iniciar '%s'." request.FileName)
                    else
                        use registration =
                            cancellation.Register(
                                Action(fun () ->
                                    cancelled.Value <- true

                                    try
                                        if not child.HasExited then
                                            child.Kill true
                                    with _ ->
                                        ())
                            )

                        let stdoutReader =
                            Task.Run(Action(fun () -> pump child.StandardOutput StandardOutput emit))

                        let stderrReader =
                            Task.Run(Action(fun () -> pump child.StandardError StandardError emit))

                        child.WaitForExit()

                        let readers: Task array = [| stdoutReader; stderrReader |]

                        try
                            Task.WaitAll(readers, 15000) |> ignore
                        with _ ->
                            ()

                        { ExitCode = child.ExitCode
                          Cancelled = cancellation.IsCancellationRequested || cancelled.Value
                          Output = snapshot ()
                          DroppedLines = dropped
                          Error = None }
                with ex ->
                    try
                        if not child.HasExited then
                            child.Kill true
                    with _ ->
                        ()

                    failure ex.Message
            with ex ->
                failure ex.Message

module IdeRuntime =
    let private backgroundWork =
        System.Collections.Concurrent.ConcurrentDictionary<Guid, CancellationTokenSource>()

    let mutable private backgroundClosing = false

    let beginBackgroundWork (timeout: TimeSpan) =
        let id = Guid.NewGuid()
        let source = new CancellationTokenSource(timeout)
        backgroundWork.[id] <- source
        id, source.Token

    let completeBackgroundWork (id: Guid) =
        match backgroundWork.TryRemove id with
        | true, source -> source.Dispose()
        | _ -> ()

    let cancelBackgroundWork () =
        backgroundClosing <- true

        for source in backgroundWork.Values do
            try
                source.Cancel()
            with :? ObjectDisposedException ->
                ()

    let isBackgroundClosing () = backgroundClosing
    let mutable private closeWindow: (unit -> unit) = ignore
    let setCloseWindow action = closeWindow <- action
    let close () = closeWindow ()
    let private gate = obj ()
    let mutable private dispatcher: IDispatcher option = None
    let mutable private activeProjectPath: string option = None
    let mutable private cancellation: CancellationTokenSource option = None

    let setDispatcher (value: IDispatcher) =
        backgroundClosing <- false
        lock gate (fun () -> dispatcher <- Some value)

    let setActiveProject (path: string option) =
        let resolved =
            path
            |> Option.map (fun value ->
                try
                    Path.GetFullPath value
                with _ ->
                    value)

        lock gate (fun () -> activeProjectPath <- resolved)

    let activeProject () = lock gate (fun () -> activeProjectPath)

    let post (action: unit -> unit) =
        let target = lock gate (fun () -> dispatcher)

        match target with
        | Some target ->
            let onUiThread =
                try
                    target.CheckAccess()
                with _ ->
                    true

            if onUiThread then
                action ()
            else
                try
                    target.Post action
                with _ ->
                    action ()
        | None -> action ()

    let beginRun () : CancellationToken =
        lock gate (fun () ->
            cancellation
            |> Option.iter (fun source ->
                if not source.IsCancellationRequested then
                    source.Cancel())

            let next = new CancellationTokenSource()
            cancellation <- Some next
            next.Token)

    let cancelRun () : bool =
        lock gate (fun () ->
            match cancellation with
            | Some source when not source.IsCancellationRequested ->
                source.Cancel()
                true
            | Some _ -> true
            | None -> false)

    let completeRun (token: CancellationToken) =
        lock gate (fun () ->
            match cancellation with
            | Some source when source.Token = token ->
                cancellation <- None
                source.Dispose()
            | _ -> ())
