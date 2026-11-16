module Fenix.IDE.Tests.CounterHarnessTests

open System
open System.IO
open System.Text.Json
open System.Threading
open System.Threading.Tasks
open Expecto
open Fenix.Ai
open Fenix.IDE

type private CounterProvider(rounds: (string * string) list list) =
    let mutable index = 0

    interface IAiProvider with
        member _.Info =
            { Id = "counter-harness"
              DisplayName = "Counter harness"
              BaseUrl = None
              SupportsStreaming = true
              SupportsTools = true }

        member _.StreamChat(_, emit, cancellationToken) =
            task {
                cancellationToken.ThrowIfCancellationRequested()
                let calls = if index < rounds.Length then rounds.[index] else []
                index <- index + 1

                for name, arguments in calls do
                    emit (
                        ToolCallCompleted
                            { Id = Guid.NewGuid().ToString("N")
                              Name = name
                              Arguments = arguments }
                    )

                emit (MessageCompleted(if calls.IsEmpty then Stop else ToolCalls))
            }

let private temporaryRoot prefix =
    let basePath =
        if Directory.Exists "/tmp/opencode" then
            "/tmp/opencode"
        else
            Path.GetTempPath()

    let path = Path.Combine(basePath, prefix + Guid.NewGuid().ToString("N"))
    Directory.CreateDirectory path |> ignore
    path

let private toolArguments (value: obj) = JsonSerializer.Serialize value

[<Tests>]
let tests =
    testList
        "Fenix counter harness"
        [ testCase "the agent can create and build a counter app end to end"
          <| fun () ->
              let root = temporaryRoot "fenix-counter-harness-"
              let repository = Path.GetFullPath(Path.Combine(__SOURCE_DIRECTORY__, "../.."))

              try
                  let projectFile = Path.Combine(root, "Counter.fsproj")

                  File.WriteAllText(
                      projectFile,
                      sprintf
                          "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net10.0</TargetFramework><EnableDefaultCompileItems>false</EnableDefaultCompileItems></PropertyGroup><ItemGroup><Compile Include=\"Counter.fs\" /></ItemGroup><ItemGroup><ProjectReference Include=\"%s/src/Fenix.Dsl/Fenix.Dsl.fsproj\" /></ItemGroup></Project>"
                          (repository.Replace('\\', '/'))
                  )

                  let counterSource =
                      String.concat
                          "\n"
                          [ "module Counter"
                            ""
                            "open Fenix.Dsl"
                            "open Fenix.Dsl.Leaves"
                            "open Fenix.Dsl.Props"
                            ""
                            "type Model = { Count: int }"
                            "type Msg = Increment | Decrement"
                            ""
                            "let update msg model ="
                            "    match msg with"
                            "    | Increment -> { model with Count = model.Count + 1 }"
                            "    | Decrement -> { model with Count = model.Count - 1 }"
                            ""
                            "let view model dispatch ="
                            "    vstack"
                            "        [ gap 8f; padding 16f ]"
                            "        [ text (string model.Count) [ textStyle (toTextStyle Theme.Default.Text.Primary) ]"
                            "          hstack"
                            "              [ gap 4f ]"
                            "              [ button \"-\" [ onClick (fun () -> dispatch Decrement) ]"
                            "                button \"+\" [ onClick (fun () -> dispatch Increment) ] ] ]" ]

                  let script =
                      [ [ "create_file",
                          toolArguments
                              {| path = "Counter.fs"
                                 content = counterSource
                                 reason = "Create the counter model, update and view" |} ]
                        [ "build", "{}" ]
                        [] ]

                  let task: StudioTask =
                      { Id = Guid.NewGuid()
                        Title = "Create a counter"
                        Objective = "Create a small Fenix counter app with model, update and view."
                        Acceptance = "The project builds and contains increment/decrement behavior."
                        Model = "deepseek-chat"
                        Mode = LiveTask
                        Status = TaskStatus.Running
                        Workspace = root
                        RepositoryRoot = root
                        ProjectRelative = "Counter.fsproj"
                        TaskRoot = root
                        Branch = ""
                        BaseRef = ""
                        Candidate =
                          { Project = projectFile
                            Arguments = []
                            Running = false
                            LastExitCode = None
                            Evidence = [] }
                        CreatedAt = DateTimeOffset.Now
                        UpdatedAt = DateTimeOffset.Now
                        Transcript = ""
                        Activity = []
                        Messages = []
                        Patches = []
                        Validations = []
                        Evidence = []
                        Rounds = 0
                        InputTokens = 0
                        OutputTokens = 0
                        DurationMs = 0L
                        Error = None }

                  let result =
                      TaskRunner.run
                          task
                          (CounterProvider script)
                          projectFile
                          ""
                          TaskLimits.defaults
                          ignore
                          CancellationToken.None
                      |> fun work -> work.GetAwaiter().GetResult()

                  match result with
                  | Result.Error error -> failtest error
                  | Ok run ->
                      Expect.isTrue run.Completed "The counter task completes"

                      Expect.isTrue
                          (run.Validations
                           |> List.exists (fun validation -> validation.Kind = "build" && validation.Success))
                          "The generated counter app builds"

                      let source = File.ReadAllText(Path.Combine(root, "Counter.fs"))
                      Expect.stringContains source "type Msg = Increment | Decrement" "The counter behavior exists"
                      Expect.stringContains source "button" "The counter has a UI"
              finally
                  try
                      Directory.Delete(root, true)
                  with _ ->
                      () ]
