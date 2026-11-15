module Fenix.IDE.Tests.ProcessRunnerTests

open System
open System.Collections.Concurrent
open System.IO
open System.Threading
open System.Threading.Tasks
open Expecto
open Fenix.IDE

let private temporaryRoot prefix =
    let basePath =
        if Directory.Exists "/tmp/opencode" then
            "/tmp/opencode"
        else
            Path.GetTempPath()

    let path = Path.Combine(basePath, prefix + Guid.NewGuid().ToString("N"))
    Directory.CreateDirectory path |> ignore
    path

let private expectOk result =
    match result with
    | Result.Ok value -> value
    | Result.Error message -> failtest message

let private outputText (result: ProcessResult) =
    result.Output |> List.map (fun line -> line.Text) |> String.concat "\n"

let private sdkAvailable =
    lazy
        (try
            let request =
                { FileName = "dotnet"
                  Arguments = [ "--version" ]
                  WorkingDirectory = Directory.GetCurrentDirectory()
                  MaxRetainedLines = 10
                  Environment = Map.empty }

            let result = ProcessRunner.run ignore CancellationToken.None request
            result.Error.IsNone && result.ExitCode = 0
         with _ ->
             false)

let private skipWithoutSdk () =
    if not sdkAvailable.Value then
        Expecto.Tests.skiptest "The dotnet SDK is not available in this environment."

let private createProject name =
    let root = temporaryRoot "fenix-runner-"
    let opened = ProjectSystem.createProjectAt root (Some name) |> expectOk
    root, opened.Snapshot.ProjectFilePath

let tests =
    testList
        "Fenix IDE process runner"
        [ testCase "build and run arguments are explicit and shell free"
          <| fun () ->
              let projectFile = Path.Combine("/tmp", "App.fsproj")
              let build = ProcessRunner.arguments BuildOperation projectFile
              let run = ProcessRunner.arguments RunOperation projectFile

              Expect.equal build [ "build"; projectFile; "--nologo" ] "Build arguments target the project directly"
              Expect.equal run [ "run"; "--project"; projectFile ] "Run arguments pass the project explicitly"

              let request = ProcessRunner.request BuildOperation projectFile
              Expect.equal request.FileName "dotnet" "The runner starts dotnet"
              Expect.equal request.WorkingDirectory "/tmp" "The runner works in the project directory"

          testCase "line splitting handles CRLF and partial chunks"
          <| fun () ->
              let first, afterFirst = LineSplitter.feed "one\r" LineSplitter.empty
              Expect.equal first [] "An incomplete line is buffered"

              let second, afterSecond = LineSplitter.feed "two\r\nthree" afterFirst
              Expect.equal second [ "one\rtwo" ] "CRLF is normalized even when split across chunks"
              Expect.equal afterSecond.Pending "three" "The partial tail stays buffered"

              let third, afterThird = LineSplitter.feed "\nfour" afterSecond
              Expect.equal third [ "three" ] "The pending line completes on the next chunk"
              Expect.equal (LineSplitter.flush afterThird) [ "four" ] "A final line without newline is flushed"

          testCase "resolve project accepts a directory or an fsproj and rejects empty paths"
          <| fun () ->
              let root, projectFile = createProject "ResolveApp"

              try
                  Expect.equal (ProcessRunner.resolveProject root) (Ok projectFile) "A directory resolves its fsproj"
                  Expect.equal (ProcessRunner.resolveProject projectFile) (Ok projectFile) "An fsproj resolves itself"
                  Expect.isError (ProcessRunner.resolveProject "") "Empty paths are rejected"

                  Expect.isError
                      (ProcessRunner.resolveProject (Path.Combine(root, "missing.fsproj")))
                      "Missing files are rejected"
              finally
                  Directory.Delete(root, true)

          testCase "runner reports start failures as errors with stderr output"
          <| fun () ->
              let request =
                  { FileName = "fenix-missing-dotnet-host"
                    Arguments = []
                    WorkingDirectory = Directory.GetCurrentDirectory()
                    MaxRetainedLines = 10
                    Environment = Map.empty }

              let result = ProcessRunner.run ignore CancellationToken.None request

              Expect.isSome result.Error "A missing executable is an error"
              Expect.equal result.ExitCode -1 "Start failures use a negative exit code"

              Expect.isTrue
                  (result.Output |> List.exists (fun line -> line.Stream = StandardError))
                  "The failure is captured as stderr"

          testCase "headless build and run of a created project capture output and exit codes"
          <| fun () ->
              skipWithoutSdk ()
              let root, projectFile = createProject "RunnerApp"

              try
                  let streamed = ResizeArray<ProcessOutputLine>()

                  let build =
                      ProcessRunner.run
                          streamed.Add
                          CancellationToken.None
                          (ProcessRunner.request BuildOperation projectFile)

                  let buildText = outputText build

                  Expect.isNone build.Error ("Build failed to start:\n" + buildText)
                  Expect.equal build.ExitCode 0 ("Build failed:\n" + buildText)
                  Expect.isTrue (not build.Output.IsEmpty) "Build output is captured"
                  Expect.isTrue (streamed.Count > 0) "Build output is streamed incrementally"

                  let run =
                      ProcessRunner.run ignore CancellationToken.None (ProcessRunner.request RunOperation projectFile)

                  let runText = outputText run

                  Expect.isNone run.Error ("Run failed to start:\n" + runText)
                  Expect.equal run.ExitCode 0 ("Run failed:\n" + runText)
                  Expect.isTrue (runText.Contains "Hello from Fenix") "Program output is captured"

                  Expect.isTrue
                      (run.Output
                       |> List.forall (fun line -> line.Stream = StandardOutput || line.Stream = StandardError))
                      "Every retained line is marked with its stream"
              finally
                  Directory.Delete(root, true)

          testCase "cancellation kills a long running process tree and reports the stopped state"
          <| fun () ->
              skipWithoutSdk ()
              let root, projectFile = createProject "LongRunner"

              try
                  File.WriteAllText(
                      Path.Combine(root, "Program.fs"),
                      String.concat
                          Environment.NewLine
                          [ "module Program"
                            ""
                            "open System.Threading"
                            ""
                            "[<EntryPoint>]"
                            "let main _ ="
                            "    printfn \"runner-started\""
                            "    eprintfn \"runner-stderr\""
                            "    Thread.Sleep 30000"
                            "    0"
                            "" ]
                  )

                  use started = new ManualResetEventSlim(false)
                  use cancellation = new CancellationTokenSource()
                  let lines = ConcurrentQueue<ProcessOutputLine>()
                  let request = ProcessRunner.request RunOperation projectFile

                  let runTask =
                      Task.Run(
                          Func<ProcessResult>(fun () ->
                              ProcessRunner.run
                                  (fun line ->
                                      lines.Enqueue line

                                      if line.Text.Contains "runner-started" then
                                          started.Set())
                                  cancellation.Token
                                  request)
                      )

                  try
                      if not (started.Wait 120000) then
                          cancellation.Cancel()
                          failtest "The long running process never reported its startup line."
                  with _ ->
                      cancellation.Cancel()
                      reraise ()

                  cancellation.Cancel()

                  if not (runTask.Wait 30000) then
                      failtest "The process did not stop after cancellation."

                  let result = runTask.Result

                  Expect.isTrue result.Cancelled "Cancellation is reported"
                  Expect.isNone result.Error "Cancellation is not a start failure"
                  Expect.isTrue (lines |> Seq.exists (fun line -> line.Stream = StandardError)) "Both streams are read"

                  Expect.isTrue
                      (result.Output |> List.exists (fun line -> line.Text.Contains "runner-started"))
                      "Output is retained"
              finally
                  Directory.Delete(root, true) ]
