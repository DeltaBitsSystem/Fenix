module Fenix.Platform.Tests.PtyIntegrationTests

open System
open System.Diagnostics
open System.IO
open System.Text
open System.Threading
open Expecto
open Fenix.Terminal
open Fenix.Terminal.Pty

type private Recorder(session: ITerminalSession) =
    let gate = obj ()
    let events = ResizeArray<TerminalEvent>()
    let finished = new ManualResetEventSlim(false)

    let subscription =
        session.Events.Subscribe(
            { new IObserver<TerminalEvent> with
                member _.OnNext value =
                    lock gate (fun () -> events.Add value)

                    match value with
                    | TerminalEvent.Exited _ -> finished.Set()
                    | TerminalEvent.Failed _ -> finished.Set()
                    | TerminalEvent.Output _ -> ()

                member _.OnCompleted() = finished.Set()

                member _.OnError _ = finished.Set() }
        )

    member _.Events = lock gate (fun () -> events |> Seq.toList)

    member this.Text =
        use stream = new MemoryStream()

        for event in this.Events do
            match event with
            | TerminalEvent.Output bytes -> stream.Write(bytes, 0, bytes.Length)
            | TerminalEvent.Exited _
            | TerminalEvent.Failed _ -> ()

        Encoding.UTF8.GetString(stream.ToArray())

    member _.Wait(timeoutMilliseconds: int) = finished.Wait timeoutMilliseconds

    interface IDisposable with
        member _.Dispose() = subscription.Dispose()

let private guardUnix () =
    if not (OperatingSystem.IsLinux() || OperatingSystem.IsMacOS()) then
        Expecto.Tests.skiptest "PTY integration tests run only on Linux and macOS."

let private guardWindows () =
    if not (OperatingSystem.IsWindows()) then
        Expecto.Tests.skiptest "ConPTY integration tests run only on Windows."

let private waitUntil (condition: unit -> bool) (timeoutMilliseconds: int) =
    let watch = Stopwatch.StartNew()
    let mutable result = condition ()

    while not result && watch.ElapsedMilliseconds < int64 timeoutMilliseconds do
        Thread.Sleep 25
        result <- condition ()

    result

let private helperPath () =
    match HelperLocator.locate () with
    | Ok path -> path
    | Error message -> failtestf "The fenix-pty helper is not available: %s" message

let private launch program arguments size =
    { Program = program
      Arguments = arguments
      WorkingDirectory = Path.GetTempPath()
      Environment = Map.empty
      Size = size }

let private startSession program arguments size =
    let host = new PtyHost(ignore)

    match (host :> ITerminalHost).Start(launch program arguments size) with
    | Ok session -> session
    | Error error -> failtestf "The pty session could not start: %A" error

let private terminalEvent (events: TerminalEvent list) =
    events
    |> List.tryPick (function
        | TerminalEvent.Exited exit -> Some exit
        | TerminalEvent.Failed error -> failtestf "The session failed: %A" error
        | TerminalEvent.Output _ -> None)

let private readFrame (stream: Stream) =
    let header = Array.zeroCreate Protocol.HeaderLength
    stream.ReadExactly(header, 0, header.Length)

    match Protocol.decodeHeader header with
    | Error message -> failtestf "The helper sent an invalid frame header: %s" message
    | Ok(frameType, length) ->
        let payload = Array.zeroCreate length

        if length > 0 then
            stream.ReadExactly(payload, 0, length)

        { Type = frameType; Payload = payload }

let private startHelper arguments =
    let info = ProcessStartInfo(helperPath ())
    info.UseShellExecute <- false
    info.RedirectStandardInput <- true
    info.RedirectStandardOutput <- true
    info.RedirectStandardError <- true
    info.CreateNoWindow <- true

    for argument in arguments do
        info.ArgumentList.Add argument

    Process.Start info

let private collectHelperOutput (helper: Process) =
    let stream = helper.StandardOutput.BaseStream
    let output = ResizeArray<byte>()
    let mutable exit = None

    while exit.IsNone do
        let frame = readFrame stream

        match frame.Type with
        | FrameType.Data -> output.AddRange frame.Payload
        | FrameType.Exit ->
            exit <-
                match Protocol.parseExit frame.Payload with
                | Ok value -> Some value
                | Error message -> failtestf "The helper sent an invalid Exit payload: %s" message
        | FrameType.Error -> failtestf "The helper reported an error: %s" (Encoding.UTF8.GetString frame.Payload)
        | other -> failtestf "The helper sent an unexpected %A frame" other

    Encoding.UTF8.GetString(output.ToArray()), exit.Value

let private processGone (pid: int) =
    if OperatingSystem.IsLinux() then
        not (File.Exists(sprintf "/proc/%d" pid))
    else
        try
            (Process.GetProcessById pid).HasExited
        with :? ArgumentException ->
            true

let unixTests =
    testList
        "Pty integration (Unix)"
        [ testCase "a shell sees a tty and the requested size" (fun () ->
              guardUnix ()

              use session =
                  startSession "/bin/sh" [ "-c"; "tty; stty size; printf 'ok\\n'" ] { Columns = 100; Rows = 30 }

              use recorder = new Recorder(session)
              Expect.isTrue (recorder.Wait 10000) "The shell exits"
              let text = recorder.Text
              Expect.stringContains text "/dev/" "The shell runs on a pseudo terminal"
              Expect.stringContains text "30 100" "stty reports the requested rows and columns"
              Expect.stringContains text "ok" "The shell output is relayed"

              Expect.equal
                  (terminalEvent recorder.Events)
                  (Some { ExitCode = 0; Signal = None })
                  "The exit status is reported")

          testCase "resize reaches the shell and raises SIGWINCH" (fun () ->
              guardUnix ()

              let script =
                  "trap 'echo WINCH; stty size' WINCH; stty size; i=0; while [ $i -lt 100 ]; do sleep 0.1; i=$((i+1)); done"

              use session = startSession "/bin/sh" [ "-c"; script ] { Columns = 80; Rows = 24 }
              use recorder = new Recorder(session)
              Expect.isTrue (waitUntil (fun () -> recorder.Text.Contains "24 80") 5000) "The initial size is reported"
              session.Resize { Columns = 120; Rows = 40 }

              Expect.isTrue
                  (waitUntil (fun () -> recorder.Text.Contains "40 120") 5000)
                  "The resized dimensions reach stty"

              Expect.stringContains recorder.Text "WINCH" "The shell received SIGWINCH")

          testCase "Ctrl+C interrupts a foreground process and the shell keeps running" (fun () ->
              guardUnix ()
              use session = startSession "/bin/sh" [] { Columns = 80; Rows = 24 }
              use recorder = new Recorder(session)
              Thread.Sleep 300
              session.Write(Encoding.UTF8.GetBytes "sleep 100\n")
              Thread.Sleep 500
              session.Write [| 0x03uy |]
              Thread.Sleep 200
              session.Write(Encoding.UTF8.GetBytes "printf '\\x43\\x54\\x52\\x4c\\n'\n")

              Expect.isTrue
                  (waitUntil (fun () -> recorder.Text.Contains "CTRL") 5000)
                  "The shell executes a command after the interrupt"

              session.Write(Encoding.UTF8.GetBytes "exit\n")
              Expect.isTrue (recorder.Wait 10000) "The shell exits"

              Expect.equal
                  (terminalEvent recorder.Events)
                  (Some { ExitCode = 0; Signal = None })
                  "A clean shell exit is reported")

          testCase "the exit code is reported" (fun () ->
              guardUnix ()
              use session = startSession "/bin/sh" [ "-c"; "exit 7" ] { Columns = 80; Rows = 24 }
              use recorder = new Recorder(session)
              Expect.isTrue (recorder.Wait 10000) "The shell exits"

              Expect.equal
                  (terminalEvent recorder.Events)
                  (Some { ExitCode = 7; Signal = None })
                  "The exit code is preserved")

          testCase "a large paste reaches an echoing program without deadlocking" (fun () ->
              guardUnix ()
              use session = startSession "/bin/cat" [] { Columns = 80; Rows = 24 }
              use recorder = new Recorder(session)
              let line = String('x', 99) + "\n"
              let paste = Encoding.ASCII.GetBytes(String.replicate 5000 line)

              let writer =
                  Tasks.Task.Run(fun () ->
                      session.Write paste
                      session.Write [| 0x04uy |])

              Expect.isTrue (writer.Wait 10000) "Writing half a megabyte to the terminal completes"
              Expect.isTrue (recorder.Wait 10000) "cat reaches end of input and exits"

              Expect.isGreaterThanOrEqual
                  (recorder.Text |> Seq.filter ((=) 'x') |> Seq.length)
                  (2 * 5000 * 99)
                  "Both the echo and the program output arrive")

          testCase "the shell starts with default signal dispositions" (fun () ->
              guardUnix ()

              use session =
                  startSession "/bin/sh" [ "-c"; "yes | head -n 1 >/dev/null; echo done" ] { Columns = 80; Rows = 24 }

              use recorder = new Recorder(session)
              Expect.isTrue (recorder.Wait 10000) "The pipeline finishes"
              Expect.stringContains recorder.Text "done" "The shell continues after the pipeline"

              Expect.isFalse
                  (recorder.Text.Contains("Broken pipe", StringComparison.OrdinalIgnoreCase))
                  "SIGPIPE ends the writer silently instead of being ignored")

          testCase "a signalled child reports the signal" (fun () ->
              guardUnix ()

              use session =
                  startSession "/bin/sh" [ "-c"; "kill -TERM $$" ] { Columns = 80; Rows = 24 }

              use recorder = new Recorder(session)
              Expect.isTrue (recorder.Wait 10000) "The shell exits"

              match terminalEvent recorder.Events with
              | Some exit ->
                  Expect.equal exit.Signal (Some 15) "SIGTERM is reported"
                  Expect.equal exit.ExitCode 143 "The exit code follows the 128 plus signal convention"
              | None -> failtest "The session did not report an exit")

          testCase "terminating a session removes the shell process" (fun () ->
              guardUnix ()

              let session =
                  startSession "/bin/sh" [ "-c"; "sleep 100" ] { Columns = 80; Rows = 24 }

              try
                  let pid =
                      session.ProcessId
                      |> Option.defaultWith (fun () -> failtest "The child pid must be reported after Ready")

                  session.Terminate()
                  session.Terminate()
                  Expect.isTrue (waitUntil (fun () -> processGone pid) 5000) "The shell process is gone"
              finally
                  session.Dispose()
                  session.Dispose())

          testCase "the working directory and environment are inherited" (fun () ->
              guardUnix ()

              let directory =
                  Path.Combine(Path.GetTempPath(), "fenix-pty-cwd-" + Guid.NewGuid().ToString("N"))

              Directory.CreateDirectory directory |> ignore

              try
                  let host = new PtyHost(ignore)
                  let directoryName = Path.GetFileName directory

                  let launch =
                      { Program = "/bin/sh"
                        Arguments = [ "-c"; "pwd; printf 'var=%s' \"$FENIX_PTY_TEST\"" ]
                        WorkingDirectory = directory
                        Environment = Map.ofList [ "FENIX_PTY_TEST", "fenix-pty" ]
                        Size = { Columns = 80; Rows = 24 } }

                  match (host :> ITerminalHost).Start launch with
                  | Error error -> failtestf "The pty session could not start: %A" error
                  | Ok session ->
                      use session = session
                      use recorder = new Recorder(session)
                      Expect.isTrue (recorder.Wait 10000) "The shell exits"
                      Expect.stringContains recorder.Text directoryName "The shell starts in the requested directory"
                      Expect.stringContains recorder.Text "var=fenix-pty" "The environment override reaches the shell"
              finally
                  Directory.Delete(directory, true))

          testCase "the helper speaks Ready, Data and Exit on stdout" (fun () ->
              guardUnix ()

              use helper =
                  startHelper
                      [ "--cols"
                        "80"
                        "--rows"
                        "24"
                        "--"
                        "/bin/sh"
                        "-c"
                        "printf hello; exit 5" ]

              let first = readFrame helper.StandardOutput.BaseStream
              Expect.equal first.Type FrameType.Ready "The first frame is Ready"

              match Protocol.parseReady first.Payload with
              | Ok ready ->
                  Expect.equal ready.ProtocolVersion Protocol.Version "The protocol version is one"
                  Expect.isGreaterThan ready.ChildPid 0 "The child pid is reported"
                  Expect.isGreaterThan ready.HelperPid 0 "The helper pid is reported"
              | Error message -> failtestf "The Ready payload is invalid: %s" message

              let output, exit = collectHelperOutput helper
              Expect.equal output "hello" "Data frames carry the raw terminal output"
              Expect.equal exit { ExitCode = 5; Signal = None } "The exit status is reported"
              Expect.isTrue (helper.WaitForExit 5000) "The helper exits after the child"
              Expect.equal helper.ExitCode 0 "The helper itself exits cleanly")

          testCase "invalid arguments produce an Error frame" (fun () ->
              guardUnix ()
              use helper = startHelper [ "--cols"; "0"; "--rows"; "24"; "--"; "/bin/sh" ]
              let first = readFrame helper.StandardOutput.BaseStream
              Expect.equal first.Type FrameType.Error "The first frame is Error"

              Expect.stringContains
                  (Encoding.UTF8.GetString first.Payload)
                  "positive"
                  "The error explains the invalid size"

              Expect.isTrue (helper.WaitForExit 5000) "The helper exits"
              Expect.equal helper.ExitCode 2 "Invalid arguments exit with a usage code") ]

let windowsTests =
    testList
        "Pty integration (Windows)"
        [ testCase "cmd echoes output" (fun () ->
              guardWindows ()
              use session = startSession "cmd.exe" [ "/c"; "echo ok" ] { Columns = 80; Rows = 24 }
              use recorder = new Recorder(session)
              Expect.isTrue (recorder.Wait 10000) "The shell exits"
              Expect.stringContains recorder.Text "ok" "The shell output is relayed"

              Expect.equal
                  (terminalEvent recorder.Events)
                  (Some { ExitCode = 0; Signal = None })
                  "The exit status is reported")

          testCase "the exit code is reported" (fun () ->
              guardWindows ()
              use session = startSession "cmd.exe" [ "/c"; "exit 7" ] { Columns = 80; Rows = 24 }
              use recorder = new Recorder(session)
              Expect.isTrue (recorder.Wait 10000) "The shell exits"

              Expect.equal
                  (terminalEvent recorder.Events)
                  (Some { ExitCode = 7; Signal = None })
                  "The exit code is preserved")

          testCase "a bare program name is resolved on PATH" (fun () ->
              guardWindows ()
              use session = startSession "cmd" [ "/c"; "echo found" ] { Columns = 80; Rows = 24 }
              use recorder = new Recorder(session)
              Expect.isTrue (recorder.Wait 10000) "The shell exits"
              Expect.stringContains recorder.Text "found" "cmd without extension or directory starts")

          testCase "a large paste reaches the console without deadlocking" (fun () ->
              guardWindows ()
              use session = startSession "cmd.exe" [] { Columns = 80; Rows = 24 }
              use recorder = new Recorder(session)

              let paste =
                  Encoding.ASCII.GetBytes(String.replicate 2000 ("rem " + String('x', 95) + "\r"))

              let writer =
                  Tasks.Task.Run(fun () ->
                      session.Write paste
                      session.Write(Encoding.ASCII.GetBytes "exit\r"))

              Expect.isTrue (writer.Wait 20000) "Writing the paste completes"
              Expect.isTrue (recorder.Wait 20000) "cmd processes the paste and exits")

          testCase "ConPTY accepts a resize" (fun () ->
              guardWindows ()

              use session =
                  startSession "cmd.exe" [ "/c"; "ping -n 20 127.0.0.1 >nul & echo done" ] { Columns = 80; Rows = 24 }

              use recorder = new Recorder(session)
              session.Resize { Columns = 100; Rows = 30 }
              Expect.isTrue (recorder.Wait 20000) "The shell exits"

              Expect.equal
                  (terminalEvent recorder.Events)
                  (Some { ExitCode = 0; Signal = None })
                  "The session survives the resize")

          testCase "Ctrl+C interrupts a foreground process" (fun () ->
              guardWindows ()

              use session =
                  startSession "cmd.exe" [ "/c"; "ping -n 100 127.0.0.1" ] { Columns = 80; Rows = 24 }

              use recorder = new Recorder(session)
              Thread.Sleep 500
              session.Write [| 0x03uy |]
              Expect.isTrue (recorder.Wait 10000) "The interrupt ends the foreground process")

          testCase "terminating a session removes the child process" (fun () ->
              guardWindows ()

              let session =
                  startSession "cmd.exe" [ "/c"; "ping -n 100 127.0.0.1" ] { Columns = 80; Rows = 24 }

              try
                  let pid =
                      session.ProcessId
                      |> Option.defaultWith (fun () -> failtest "The child pid must be reported after Ready")

                  session.Terminate()
                  Expect.isTrue (waitUntil (fun () -> processGone pid) 5000) "The child process is gone"
              finally
                  session.Dispose()) ]

let tests = testList "Pty" [ unixTests; windowsTests ]
