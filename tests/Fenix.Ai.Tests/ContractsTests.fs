module Fenix.Ai.Tests.ContractsTests

open System
open System.Threading
open System.Threading.Tasks
open Expecto
open Fenix.Ai

let private timeout (work: Task<'a>) =
    work.WaitAsync(TimeSpan.FromSeconds 15.0)

let private script (request: ChatRequest) : StreamEvent list =
    match List.tryLast request.Messages with
    | Some message when message.Role = Role.Tool ->
        let content =
            message.Content
            |> List.choose (function
                | ToolResultContent result -> Some result.Content
                | _ -> None)
            |> String.concat ""

        [ TextDelta(sprintf "tool result: %s" content)
          MessageCompleted FinishReason.Stop ]
    | _ when not request.Tools.IsEmpty ->
        [ ToolCallStarted { Id = "call-1"; Name = "lookup" }
          ToolCallArgumentsDelta
              { Id = "call-1"
                ArgumentsDelta = "{\"query\":" }
          ToolCallArgumentsDelta
              { Id = "call-1"
                ArgumentsDelta = "\"weather\"}" }
          ToolCallCompleted
              { Id = "call-1"
                Name = "lookup"
                Arguments = "{\"query\":\"weather\"}" }
          MessageCompleted FinishReason.ToolCalls ]
    | _ -> [ TextDelta "Hello"; TextDelta ", world"; MessageCompleted FinishReason.Stop ]

type FakeProvider() =
    interface IAiProvider with
        member _.Info =
            { Id = "fake"
              DisplayName = "Fake provider"
              BaseUrl = None
              SupportsStreaming = true
              SupportsTools = true }

        member _.StreamChat(request, onEvent, ct) =
            task {
                ct.ThrowIfCancellationRequested()

                for event in script request do
                    onEvent event
            }

let private provider = FakeProvider() :> IAiProvider

let tests =
    testList
        "Contracts"
        [ test "provider info describes capabilities without provider types" {
              Expect.equal provider.Info.Id "fake" "Id should be the provider id"
              Expect.equal provider.Info.DisplayName "Fake provider" "DisplayName should be readable"
              Expect.isTrue provider.Info.SupportsStreaming "streaming should be supported"
              Expect.isTrue provider.Info.SupportsTools "tools should be supported"
          }

          testTask "fake provider emits streaming events in order" {
              let request =
                  ChatRequest.create "fake-1" [ ChatMessage.system "be brief"; ChatMessage.user "hello" ]

              let! events = timeout (AiProvider.collect provider request CancellationToken.None)

              Expect.equal
                  events
                  [ TextDelta "Hello"; TextDelta ", world"; MessageCompleted FinishReason.Stop ]
                  "streaming events should arrive in order"

              Expect.equal
                  (ChatMessage.text (List.last request.Messages))
                  "hello"
                  "user text should survive the request model"
          }

          testTask "tool call round trip preserves calls and results" {
              let tools =
                  [ { Name = "lookup"
                      Description = "Looks up the weather"
                      ParametersSchema =
                        """{"type":"object","properties":{"query":{"type":"string"}},"required":["query"]}""" } ]

              let first =
                  { ChatRequest.create "fake-1" [ ChatMessage.user "weather?" ] with
                      Tools = tools }

              let! firstEvents = timeout (AiProvider.collect provider first CancellationToken.None)

              Expect.equal
                  firstEvents
                  [ ToolCallStarted { Id = "call-1"; Name = "lookup" }
                    ToolCallArgumentsDelta
                        { Id = "call-1"
                          ArgumentsDelta = "{\"query\":" }
                    ToolCallArgumentsDelta
                        { Id = "call-1"
                          ArgumentsDelta = "\"weather\"}" }
                    ToolCallCompleted
                        { Id = "call-1"
                          Name = "lookup"
                          Arguments = "{\"query\":\"weather\"}" }
                    MessageCompleted FinishReason.ToolCalls ]
                  "tool call events should arrive in order"

              let call =
                  firstEvents
                  |> List.pick (function
                      | ToolCallCompleted call -> Some call
                      | _ -> None)

              let second =
                  { ChatRequest.create
                        "fake-1"
                        [ ChatMessage.user "weather?"
                          ChatMessage.assistantToolCalls [ call ]
                          ChatMessage.toolResult call.Id "sunny" false ] with
                      Tools = tools }

              let! secondEvents = timeout (AiProvider.collect provider second CancellationToken.None)

              Expect.equal
                  secondEvents
                  [ TextDelta "tool result: sunny"; MessageCompleted FinishReason.Stop ]
                  "the tool result should travel back to the provider"

              let result =
                  second.Messages |> List.last |> ChatMessage.toolResults |> List.exactlyOne

              Expect.equal
                  result
                  { ToolCallId = "call-1"
                    Content = "sunny"
                    IsError = false }
                  "the tool result should be retrievable from the message model"
          }

          test "transient errors are marked retryable" {
              Expect.isTrue (AiError.isTransient (RateLimited "slow down")) "429 should be transient"
              Expect.isTrue (AiError.isTransient (ServerError "boom")) "5xx should be transient"
              Expect.isTrue (AiError.isTransient (NetworkError "socket closed")) "network errors should be transient"
              Expect.isFalse (AiError.isTransient (AuthenticationFailure "bad key")) "auth failures should be permanent"
              Expect.isFalse (AiError.isTransient (InvalidRequest "bad model")) "invalid requests should be permanent"

              Expect.equal
                  (AiError.message (InvalidRequest "bad model"))
                  "bad model"
                  "error messages should be preserved"
          } ]
