namespace Fenix.Terminal.Pty

open System
open System.Collections.Generic
open System.Diagnostics
open System.IO
open System.Text
open System.Threading
open System.Threading.Tasks
open Fenix.Terminal

type private EventSink() =
    let gate = obj ()
    let dispatch = obj ()
    let observers = ResizeArray<IObserver<TerminalEvent>>()
    let pending = Queue<TerminalEvent>()
    let mutable completed = false

    member _.Publish(value: TerminalEvent) =
        let targets =
            lock gate (fun () ->
                if completed then
                    [||]
                elif observers.Count = 0 then
                    pending.Enqueue value
                    [||]
                else
                    observers.ToArray())

        if targets.Length > 0 then
            lock dispatch (fun () -> targets |> Array.iter (fun observer -> observer.OnNext value))

    member _.Subscribe(observer: IObserver<TerminalEvent>) =
        lock gate (fun () -> observers.Add observer)

        lock dispatch (fun () ->
            while pending.Count > 0 do
                observer.OnNext(pending.Dequeue())

            if completed then
                observer.OnCompleted())

        { new IDisposable with
            member _.Dispose() =
                lock gate (fun () -> observers.Remove observer |> ignore) }

    member _.Complete() =
        let targets =
            lock gate (fun () ->
                completed <- true
                observers.ToArray())

        lock dispatch (fun () -> targets |> Array.iter (fun observer -> observer.OnCompleted()))

    interface IObservable<TerminalEvent> with
        member this.Subscribe(observer) = this.Subscribe observer

module private PtyFrames =

    let errorFromHelper (message: string) =
        let prefix = "unsupported-platform: "

        if message.StartsWith(prefix, StringComparison.Ordinal) then
            TerminalError.UnsupportedPlatform(message.Substring prefix.Length)
        else
            TerminalError.LaunchFailed message

    let readFrame (stream: Stream) =
        let header = Array.zeroCreate Protocol.HeaderLength
        stream.ReadExactly(header, 0, header.Length)

        match Protocol.decodeHeader header with
        | Error message -> Error message
        | Ok(frameType, length) ->
            let payload = Array.zeroCreate length

            if length > 0 then
                stream.ReadExactly(payload, 0, length)

            Ok { Type = frameType; Payload = payload }

type private PtySession(helperProcess: Process, log: string -> unit) =
    let gate = obj ()
    let writeGate = obj ()
    let id = Guid.NewGuid().ToString("N")
    let sink = EventSink()
    let stdin = helperProcess.StandardInput.BaseStream
    let stdout = helperProcess.StandardOutput.BaseStream
    let stderr = helperProcess.StandardError
    let mutable disposed = false
    let mutable terminated = false
    let mutable finished = false
    let mutable ready: ReadyInfo option = None

    let isDisposed () = lock gate (fun () -> disposed)

    let isTerminated () = lock gate (fun () -> terminated)

    let tryFinish () =
        lock gate (fun () ->
            if disposed || finished then
                false
            else
                finished <- true
                true)

    let sendRaw frameType payload =
        let frame = Protocol.encode frameType payload

        lock writeGate (fun () ->
            stdin.Write(frame, 0, frame.Length)
            stdin.Flush())

    let terminateCore () =
        let shouldTerminate =
            lock gate (fun () ->
                if terminated then
                    false
                else
                    terminated <- true
                    true)

        if shouldTerminate then
            try
                sendRaw FrameType.Terminate Array.empty<byte>
            with _ ->
                ()

            lock writeGate (fun () ->
                try
                    stdin.Close()
                with _ ->
                    ())

            try
                if not (helperProcess.WaitForExit 2000) then
                    helperProcess.Kill true
            with _ ->
                ()

    let failOnce error =
        if tryFinish () then
            sink.Publish(TerminalEvent.Failed error)
            sink.Complete()
            terminateCore ()

    let publishOutput payload =
        let allowed = lock gate (fun () -> not disposed && not finished)

        if allowed then
            sink.Publish(TerminalEvent.Output payload)

    let finish exit =
        if tryFinish () then
            sink.Publish(TerminalEvent.Exited exit)
            sink.Complete()

    let sendFrame frameType payload =
        if not (isTerminated ()) then
            try
                sendRaw frameType payload
            with ex ->
                let shouldReport =
                    lock gate (fun () -> not disposed && not terminated && not finished)

                if shouldReport then
                    failOnce (TerminalError.ProtocolFailed ex.Message)

    let processExit () =
        try
            if helperProcess.WaitForExit 1000 then
                Some helperProcess.ExitCode
            else
                None
        with _ ->
            None

    let outputClosed () =
        if not (isDisposed ()) then
            let requested = isTerminated ()

            match processExit () with
            | Some code when requested -> finish { ExitCode = code; Signal = None }
            | Some _ -> failOnce (TerminalError.ProtocolFailed "the helper exited without reporting the child status")
            | None -> failOnce (TerminalError.ProtocolFailed "the helper closed its output unexpectedly")

    let rec readLoop () =
        if not (isDisposed ()) then
            match PtyFrames.readFrame stdout with
            | Error message -> failOnce (TerminalError.ProtocolFailed message)
            | Ok frame ->
                match frame.Type with
                | FrameType.Data ->
                    publishOutput frame.Payload
                    readLoop ()
                | FrameType.Exit ->
                    match Protocol.parseExit frame.Payload with
                    | Ok exit -> finish exit
                    | Error message -> failOnce (TerminalError.ProtocolFailed message)
                | FrameType.Error ->
                    let message = Encoding.UTF8.GetString frame.Payload
                    failOnce (TerminalError.ProtocolFailed message)
                | FrameType.Ready -> failOnce (TerminalError.ProtocolFailed "the helper sent a second Ready frame")
                | frameType ->
                    failOnce (TerminalError.ProtocolFailed(sprintf "the helper sent an unexpected %A frame" frameType))

    let runReader () =
        try
            readLoop ()
        with
        | :? EndOfStreamException -> outputClosed ()
        | :? ObjectDisposedException -> ()
        | :? IOException when isDisposed () -> ()
        | ex -> failOnce (TerminalError.ProtocolFailed ex.Message)

    let runStderr () =
        try
            let mutable line = stderr.ReadLine()

            while not (isNull line) && not (isDisposed ()) do
                log line
                line <- stderr.ReadLine()
        with _ ->
            ()

    member _.ReadReady() =
        try
            match PtyFrames.readFrame stdout with
            | Ok frame when frame.Type = FrameType.Ready ->
                Protocol.parseReady frame.Payload
                |> Result.mapError TerminalError.ProtocolFailed
            | Ok frame when frame.Type = FrameType.Error ->
                Error(PtyFrames.errorFromHelper (Encoding.UTF8.GetString frame.Payload))
            | Ok frame ->
                Error(TerminalError.ProtocolFailed(sprintf "expected a Ready frame but received %A" frame.Type))
            | Error message -> Error(TerminalError.ProtocolFailed message)
        with
        | :? EndOfStreamException -> Error(TerminalError.ProtocolFailed "the helper closed its output before Ready")
        | ex -> Error(TerminalError.ProtocolFailed ex.Message)

    member _.Initialize(info: ReadyInfo) =
        lock gate (fun () -> ready <- Some info)

        Task.Factory.StartNew(Action(runReader), TaskCreationOptions.LongRunning)
        |> ignore

        Task.Factory.StartNew(Action(runStderr), TaskCreationOptions.LongRunning)
        |> ignore

    interface ITerminalSession with
        member _.Id = id

        member _.ProcessId =
            lock gate (fun () -> ready |> Option.map (fun info -> info.ChildPid))

        member _.Events = sink :> IObservable<TerminalEvent>

        member _.Write payload =
            if not (isNull payload) && payload.Length > 0 then
                if payload.Length <= Protocol.MaxDataLength then
                    sendFrame FrameType.ClientData payload
                else
                    let mutable offset = 0

                    while offset < payload.Length && not (isTerminated ()) do
                        let count = min Protocol.MaxDataLength (payload.Length - offset)
                        sendFrame FrameType.ClientData payload[offset .. offset + count - 1]
                        offset <- offset + count

        member _.Resize size =
            if
                size.Columns < 1
                || size.Rows < 1
                || size.Columns > int UInt16.MaxValue
                || size.Rows > int UInt16.MaxValue
            then
                failOnce (TerminalError.ProtocolFailed "the terminal size is out of range")
            else
                sendFrame FrameType.Resize (Protocol.encodeResize size)

        member _.Terminate() = terminateCore ()

    interface IDisposable with
        member _.Dispose() =
            let alreadyDisposed =
                lock gate (fun () ->
                    if disposed then
                        true
                    else
                        disposed <- true
                        false)

            if not alreadyDisposed then
                terminateCore ()

                try
                    stdin.Dispose()
                with _ ->
                    ()

                try
                    stdout.Dispose()
                with _ ->
                    ()

                try
                    stderr.Dispose()
                with _ ->
                    ()

                sink.Complete()

                try
                    helperProcess.Dispose()
                with _ ->
                    ()

type PtyHost(?log: string -> unit) =
    let log = defaultArg log (fun line -> Console.Error.WriteLine line)

    interface ITerminalHost with
        member _.IsAvailable = HelperLocator.isAvailable ()

        member _.Start launch =
            match HelperLocator.locate () with
            | Error message -> Error(TerminalError.HelperNotFound message)
            | Ok helperPath ->
                if String.IsNullOrWhiteSpace launch.Program then
                    Error(TerminalError.LaunchFailed "No program was specified.")
                elif launch.Size.Columns < 1 || launch.Size.Rows < 1 then
                    Error(TerminalError.ProtocolFailed "The terminal size must be positive.")
                else
                    try
                        let info = ProcessStartInfo()
                        info.FileName <- helperPath
                        info.UseShellExecute <- false
                        info.RedirectStandardInput <- true
                        info.RedirectStandardOutput <- true
                        info.RedirectStandardError <- true
                        info.CreateNoWindow <- true

                        if not (String.IsNullOrWhiteSpace launch.WorkingDirectory) then
                            info.WorkingDirectory <- launch.WorkingDirectory

                        info.ArgumentList.Add "--cols"
                        info.ArgumentList.Add(string launch.Size.Columns)
                        info.ArgumentList.Add "--rows"
                        info.ArgumentList.Add(string launch.Size.Rows)
                        info.ArgumentList.Add "--"
                        info.ArgumentList.Add launch.Program

                        for argument in launch.Arguments do
                            info.ArgumentList.Add argument

                        for KeyValue(key, value) in launch.Environment do
                            info.Environment[key] <- value

                        match Process.Start info with
                        | null -> Error(TerminalError.LaunchFailed "The helper process could not be started.")
                        | helperProcess ->
                            let session = new PtySession(helperProcess, log)
                            let handshake = Task.Run(fun () -> session.ReadReady())

                            if not (handshake.Wait 5000) then
                                (session :> IDisposable).Dispose()

                                Error(
                                    TerminalError.ProtocolFailed "The helper did not report Ready within five seconds."
                                )
                            else
                                match handshake.Result with
                                | Ok ready ->
                                    session.Initialize ready
                                    Ok(session :> ITerminalSession)
                                | Error error ->
                                    (session :> IDisposable).Dispose()
                                    Error error
                    with ex ->
                        Error(TerminalError.LaunchFailed ex.Message)
