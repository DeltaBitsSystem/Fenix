module Fenix.Ai.Tests.OpenAiCompatibleTests

open System
open System.Collections.Generic
open System.Text.Json
open System.Threading
open System.Threading.Tasks
open Expecto
open Fenix.Ai
open Fenix.Ai.Tests.FakeServer

let private run (work: Task<'a>) =
    work.WaitAsync(TimeSpan.FromSeconds 15.0).GetAwaiter().GetResult()

let private providerFor (server: FakeHttpServer) =
    { OpenAiCompatibleConfig.defaults with
        BaseUrl = server.BaseUrl
        ApiKey = Some "test-key"
        MaxAttempts = 3
        RetryDelay = TimeSpan.FromMilliseconds 10.0 }
    |> fun config -> new OpenAiCompatibleProvider(config) :> IAiProvider

let private textChunks =
    [ sseChunk """{"id":"c1","choices":[{"index":0,"delta":{"role":"assistant","content":"Hel"}}]}"""
      sseChunk """{"id":"c1","choices":[{"index":0,"delta":{"content":"lo"}}]}"""
      sseChunk """{"id":"c1","choices":[{"index":0,"delta":{},"finish_reason":"stop"}]}"""
      sseChunk """{"id":"c1","choices":[],"usage":{"prompt_tokens":7,"completion_tokens":2,"total_tokens":9}}"""
      sseDone ]

let private toolChunks =
    [ sseChunk
          """{"id":"c2","choices":[{"index":0,"delta":{"role":"assistant","tool_calls":[{"index":0,"id":"call-9","type":"function","function":{"name":"lookup","arguments":""}}]}}]}"""
      sseChunk
          """{"id":"c2","choices":[{"index":0,"delta":{"tool_calls":[{"index":0,"function":{"arguments":"{\"query\":"}}]}}]}"""
      sseChunk
          """{"id":"c2","choices":[{"index":0,"delta":{"tool_calls":[{"index":0,"function":{"arguments":"\"weather\"}"}}]}}]}"""
      sseChunk """{"id":"c2","choices":[{"index":0,"delta":{},"finish_reason":"tool_calls"}]}"""
      sseDone ]

let private textEvents =
    [ TextDelta "Hel"
      TextDelta "lo"
      MessageCompleted FinishReason.Stop
      UsageReported { InputTokens = 7; OutputTokens = 2 } ]

let tests =
    testList
        "OpenAiCompatible"
        [ test "can explicitly disable DeepSeek thinking for tool conversations" {
              let bodies = ResizeArray<string>()

              use server =
                  new FakeHttpServer(fun context ->
                      bodies.Add(readBody context)
                      respondStream textChunks context)

              use provider =
                  new OpenAiCompatibleProvider(
                      { OpenAiCompatibleConfig.defaults with
                          BaseUrl = server.BaseUrl
                          ThinkingEnabled = Some false }
                  )

              let request = ChatRequest.create "deepseek-flash" [ ChatMessage.user "hi" ]
              run (AiProvider.collect provider request CancellationToken.None) |> ignore
              use body = JsonDocument.Parse(Seq.exactlyOne bodies)

              Expect.equal
                  (body.RootElement.GetProperty("thinking").GetProperty("type").GetString())
                  "disabled"
                  "No omitted reasoning state in multi-round tool messages"
          }
          test "streams text, usage and completion from an OpenAI-compatible server" {
              let bodies = ResizeArray<string>()
              let paths = ResizeArray<string>()
              let authHeaders = ResizeArray<string>()

              use server =
                  new FakeHttpServer(fun context ->
                      bodies.Add(readBody context)
                      paths.Add context.Request.Url.AbsolutePath
                      authHeaders.Add(context.Request.Headers["Authorization"])
                      respondStream textChunks context)

              let provider = providerFor server

              let request =
                  ChatRequest.create "test-model" [ ChatMessage.system "be brief"; ChatMessage.user "hi" ]

              let events = run (AiProvider.collect provider request CancellationToken.None)

              Expect.equal events textEvents "chunks should map to events in order"

              Expect.equal
                  (paths |> List.ofSeq)
                  [ "/v1/chat/completions" ]
                  "the chat completions endpoint should be used"

              Expect.equal
                  (authHeaders |> List.ofSeq)
                  [ "Bearer test-key" ]
                  "the api key should be sent as a bearer token"

              use document = JsonDocument.Parse(Seq.exactlyOne bodies)
              let root = document.RootElement
              Expect.equal (root.GetProperty("model").GetString()) "test-model" "the model should be sent"
              Expect.isTrue (root.GetProperty("stream").GetBoolean()) "streaming should be requested"

              Expect.isTrue
                  (root.GetProperty("stream_options").GetProperty("include_usage").GetBoolean())
                  "usage should be requested"

              let messages = root.GetProperty "messages"
              Expect.equal (messages.GetArrayLength()) 2 "both messages should be sent"
              Expect.equal (messages[0].GetProperty("role").GetString()) "system" "the system role should be sent"

              Expect.equal
                  (messages[0].GetProperty("content").GetString())
                  "be brief"
                  "the system content should be sent"

              Expect.equal (messages[1].GetProperty("role").GetString()) "user" "the user role should be sent"
              Expect.equal (messages[1].GetProperty("content").GetString()) "hi" "the user content should be sent"
          }

          test "streams tool calls and sends tool definitions" {
              let bodies = ResizeArray<string>()

              use server =
                  new FakeHttpServer(fun context ->
                      bodies.Add(readBody context)
                      respondStream toolChunks context)

              let provider = providerFor server

              let request =
                  { ChatRequest.create "test-model" [ ChatMessage.user "weather?" ] with
                      Tools =
                          [ { Name = "lookup"
                              Description = "Looks up the weather"
                              ParametersSchema = """{"type":"object","properties":{"query":{"type":"string"}}}""" } ] }

              let events = run (AiProvider.collect provider request CancellationToken.None)

              Expect.equal
                  events
                  [ ToolCallStarted { Id = "call-9"; Name = "lookup" }
                    ToolCallArgumentsDelta
                        { Id = "call-9"
                          ArgumentsDelta = "{\"query\":" }
                    ToolCallArgumentsDelta
                        { Id = "call-9"
                          ArgumentsDelta = "\"weather\"}" }
                    ToolCallCompleted
                        { Id = "call-9"
                          Name = "lookup"
                          Arguments = "{\"query\":\"weather\"}" }
                    MessageCompleted FinishReason.ToolCalls ]
                  "tool call deltas should be mapped and reassembled"

              use document = JsonDocument.Parse(Seq.exactlyOne bodies)
              let root = document.RootElement

              let tools = root.GetProperty "tools"
              Expect.equal (tools.GetArrayLength()) 1 "one tool should be sent"

              let tool = tools[0]
              Expect.equal (tool.GetProperty("type").GetString()) "function" "tools should be functions"

              Expect.equal
                  (tool.GetProperty("function").GetProperty("name").GetString())
                  "lookup"
                  "the tool name should be sent"

              Expect.equal
                  (tool.GetProperty("function").GetProperty("description").GetString())
                  "Looks up the weather"
                  "the tool description should be sent"

              Expect.equal
                  (tool
                      .GetProperty("function")
                      .GetProperty("parameters")
                      .GetProperty("type")
                      .GetString())
                  "object"
                  "the parameters schema should be embedded"

              Expect.equal (root.GetProperty("tool_choice").GetString()) "auto" "tool choice should be automatic"
          }

          for status in [ 429; 500 ] do
              test (sprintf "retries after a transient %d and then succeeds" status) {
                  let attempts = ref 0

                  use server =
                      new FakeHttpServer(fun context ->
                          attempts.Value <- attempts.Value + 1

                          if attempts.Value = 1 then
                              respondStatus status """{"error":{"message":"try again"}}""" context
                          else
                              respondStream textChunks context)

                  let provider = providerFor server
                  let request = ChatRequest.create "test-model" [ ChatMessage.user "hi" ]

                  let events = run (AiProvider.collect provider request CancellationToken.None)

                  Expect.equal attempts.Value 2 "the provider should retry the transient failure once"
                  Expect.equal events textEvents "the retried response should stream normally"
              }

          test "gives up after the bounded attempt count" {
              let attempts = ref 0

              use server =
                  new FakeHttpServer(fun context ->
                      attempts.Value <- attempts.Value + 1
                      respondStatus 503 """{"error":{"message":"unavailable"}}""" context)

              let provider =
                  { OpenAiCompatibleConfig.defaults with
                      BaseUrl = server.BaseUrl
                      MaxAttempts = 2
                      RetryDelay = TimeSpan.FromMilliseconds 10.0 }
                  |> fun config -> new OpenAiCompatibleProvider(config) :> IAiProvider

              let request = ChatRequest.create "test-model" [ ChatMessage.user "hi" ]
              let events = run (AiProvider.collect provider request CancellationToken.None)

              Expect.equal
                  events
                  [ Failed(ServerError "unavailable") ]
                  "exhausted retries should surface the mapped error"

              Expect.equal attempts.Value 2 "attempts should be bounded by MaxAttempts"
          }

          test "maps a permanent error without retrying" {
              let attempts = ref 0

              use server =
                  new FakeHttpServer(fun context ->
                      attempts.Value <- attempts.Value + 1
                      respondStatus 401 """{"error":{"message":"Invalid API key"}}""" context)

              let provider = providerFor server
              let request = ChatRequest.create "test-model" [ ChatMessage.user "hi" ]
              let events = run (AiProvider.collect provider request CancellationToken.None)

              Expect.equal
                  events
                  [ Failed(AuthenticationFailure "Invalid API key") ]
                  "authentication failures should map to the contract error"

              Expect.equal attempts.Value 1 "permanent errors should not be retried"
          }

          test "maps network failures to NetworkError" {
              let provider =
                  { OpenAiCompatibleConfig.defaults with
                      BaseUrl = sprintf "http://127.0.0.1:%d/v1" (freePort ())
                      MaxAttempts = 2
                      RetryDelay = TimeSpan.FromMilliseconds 10.0 }
                  |> fun config -> new OpenAiCompatibleProvider(config) :> IAiProvider

              let request = ChatRequest.create "test-model" [ ChatMessage.user "hi" ]
              let events = run (AiProvider.collect provider request CancellationToken.None)

              match events with
              | [ Failed(NetworkError _) ] -> ()
              | other -> failtestf "expected a single network error but got %A" other
          }

          test "cancellation stops the stream" {
              use server =
                  new FakeHttpServer(fun context ->
                      context.Response.StatusCode <- 200
                      context.Response.ContentType <- "text/event-stream"
                      context.Response.SendChunked <- true

                      writeChunk
                          context
                          (sseChunk """{"id":"c3","choices":[{"index":0,"delta":{"content":"first"}}]}""")

                      Thread.Sleep 10_000
                      context.Response.Close())

              let provider = providerFor server
              let request = ChatRequest.create "test-model" [ ChatMessage.user "hi" ]
              let events = ResizeArray<StreamEvent>()
              use cts = new CancellationTokenSource()

              let consume =
                  task {
                      try
                          do!
                              provider.StreamChat(
                                  request,
                                  (fun event ->
                                      events.Add event

                                      if event = TextDelta "first" then
                                          cts.Cancel()),
                                  cts.Token
                              )

                          return None
                      with :? OperationCanceledException ->
                          return Some()
                  }

              let outcome = run consume

              Expect.isSome outcome "cancellation should interrupt the stream"
              Expect.equal (List.ofSeq events) [ TextDelta "first" ] "events before cancellation should be delivered"
          }

          test "maps malformed stream chunks to a protocol error" {
              use server =
                  new FakeHttpServer(fun context ->
                      respondStream
                          [ sseChunk """{"id":"c4","choices":[{"index":0,"delta":{"content":"ok"}}]}"""
                            sseChunk "{not json"
                            sseDone ]
                          context)

              let provider = providerFor server
              let request = ChatRequest.create "test-model" [ ChatMessage.user "hi" ]
              let events = run (AiProvider.collect provider request CancellationToken.None)

              match events with
              | [ TextDelta "ok"; Failed(ProtocolError _) ] -> ()
              | other -> failtestf "expected a protocol error after the valid delta but got %A" other
          }

          test "maps a truncated stream to a protocol error" {
              use server =
                  new FakeHttpServer(fun context ->
                      respondStream
                          [ sseChunk """{"id":"c5","choices":[{"index":0,"delta":{"content":"partial"}}]}""" ]
                          context)

              let provider = providerFor server
              let request = ChatRequest.create "test-model" [ ChatMessage.user "hi" ]
              let events = run (AiProvider.collect provider request CancellationToken.None)

              match events with
              | [ TextDelta "partial"; Failed(ProtocolError _) ] -> ()
              | other -> failtestf "expected a protocol error for the truncated stream but got %A" other
          }

          test "rejects an invalid tool schema without contacting the server" {
              let requests = ref 0

              use server =
                  new FakeHttpServer(fun context ->
                      requests.Value <- requests.Value + 1
                      respondStream textChunks context)

              let provider = providerFor server

              let request =
                  { ChatRequest.create "test-model" [ ChatMessage.user "hi" ] with
                      Tools =
                          [ { Name = "lookup"
                              Description = ""
                              ParametersSchema = "{oops" } ] }

              let events = run (AiProvider.collect provider request CancellationToken.None)

              match events with
              | [ Failed(InvalidRequest _) ] -> ()
              | other -> failtestf "expected an invalid request error but got %A" other

              Expect.equal requests.Value 0 "no request should be sent for an invalid schema"
          }

          test "rejects invalid configuration" {
              Expect.throwsT<ArgumentException>
                  (fun () ->
                      new OpenAiCompatibleProvider(
                          { OpenAiCompatibleConfig.defaults with
                              BaseUrl = "ftp://example.com/v1" }
                      )
                      |> ignore)
                  "non-http base URLs should be rejected"

              Expect.throwsT<ArgumentException>
                  (fun () ->
                      new OpenAiCompatibleProvider(
                          { OpenAiCompatibleConfig.defaults with
                              MaxAttempts = 0 }
                      )
                      |> ignore)
                  "MaxAttempts below one should be rejected"
          } ]
