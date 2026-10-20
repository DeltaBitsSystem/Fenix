module Fenix.Ai.Tests.AgentAdapterTests

open System
open System.IO
open System.Threading
open Expecto
open Fenix.Ai

let private isWindows = OperatingSystem.IsWindows()

let private makeExecutable (path: string) =
    if not isWindows then
        File.SetUnixFileMode(
            path,
            UnixFileMode.UserRead
            ||| UnixFileMode.UserWrite
            ||| UnixFileMode.UserExecute
            ||| UnixFileMode.GroupRead
            ||| UnixFileMode.GroupExecute
            ||| UnixFileMode.OtherRead
            ||| UnixFileMode.OtherExecute
        )

let private writeScript directory name body =
    let path = Path.Combine(directory, name)
    File.WriteAllText(path, "#!/usr/bin/env bash\nset -eu\n" + body + "\n")
    makeExecutable path
    path

let private withTempDirectory (action: string -> unit) =
    let path =
        Path.Combine(Path.GetTempPath(), "fenix-agent-" + Guid.NewGuid().ToString("N"))

    Directory.CreateDirectory path |> ignore

    try
        action path
    finally
        try
            Directory.Delete(path, true)
        with _ ->
            ()

let private withBash action =
    if not isWindows then
        action ()

let private environmentWithPath path = Map.ofList [ "PATH", path ]

let private installationFor directory (adapter: AgentAdapter) =
    { Adapter = adapter
      ExecutablePath = Path.Combine(directory, adapter.Executable) }

let private runAgent token installation workspace prompt timeout onOutput =
    let options =
        { AgentRunOptions.create workspace prompt with
            Timeout = timeout
            OnOutput = onOutput }

    AgentRunner.run installation options token
    |> fun work -> work.WaitAsync(TimeSpan.FromSeconds 20.0).GetAwaiter().GetResult()

let private textOf result =
    result.Output |> List.map AgentOutput.text

let tests =
    testList
        "Agent adapters"
        [ test "registry declares the supported external coding agents" {
              Expect.equal
                  (AgentAdapters.all |> List.map (fun adapter -> adapter.Id))
                  [ "codex"; "opencode"; "claude"; "gemini" ]
                  "all four subscription-backed tools should be registered"

              Expect.equal
                  (AgentAdapters.all |> List.map (fun adapter -> adapter.Executable))
                  [ "codex"; "opencode"; "claude"; "gemini" ]
                  "each adapter should declare its probe executable"

              Expect.equal
                  (AgentAdapters.all |> List.map (fun adapter -> adapter.DisplayName))
                  [ "Codex CLI"; "opencode"; "Claude Code"; "Gemini CLI" ]
                  "display names should be stable for the Studio panel"

              for adapter in AgentAdapters.all do
                  Expect.equal adapter.Credentials ExternalTool "the external tool should own its login"
                  Expect.isTrue (Set.contains StreamsOutput adapter.Capabilities) "output should stream"
                  Expect.isTrue (Set.contains EditsWorkspace adapter.Capabilities) "the agent should edit the workspace"
          }

          test "command construction is pure and adapter specific" {
              let task =
                  { AgentTask.create "/workspace" "fix the failing test" with
                      Model = Some "test-model" }

              let codex = AgentAdapters.codex.Arguments task
              Expect.equal codex.[0] "exec" "Codex CLI should run its non-interactive exec command"
              Expect.isTrue (List.contains "workspace-write" codex) "Codex should be allowed to edit the workspace"
              Expect.isTrue (List.contains "--skip-git-repo-check" codex) "Codex should run outside a git checkout"
              Expect.equal (List.last codex) "fix the failing test" "the prompt should be the final argument"

              Expect.equal
                  codex.[(List.findIndex ((=) "--model") codex) + 1]
                  "test-model"
                  "the model should follow its flag"

              let opencode = AgentAdapters.opencode.Arguments task
              Expect.equal opencode.[0] "run" "opencode should use its run subcommand"
              Expect.equal (List.last opencode) "fix the failing test" "the prompt should be passed to opencode"

              let claude = AgentAdapters.claudeCode.Arguments task
              Expect.equal claude.[0] "-p" "Claude Code should use print mode"
              Expect.equal claude.[1] "fix the failing test" "the prompt should follow print mode"
              Expect.isTrue (List.contains "acceptEdits" claude) "Claude Code should accept workspace edits"

              let gemini = AgentAdapters.gemini.Arguments task
              Expect.equal gemini.[0] "-p" "Gemini CLI should use its prompt flag"
              Expect.isTrue (List.contains "--yolo" gemini) "Gemini CLI should run unattended"

              Expect.equal
                  (AgentAdapter.command AgentAdapters.codex task |> List.head)
                  "codex"
                  "the command should start with the executable"
          }

          test "model selection is omitted when no model is requested" {
              let task = AgentTask.create "/workspace" "summarize the workspace"

              for adapter in AgentAdapters.all do
                  Expect.isFalse
                      (adapter.Arguments task |> List.contains "--model")
                      (sprintf "%s should not send a model flag by default" adapter.Id)
          }

          test "unknown adapters are rejected with the known ids" {
              match AgentAdapters.find "missing" with
              | Error message ->
                  Expect.stringContains message "missing" "the unknown id should be reported"
                  Expect.stringContains message "codex" "the error should list known adapters"
              | Ok _ -> failtest "an unknown adapter must not resolve"
          }

          test "registry detects fake tools on PATH" {
              withBash (fun () ->
                  withTempDirectory (fun tools ->
                      for adapter in AgentAdapters.all do
                          writeScript tools adapter.Executable "exit 0" |> ignore

                      let detected = AgentAdapters.detectIn (environmentWithPath tools)

                      Expect.equal
                          (detected |> List.map (fun candidate -> candidate.Adapter.Id))
                          [ "codex"; "opencode"; "claude"; "gemini" ]
                          "every fake executable should be detected"

                      for candidate in detected do
                          Expect.equal
                              candidate.ExecutablePath
                              (Path.Combine(tools, candidate.Adapter.Executable))
                              "the resolved executable path should be used"))
          }

          test "registry ignores missing and non-executable tools" {
              withBash (fun () ->
                  withTempDirectory (fun tools ->
                      let empty = AgentAdapters.detectIn (environmentWithPath tools)
                      Expect.isEmpty empty "an empty directory should detect nothing"

                      for adapter in AgentAdapters.all do
                          File.WriteAllText(Path.Combine(tools, adapter.Executable), "exit 0")

                      let notExecutable = AgentAdapters.detectIn (environmentWithPath tools)
                      Expect.isEmpty notExecutable "files without the executable bit should be ignored"))
          }

          test "successful run streams output and captures the file edit" {
              withBash (fun () ->
                  withTempDirectory (fun tools ->
                      withTempDirectory (fun workspace ->
                          writeScript
                              tools
                              "codex"
                              """
printf 'starting\n'
while [ ! -f release ]; do sleep 0.02; done
rm -f release
printf 'working\n'
printf 'agent result\n' > agent-result.txt
printf 'finished\n'
"""
                          |> ignore

                          let installation =
                              AgentAdapters.detectIn (environmentWithPath tools)
                              |> List.find (fun candidate -> candidate.Adapter.Id = "codex")

                          let activation = Path.Combine(workspace, "release")

                          let onOutput output =
                              match output with
                              | StandardOutput "starting" -> File.WriteAllText(activation, "")
                              | _ -> ()

                          let result =
                              runAgent
                                  CancellationToken.None
                                  installation
                                  workspace
                                  "edit the workspace"
                                  (Some(TimeSpan.FromSeconds 5.0))
                                  onOutput

                          Expect.equal result.Status (Exited 0) "the fake agent should exit cleanly"

                          Expect.equal
                              (textOf result)
                              [ "starting"; "working"; "finished" ]
                              "lines should stream in order"

                          Expect.equal result.Changes.Length 1 "only the agent edit should be reported"
                          let change = result.Changes |> List.exactlyOne
                          Expect.equal change.Path "agent-result.txt" "the created file should be captured"
                          Expect.equal change.Kind Added "a new file should be an addition"

                          Expect.stringContains
                              change.Diff
                              "+agent result"
                              "the change should carry a reviewable diff"

                          Expect.isEmpty result.GitStatus "a non-repository workspace should have no git status")))
          }

          test "nonzero exit codes and stderr are preserved" {
              withBash (fun () ->
                  withTempDirectory (fun tools ->
                      withTempDirectory (fun workspace ->
                          writeScript
                              tools
                              "codex"
                              """
printf 'trying\n'
printf 'fatal: no credentials in the test\n' >&2
exit 3
"""
                          |> ignore

                          let result =
                              runAgent
                                  CancellationToken.None
                                  (installationFor tools AgentAdapters.codex)
                                  workspace
                                  "fail"
                                  (Some(TimeSpan.FromSeconds 5.0))
                                  ignore

                          Expect.equal result.Status (Exited 3) "the exit code should be preserved"

                          Expect.isTrue
                              (List.contains (StandardOutput "trying") result.Output)
                              "stdout should be captured"

                          Expect.isTrue
                              (List.contains (StandardError "fatal: no credentials in the test") result.Output)
                              "stderr should be captured"

                          Expect.isEmpty result.Changes "a failed run without edits should report no changes")))
          }

          test "cancellation kills the agent and reports cancellation" {
              withBash (fun () ->
                  withTempDirectory (fun tools ->
                      withTempDirectory (fun workspace ->
                          writeScript
                              tools
                              "codex"
                              """
printf 'waiting\n'
sleep 10
printf 'should not appear\n'
"""
                          |> ignore

                          use cancellation = new CancellationTokenSource()

                          let onOutput output =
                              match output with
                              | StandardOutput "waiting" -> cancellation.Cancel()
                              | _ -> ()

                          let result =
                              runAgent
                                  cancellation.Token
                                  (installationFor tools AgentAdapters.codex)
                                  workspace
                                  "wait forever"
                                  (Some(TimeSpan.FromSeconds 10.0))
                                  onOutput

                          Expect.equal result.Status Cancelled "cancellation should be distinguished from failure"

                          Expect.isFalse
                              (result.Output
                               |> List.exists (fun line -> AgentOutput.text line = "should not appear"))
                              "output after cancellation should not arrive"

                          Expect.isTrue
                              (result.Duration < TimeSpan.FromSeconds 8.0)
                              "the process should be killed promptly")))
          }

          test "timeout kills the agent and reports a timeout" {
              withBash (fun () ->
                  withTempDirectory (fun tools ->
                      withTempDirectory (fun workspace ->
                          writeScript
                              tools
                              "codex"
                              """
printf 'slow\n'
sleep 10
printf 'too late\n'
"""
                          |> ignore

                          let result =
                              runAgent
                                  CancellationToken.None
                                  (installationFor tools AgentAdapters.codex)
                                  workspace
                                  "wait forever"
                                  (Some(TimeSpan.FromMilliseconds 300.0))
                                  ignore

                          Expect.equal result.Status TimedOut "a timeout should be reported separately"

                          Expect.isTrue
                              (result.Duration < TimeSpan.FromSeconds 5.0)
                              "the process tree should be killed promptly"

                          Expect.isFalse
                              (result.Output |> List.exists (fun line -> AgentOutput.text line = "too late"))
                              "output after the timeout should not arrive")))
          }

          test "change capture reports added, modified and deleted files without git" {
              withBash (fun () ->
                  withTempDirectory (fun tools ->
                      withTempDirectory (fun workspace ->
                          File.WriteAllText(Path.Combine(workspace, "existing.txt"), "old content\n")
                          File.WriteAllText(Path.Combine(workspace, "doomed.txt"), "doomed\n")

                          writeScript
                              tools
                              "codex"
                              """
printf 'new content\n' > existing.txt
rm -f doomed.txt
printf 'created\n' > created.txt
mkdir -p bin
printf 'generated\n' > bin/generated.fs
"""
                          |> ignore

                          let result =
                              runAgent
                                  CancellationToken.None
                                  (installationFor tools AgentAdapters.codex)
                                  workspace
                                  "change files"
                                  (Some(TimeSpan.FromSeconds 5.0))
                                  ignore

                          Expect.equal result.Status (Exited 0) "the fake agent should succeed"

                          Expect.isFalse
                              (GitWorkspace.isRepository workspace)
                              "the test workspace should not be a repository"

                          let byPath =
                              result.Changes |> List.map (fun change -> change.Path, change) |> Map.ofList

                          Expect.equal byPath.Count 3 "bin output and other files should be excluded"
                          Expect.equal byPath.["created.txt"].Kind Added "a new file should be added"

                          Expect.stringContains
                              byPath.["created.txt"].Diff
                              "+created"
                              "added content should be diffed"

                          Expect.equal byPath.["existing.txt"].Kind Modified "an overwritten file should be modified"

                          Expect.stringContains
                              byPath.["existing.txt"].Diff
                              "-old content"
                              "removed content should be visible"

                          Expect.stringContains
                              byPath.["existing.txt"].Diff
                              "+new content"
                              "added content should be visible"

                          Expect.equal byPath.["doomed.txt"].Kind Deleted "a removed file should be deleted"

                          Expect.stringContains
                              byPath.["doomed.txt"].Diff
                              "-doomed"
                              "deleted content should be diffed")))
          }

          test "git porcelain output is parsed into status entries" {
              let entries =
                  GitWorkspace.parsePorcelain
                      " M src/Fenix.Ai/AgentAdapters.fs\n?? notes/task.md\nR  old.fs -> new.fs\n"

              Expect.equal entries.Length 3 "each status line should produce an entry"
              Expect.equal entries.[0].IndexStatus ' ' "the index status should be preserved"
              Expect.equal entries.[0].WorkTreeStatus 'M' "the worktree status should be preserved"
              Expect.equal entries.[0].Path "src/Fenix.Ai/AgentAdapters.fs" "the path should be preserved"
              Expect.equal entries.[1].Path "notes/task.md" "untracked files should be parsed"
              Expect.equal entries.[2].OriginalPath (Some "old.fs") "renames should expose the original path"
              Expect.equal entries.[2].Path "new.fs" "renames should expose the new path"
          } ]
