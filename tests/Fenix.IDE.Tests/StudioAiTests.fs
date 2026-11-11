module Fenix.IDE.Tests.StudioAiTests

open System
open System.Collections.Generic
open System.IO
open System.Text.Json
open System.Threading
open System.Threading.Tasks
open Expecto
open Fenix.Ai
open Fenix.IDE

type private ScriptProvider(script: StreamEvent list list) =
    let requests = ResizeArray<ChatRequest>()
    member _.Requests = List.ofSeq requests

    interface IAiProvider with
        member _.Info =
            { Id = "fake"
              DisplayName = "Fake"
              BaseUrl = None
              SupportsStreaming = true
              SupportsTools = true }

        member _.StreamChat(request, emit, token) =
            token.ThrowIfCancellationRequested()
            let index = requests.Count
            requests.Add request

            let events =
                script |> List.tryItem index |> Option.defaultValue [ MessageCompleted Stop ]

            events |> List.iter emit
            Task.FromResult()

let private fixture action =
    let root =
        Path.Combine(Path.GetTempPath(), "fenix-ai-" + Guid.NewGuid().ToString("N"))

    Directory.CreateDirectory root |> ignore

    try
        action root
    finally
        Directory.Delete(root, true)

let private tool name args =
    [ ToolCallCompleted
          { Id = Guid.NewGuid().ToString("N")
            Name = name
            Arguments = args }
      MessageCompleted ToolCalls ]

let private finished =
    [ TextDelta "Propuesta pendiente de revisión."; MessageCompleted Stop ]

let private run root (provider: ScriptProvider) =
    let events = ResizeArray<StudioAiEvent>()

    let result =
        StudioAi.run provider root "test-model" [] "Mejorá Main.fs" events.Add CancellationToken.None
        |> fun work -> work.GetAwaiter().GetResult()

    result, List.ofSeq events

let private proposals events =
    events
    |> List.choose (function
        | AssistantProposal proposal -> Some proposal
        | _ -> None)

let tests =
    testList
        "Studio AI"
        [ test "the IDE stores keys outside the project and can remove them" {
              fixture (fun workspace ->
                  let keyDirectory =
                      Path.Combine(workspace, "..", "keys-" + Guid.NewGuid().ToString("N"))
                      |> Path.GetFullPath

                  Directory.CreateDirectory keyDirectory |> ignore

                  try
                      let store =
                          TokenStore.create
                              { TokenStore.Options.defaults with
                                  Directory = Some keyDirectory
                                  AllowKeyring = false
                                  AllowFileFallback = true }

                      Expect.isOk (StudioAi.setKey store "sk-test-1234567890") "Valid key saved"

                      Expect.equal
                          (StudioAi.keyStatusFrom store None)
                          (Ok(Some Fenix.Ai.KeySource.Keyring))
                          "Key can be checked"

                      Expect.isError (StudioAi.setKey store "short") "Invalid key rejected"

                      Expect.isEmpty
                          (Directory.GetFiles(workspace, "*", SearchOption.AllDirectories))
                          "No credential under the project"

                      Expect.isOk (StudioAi.deleteKey store) "Key removed"

                      Expect.equal (StudioAi.keyStatusFrom store None) (Ok None) "Removal verified"
                  finally
                      Directory.Delete(keyDirectory, true))
          }
          test "a doubled key paste is rejected with an actionable message" {
              let single = "sk-" + String.replicate 32 "a"
              let doubled = single + single
              Expect.isGreaterThan doubled.Length 60 "Fixture resembles a double paste"

              fixture (fun workspace ->
                  let store =
                      TokenStore.create
                          { TokenStore.Options.defaults with
                              Directory = Some(Path.Combine(workspace, "keys"))
                              AllowKeyring = false
                              AllowFileFallback = true }

                  match StudioAi.setKey store doubled with
                  | Error message ->
                      Expect.stringContains message "más de una clave" "The error tells the user what happened"
                  | Ok() -> failtest "A doubled key must not be stored"

                  match store.Save("provider:deepseek", doubled) with
                  | Error error -> failtestf "Could not seed a legacy value: %s" error
                  | Ok() -> ()

                  Expect.equal
                      (StudioAi.keyStatusFrom store None)
                      (Ok(Some Fenix.Ai.KeySource.Keyring))
                      "A legacy double paste of the same key is repaired on read"

                  Expect.equal
                      (StudioAi.readKeyFrom store None |> Result.map snd)
                      (Ok single)
                      "The duplicate half is discarded")
          }
          test "key sanitization strips quotes, Bearer and surrounding whitespace" {
              Expect.equal (StudioAi.sanitizeKey "  \"sk-abc123\"  ") "sk-abc123" "Quotes and spaces"
              Expect.equal (StudioAi.sanitizeKey "Bearer sk-abc123") "sk-abc123" "Bearer prefix"
              Expect.equal (StudioAi.sanitizeKey "'sk-abc123'\r\n") "sk-abc123" "CRLF"

              fixture (fun workspace ->
                  let store =
                      TokenStore.create
                          { TokenStore.Options.defaults with
                              Directory = Some(Path.Combine(workspace, "keys"))
                              AllowKeyring = false
                              AllowFileFallback = true }

                  Expect.isOk (StudioAi.setKey store " \"sk-test-1234567890\" ") "Quoted key accepted"

                  Expect.equal
                      (StudioAi.readKeyFrom store None |> Result.map snd)
                      (Ok "sk-test-1234567890")
                      "Stored canonical key")
          }
          test "the keyring takes precedence over the environment key" {
              fixture (fun workspace ->
                  let store =
                      TokenStore.create
                          { TokenStore.Options.defaults with
                              Directory = Some(Path.Combine(workspace, "keys"))
                              AllowKeyring = false
                              AllowFileFallback = true }

                  Expect.isOk (StudioAi.setKey store "sk-keyring-123456") "Keyring key"

                  Expect.equal
                      (StudioAi.readKeyFrom store (Some "Bearer sk-environment-123456"))
                      (Ok(Fenix.Ai.KeySource.Keyring, "sk-keyring-123456"))
                      "Explicit Studio key wins"

                  Expect.isOk (StudioAi.deleteKey store) "Remove keyring key"

                  Expect.equal
                      (StudioAi.readKeyFrom store (Some "\"sk-environment-123456\""))
                      (Ok(Fenix.Ai.KeySource.Environment, "sk-environment-123456"))
                      "Environment fallback is sanitized")
          }
          test "small edits are staged into one reviewable proposal for a large file" {
              fixture (fun root ->
                  let source =
                      "module Main\n"
                      + String.replicate 1000 "let unchanged = 0\n"
                      + "let first = 1\nlet second = 2\n"

                  File.WriteAllText(Path.Combine(root, "Main.fs"), source)

                  let edit oldText newText =
                      tool
                          "propose_edit"
                          (JsonSerializer.Serialize
                              {| path = "Main.fs"
                                 old_text = oldText
                                 new_text = newText
                                 reason = "Cambio pequeño" |})

                  let provider =
                      ScriptProvider
                          [ tool "read_file" """{"path":"Main.fs"}"""
                            edit "let first = 1" "let first = 3"
                            edit "let second = 2" "let second = 4"
                            finished ]

                  let result, events = run root provider
                  Expect.isOk result "Multiple small edits should fit the bounded loop"
                  let changes = proposals events
                  Expect.hasLength changes 2 "Incremental proposals update the same candidate"
                  Expect.equal changes[0].Id changes[1].Id "One file candidate, not conflicting separate edits"
                  let final = List.last changes
                  Expect.equal final.Original (Some source) "Preserve the disk baseline"
                  Expect.stringContains final.Content "let first = 3" "First edit retained"
                  Expect.stringContains final.Content "let second = 4" "Second edit retained"
                  Expect.equal (File.ReadAllText(Path.Combine(root, "Main.fs"))) source "Staging never writes"

                  Expect.isTrue
                      (provider.Requests |> List.sumBy (fun request -> request.MaxTokens.Value)
                       <= 100_000)
                      "Hard per-task output reservation")
          }
          test "read and propose produces a diff without writing; apply and undo are explicit" {
              fixture (fun root ->
                  let path = Path.Combine(root, "Main.fs")
                  File.WriteAllText(path, "module Main\nlet value = 1\n")

                  let args =
                      JsonSerializer.Serialize
                          {| path = "Main.fs"
                             content = "module Main\nlet value = 2\n"
                             reason = "Actualizar valor" |}

                  let provider =
                      ScriptProvider
                          [ tool "read_file" """{"path":"Main.fs"}"""
                            tool "propose_file" args
                            finished ]

                  let result, events = run root provider
                  Expect.isOk result "The bounded tool loop should finish"
                  let proposal = proposals events |> List.exactlyOne
                  Expect.stringContains (File.ReadAllText path) "value = 1" "Generating a proposal must never write"

                  Expect.isTrue
                      (StudioAi.diff proposal |> List.contains "+let value = 2")
                      "The review must expose the added line"

                  Expect.isOk (StudioAi.apply root false proposal) "Explicit apply"
                  Expect.stringContains (File.ReadAllText path) "value = 2" "Applied contents"
                  Expect.isOk (StudioAi.apply root true proposal) "Explicit undo"
                  Expect.stringContains (File.ReadAllText path) "value = 1" "Restored contents")
          }
          test "apply and undo reject files changed by the human" {
              fixture (fun root ->
                  let path = Path.Combine(root, "Main.fs")

                  let proposal =
                      { Id = Guid.NewGuid()
                        Path = "Main.fs"
                        Original = Some "old"
                        Content = "new"
                        Reason = "test"
                        Applied = false }

                  File.WriteAllText(path, "human change")
                  Expect.isError (StudioAi.apply root false proposal) "Stale base rejected"
                  Expect.isError (StudioAi.apply root true proposal) "Unsafe undo rejected"
                  Expect.equal (File.ReadAllText path) "human change" "Human content preserved")
          }
          test "existing files must be read before proposing" {
              fixture (fun root ->
                  File.WriteAllText(Path.Combine(root, "Main.fs"), "original")

                  let args =
                      JsonSerializer.Serialize
                          {| path = "Main.fs"
                             content = "replacement"
                             reason = "test" |}

                  let provider = ScriptProvider [ tool "propose_file" args; finished ]
                  let result, events = run root provider
                  Expect.isOk result "The model can recover from a rejected tool call"
                  Expect.isEmpty (proposals events) "No unread-file proposals"

                  let toolResults =
                      provider.Requests[1].Messages |> List.collect ChatMessage.toolResults

                  Expect.isTrue toolResults.Head.IsError "Read-before-write is enforced")
          }
          test "new files refuse to overwrite a file created after the proposal" {
              fixture (fun root ->
                  let proposal =
                      { Id = Guid.NewGuid()
                        Path = "New.fs"
                        Original = None
                        Content = "module New"
                        Reason = "test"
                        Applied = false }

                  File.WriteAllText(Path.Combine(root, "New.fs"), "human")
                  Expect.isError (StudioAi.apply root false proposal) "Creation race must not overwrite"
                  Expect.equal (File.ReadAllText(Path.Combine(root, "New.fs"))) "human" "Preserved")
          }
          test "paths outside the workspace, credentials and generated sources are excluded" {
              fixture (fun root ->
                  for path in
                      [ "../escape.fs"
                        "/escape.fs"
                        ".env.fs"
                        ".git/config.fs"
                        "bin/Leak.fs"
                        "Main.Generated.fs" ] do
                      let args = JsonSerializer.Serialize {| path = path |}
                      let provider = ScriptProvider [ tool "read_file" args; finished ]
                      let result, _ = run root provider
                      Expect.isOk result "Rejected tools do not crash the session"

                      let toolResults =
                          provider.Requests[1].Messages |> List.collect ChatMessage.toolResults

                      Expect.isTrue toolResults.Head.IsError ("Excluded: " + path))
          }
          test "source files with apparent API keys are not sent" {
              fixture (fun root ->
                  let secret = "sk-" + String.replicate 30 "x"
                  File.WriteAllText(Path.Combine(root, "Main.fs"), secret)

                  let provider =
                      ScriptProvider [ tool "read_file" """{"path":"Main.fs"}"""; finished ]

                  run root provider |> ignore
                  let results = provider.Requests[1].Messages |> List.collect ChatMessage.toolResults
                  Expect.isTrue results.Head.IsError "Potential credential refused"
                  Expect.isFalse (results.Head.Content.Contains secret) "Secret does not appear in tool result")
          }
          test "symlinks cannot escape the workspace" {
              if OperatingSystem.IsWindows() then
                  Tests.skiptest "Symlink privileges depend on the Windows environment."

              fixture (fun outer ->
                  let root = Path.Combine(outer, "workspace")
                  Directory.CreateDirectory root |> ignore
                  let target = Path.Combine(outer, "Private.fs")
                  File.WriteAllText(target, "private content")
                  File.CreateSymbolicLink(Path.Combine(root, "Link.fs"), target) |> ignore

                  let provider =
                      ScriptProvider [ tool "read_file" """{"path":"Link.fs"}"""; finished ]

                  run root provider |> ignore
                  let results = provider.Requests[1].Messages |> List.collect ChatMessage.toolResults
                  Expect.isTrue results.Head.IsError "Escaping symlink refused"
                  Expect.isFalse (results.Head.Content.Contains "private content") "No outside context")
          }
          test "unknown command tools are refused and the loop is bounded" {
              fixture (fun root ->
                  let provider =
                      ScriptProvider(List.replicate 10 (tool "run_command" """{"command":"touch unsafe"}"""))

                  let result, _ = run root provider
                  Expect.isOk result "The loop remains bounded and returns state"
                  Expect.hasLength provider.Requests 11 "Requests follow the scripted rounds"
                  Expect.isFalse (File.Exists(Path.Combine(root, "unsafe"))) "No shell execution")
          }
          test "truncated tool calls never create proposals" {
              fixture (fun root ->
                  let args =
                      JsonSerializer.Serialize
                          {| path = "New.fs"
                             content = "module New"
                             reason = "test" |}

                  let provider =
                      ScriptProvider
                          [ [ ToolCallCompleted
                                  { Id = "cut"
                                    Name = "propose_file"
                                    Arguments = args }
                              MessageCompleted Length ] ]

                  let result, events = run root provider
                  Expect.isError result "Truncation is visible"
                  Expect.isEmpty (proposals events) "Do not offer truncated output")
          }
          test "stale stream events after cancellation are ignored" {
              let state, _ = Ide.init ()

              let running =
                  { state with
                      Assistant =
                          { StudioAi.initial with
                              RunId = 3
                              Busy = true } }

              let stopped, _ = Ide.update CancelAssistant running
              let late, _ = Ide.update (AssistantEventReceived(3, AssistantText "late")) stopped
              Expect.isFalse late.Assistant.Busy "Stopped"
              Expect.equal late.Assistant.Transcript "" "Late response ignored"
          }
          test "dirty buffers prevent sending source context and applying proposals" {
              let state, _ = Ide.init ()

              let state =
                  { state with
                      Project =
                          { state.Project with
                              ProjectFilePath = Some "/tmp/fixture.fsproj" }
                      Assistant =
                          { StudioAi.initial with
                              Prompt = "change" } }

              let sent, commands = Ide.update SendAssistantPrompt state
              Expect.isEmpty commands "No network task starts with dirty buffers"
              Expect.isFalse sent.Assistant.Busy "No pending request"

              let _, applyCommands =
                  Ide.update (ApplyAssistantProposal(Guid.NewGuid(), false)) state

              Expect.isEmpty applyCommands "No write command starts with dirty buffers"
          } ]
