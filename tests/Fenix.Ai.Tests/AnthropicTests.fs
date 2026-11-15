module Fenix.Ai.Tests.AnthropicTests

#nowarn "760"

open System
open System.Text.Json
open System.Threading
open System.Threading.Tasks
open Expecto
open Fenix.Ai
open Fenix.Ai.Tests.FakeServer

let private run (work: Task<'a>) =
    work.WaitAsync(TimeSpan.FromSeconds 15.0).GetAwaiter().GetResult()

let private providerFor (server: FakeHttpServer) (maxTokens: int) =
    { AnthropicConfig.defaults with
        BaseUrl = server.RootUrl
        ApiKey = Some "test-key"
        MaxTokens = maxTokens
        MaxAttempts = 3
        RetryDelay = TimeSpan.FromMilliseconds 10.0 }
    |> AnthropicProvider
    :> IAiProvider

let private event (name: string) (payload: string) =
    sprintf "event: %s\ndata: %s\n\n" name payload

let private messageStart inputTokens =
    event
        "message_start"
        (sprintf
            """{"type":"message_start","message":{"id":"msg_1","type":"message","role":"assistant","model":"claude-test","content":[],"stop_reason":null,"stop_sequence":null,"usage":{"input_tokens":%d,"output_tokens":1}}}"""
            inputTokens)

let private textStart =
    event "content_block_start" """{"type":"content_block_start","index":0,"content_block":{"type":"text","text":""}}"""

let private textDelta text =
    event
        "content_block_delta"
        (sprintf """{"type":"content_block_delta","index":0,"delta":{"type":"text_delta","text":"%s"}}""" text)

let private textChunks =
    [ messageStart 25
      textStart
      textDelta "Hel"
      textDelta "lo"
      event "content_block_stop" """{"type":"content_block_stop","index":0}"""
      event
          "message_delta"
          """{"type":"message_delta","delta":{"stop_reason":"end_turn","stop_sequence":null},"usage":{"output_tokens":2}}"""
      event "message_stop" """{"type":"message_stop"}""" ]

let private textEvents =
    [ TextDelta "Hel"
      TextDelta "lo"
      UsageReported { InputTokens = 25; OutputTokens = 2 }
      MessageCompleted FinishReason.Stop ]

let private toolChunks =
    [ messageStart 10
      event
          "content_block_start"
          """{"type":"content_block_start","index":0,"content_block":{"type":"tool_use","id":"toolu_1","name":"lookup","input":{}}}"""
      event
          "content_block_delta"
          """{"type":"content_block_delta","index":0,"delta":{"type":"input_json_delta","partial_json":"{\"query\":"}}"""
      event
          "content_block_delta"
          """{"type":"content_block_delta","index":0,"delta":{"type":"input_json_delta","partial_json":"\"weather\"}"}}"""
      event "content_block_stop" """{"type":"content_block_stop","index":0}"""
      event
          "message_delta"
          """{"type":"message_delta","delta":{"stop_reason":"tool_use","stop_sequence":null},"usage":{"output_tokens":12}}"""
      event "message_stop" """{"type":"message_stop"}""" ]

let private lookupTool =
    { Name = "lookup"
      Description = "Looks up the weather"
      ParametersSchema = """{"type":"object","properties":{"query":{"type":"string"}}}""" }

let private toolCall =
    { Id = "toolu_1"
      Name = "lookup"
      Arguments = """{"query":"weather"}""" }

let tests =
    testList
        "Anthropic"
        [ test "streams text with usage and hoists the system prompt" {
              let bodies = ResizeArray<string>()
              let paths = ResizeArray<string>()
              let apiKeys = ResizeArray<string>()
              let versions = ResizeArray<string>()
              let contentTypes = ResizeArray<string>()

              use server =
                  new FakeHttpServer(fun context ->
                      bodies.Add(readBody context)
                      paths.Add context.Request.Url.AbsolutePath
                      apiKeys.Add(context.Request.Headers["x-api-key"])
                      versions.Add(context.Request.Headers["anthropic-version"])
                      contentTypes.Add context.Request.ContentType
                      respondStream textChunks context)

              let provider = providerFor server 777

              let request =
                  ChatRequest.create "claude-test" [ ChatMessage.system "be brief"; ChatMessage.user "hi" ]

              let events = run (AiProvider.collect provider request CancellationToken.None)

              Expect.equal events textEvents "chunks should map to events in order"

              Expect.equal (paths |> List.ofSeq) [ "/v1/messages" ] "the messages endpoint should be used"

              Expect.equal (apiKeys |> List.ofSeq) [ "test-key" ] "the api key should be sent as x-api-key"

              Expect.equal (versions |> List.ofSeq) [ "2023-06-01" ] "the anthropic version header should be sent"

              Expect.equal (contentTypes |> List.ofSeq) [ "application/json" ] "the request body should be JSON"

              use document = JsonDocument.Parse(Seq.exactlyOne bodies)
              let root = document.RootElement
              Expect.equal (root.GetProperty("model").GetString()) "claude-test" "the model should be sent"
              Expect.isTrue (root.GetProperty("stream").GetBoolean()) "streaming should be requested"
              Expect.equal (root.GetProperty("max_tokens").GetInt32()) 777 "the configured max_tokens should be sent"
              Expect.equal (root.GetProperty("system").GetString()) "be brief" "system messages should be hoisted"

              let messages = root.GetProperty "messages"
              Expect.equal (messages.GetArrayLength()) 1 "only the user message should remain"

              let message = messages[0]
              Expect.equal (message.GetProperty("role").GetString()) "user" "the user role should be sent"

              let content = message.GetProperty "content"
              Expect.equal (content.GetArrayLength()) 1 "the text should be one content block"
              Expect.equal (content[0].GetProperty("type").GetString()) "text" "text should use a text block"
              Expect.equal (content[0].GetProperty("text").GetString()) "hi" "the user text should be sent"
          }

          test "streams tool calls and reassembles partial JSON arguments" {
              let bodies = ResizeArray<string>()

              use server =
                  new FakeHttpServer(fun context ->
                      bodies.Add(readBody context)
                      respondStream toolChunks context)

              let provider = providerFor server 512

              let request =
                  { ChatRequest.create "claude-test" [ ChatMessage.user "weather?" ] with
                      Tools = [ lookupTool ]
                      MaxTokens = Some 64 }

              let events = run (AiProvider.collect provider request CancellationToken.None)

              Expect.equal
                  events
                  [ ToolCallStarted { Id = "toolu_1"; Name = "lookup" }
                    ToolCallArgumentsDelta
                        { Id = "toolu_1"
                          ArgumentsDelta = "{\"query\":" }
                    ToolCallArgumentsDelta
                        { Id = "toolu_1"
                          ArgumentsDelta = "\"weather\"}" }
                    ToolCallCompleted toolCall
                    UsageReported { InputTokens = 10; OutputTokens = 12 }
                    MessageCompleted FinishReason.ToolCalls ]
                  "tool deltas should be mapped and reassembled"

              use document = JsonDocument.Parse(Seq.exactlyOne bodies)
              let root = document.RootElement

              Expect.equal
                  (root.GetProperty("max_tokens").GetInt32())
                  64
                  "request max_tokens should override the config"

              let tools = root.GetProperty "tools"
              Expect.equal (tools.GetArrayLength()) 1 "one tool should be sent"

              let tool = tools[0]
              Expect.equal (tool.GetProperty("name").GetString()) "lookup" "the tool name should be sent"

              Expect.equal
                  (tool.GetProperty("description").GetString())
                  "Looks up the weather"
                  "the tool description should be sent"

              Expect.equal
                  (tool.GetProperty("input_schema").GetProperty("type").GetString())
                  "object"
                  "the parameters schema should be embedded as input_schema"
          }

          test "sends tool results back as tool_result blocks" {
              let bodies = ResizeArray<string>()

              use server =
                  new FakeHttpServer(fun context ->
                      bodies.Add(readBody context)
                      respondStream textChunks context)

              let provider = providerFor server 512

              let request =
                  { ChatRequest.create
                        "claude-test"
                        [ ChatMessage.user "weather?"
                          ChatMessage.assistantToolCalls [ toolCall ]
                          ChatMessage.toolResult "toolu_1" "sunny" false ] with
                      Tools = [ lookupTool ] }

              let events = run (AiProvider.collect provider request CancellationToken.None)
              Expect.equal events textEvents "the follow-up response should stream normally"

              use document = JsonDocument.Parse(Seq.exactlyOne bodies)
              let messages = document.RootElement.GetProperty "messages"
              Expect.equal (messages.GetArrayLength()) 3 "user, assistant and tool result should be sent"

              Expect.equal (messages[0].GetProperty("role").GetString()) "user" "the first message should be user"

              let assistant = messages[1]
              Expect.equal (assistant.GetProperty("role").GetString()) "assistant" "the call should be assistant"

              let toolUse = (assistant.GetProperty "content")[0]
              Expect.equal (toolUse.GetProperty("type").GetString()) "tool_use" "tool calls should use tool_use blocks"
              Expect.equal (toolUse.GetProperty("id").GetString()) "toolu_1" "the tool call id should be sent"
              Expect.equal (toolUse.GetProperty("name").GetString()) "lookup" "the tool name should be sent"

              Expect.equal
                  (toolUse.GetProperty("input").GetProperty("query").GetString())
                  "weather"
                  "the arguments should be embedded as input"

              let result = messages[2]
              Expect.equal (result.GetProperty("role").GetString()) "user" "tool results should be sent as a user turn"

              let toolResult = (result.GetProperty "content")[0]
              Expect.equal (toolResult.GetProperty("type").GetString()) "tool_result" "results should use tool_result"

              Expect.equal
                  (toolResult.GetProperty("tool_use_id").GetString())
                  "toolu_1"
                  "the result should reference the tool call"

              Expect.equal (toolResult.GetProperty("content").GetString()) "sunny" "the result content should be sent"
              Expect.isFalse (toolResult.GetProperty("is_error").GetBoolean()) "successful results should not be errors"
          }

          test "retries after a 429 and then succeeds" {
              let attempts = ref 0

              use server =
                  new FakeHttpServer(fun context ->
                      attempts.Value <- attempts.Value + 1

                      if attempts.Value = 1 then
                          respondStatus
                              429
                              """{"type":"error","error":{"type":"rate_limit_error","message":"try again"}}"""
                              context
                      else
                          respondStream textChunks context)

              let provider = providerFor server 512
              let request = ChatRequest.create "claude-test" [ ChatMessage.user "hi" ]
              let events = run (AiProvider.collect provider request CancellationToken.None)

              Expect.equal attempts.Value 2 "the provider should retry the transient failure once"
              Expect.equal events textEvents "the retried response should stream normally"
          }

          test "maps a 401 to AuthenticationFailure without retrying" {
              let attempts = ref 0

              use server =
                  new FakeHttpServer(fun context ->
                      attempts.Value <- attempts.Value + 1

                      respondStatus
                          401
                          """{"type":"error","error":{"type":"authentication_error","message":"invalid x-api-key"}}"""
                          context)

              let provider = providerFor server 512
              let request = ChatRequest.create "claude-test" [ ChatMessage.user "hi" ]
              let events = run (AiProvider.collect provider request CancellationToken.None)

              Expect.equal
                  events
                  [ Failed(AuthenticationFailure "invalid x-api-key") ]
                  "authentication failures should map to the contract error"

              Expect.equal attempts.Value 1 "permanent errors should not be retried"
          }

          test "cancellation stops the stream after prior events" {
              use server =
                  new FakeHttpServer(fun context ->
                      context.Response.StatusCode <- 200
                      context.Response.ContentType <- "text/event-stream"
                      context.Response.SendChunked <- true

                      writeChunk context (messageStart 5)
                      writeChunk context textStart
                      writeChunk context (textDelta "first")

                      Thread.Sleep 5_000
                      context.Response.Close())

              let provider = providerFor server 512
              let request = ChatRequest.create "claude-test" [ ChatMessage.user "hi" ]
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

          test "maps a malformed stream chunk to a protocol error" {
              use server =
                  new FakeHttpServer(fun context ->
                      respondStream
                          [ messageStart 5
                            textStart
                            textDelta "ok"
                            sseChunk "{not json"
                            event "message_stop" """{"type":"message_stop"}""" ]
                          context)

              let provider = providerFor server 512
              let request = ChatRequest.create "claude-test" [ ChatMessage.user "hi" ]
              let events = run (AiProvider.collect provider request CancellationToken.None)

              match events with
              | [ TextDelta "ok"; Failed(ProtocolError _) ] -> ()
              | other -> failtestf "expected a protocol error after the valid delta but got %A" other
          }

          test "maps a truncated stream to a protocol error" {
              use server =
                  new FakeHttpServer(fun context ->
                      respondStream [ messageStart 5; textStart; textDelta "partial" ] context)

              let provider = providerFor server 512
              let request = ChatRequest.create "claude-test" [ ChatMessage.user "hi" ]
              let events = run (AiProvider.collect provider request CancellationToken.None)

              match events with
              | [ TextDelta "partial"; Failed(ProtocolError _) ] -> ()
              | other -> failtestf "expected a protocol error for the truncated stream but got %A" other
          }

          test "ignores unknown and ping events" {
              use server =
                  new FakeHttpServer(fun context ->
                      respondStream
                          [ messageStart 25
                            event "ping" """{"type":"ping"}"""
                            event "future_event" """{"type":"future_event","payload":{"value":1}}"""
                            textStart
                            textDelta "Hel"
                            textDelta "lo"
                            event "content_block_stop" """{"type":"content_block_stop","index":0}"""
                            event
                                "message_delta"
                                """{"type":"message_delta","delta":{"stop_reason":"end_turn"},"usage":{"output_tokens":2}}"""
                            event "message_stop" """{"type":"message_stop"}""" ]
                          context)

              let provider = providerFor server 512
              let request = ChatRequest.create "claude-test" [ ChatMessage.user "hi" ]
              let events = run (AiProvider.collect provider request CancellationToken.None)

              Expect.equal events textEvents "unknown events should not disturb the stream"
          }

          test "maps a mid-stream error event to a failed event" {
              use server =
                  new FakeHttpServer(fun context ->
                      respondStream
                          [ messageStart 5
                            event
                                "error"
                                """{"type":"error","error":{"type":"overloaded_error","message":"Overloaded"}}""" ]
                          context)

              let provider = providerFor server 512
              let request = ChatRequest.create "claude-test" [ ChatMessage.user "hi" ]
              let events = run (AiProvider.collect provider request CancellationToken.None)

              Expect.equal events [ Failed(ServerError "Overloaded") ] "error events should map to one terminal failure"
          }

          test "rejects an invalid tool schema without contacting the server" {
              let requests = ref 0

              use server =
                  new FakeHttpServer(fun context ->
                      requests.Value <- requests.Value + 1
                      respondStream textChunks context)

              let provider = providerFor server 512

              let request =
                  { ChatRequest.create "claude-test" [ ChatMessage.user "hi" ] with
                      Tools =
                          [ { lookupTool with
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
                      AnthropicProvider
                          { AnthropicConfig.defaults with
                              BaseUrl = "ftp://example.com" }
                      |> ignore)
                  "non-http base URLs should be rejected"

              Expect.throwsT<ArgumentException>
                  (fun () ->
                      AnthropicProvider
                          { AnthropicConfig.defaults with
                              MaxAttempts = 0 }
                      |> ignore)
                  "MaxAttempts below one should be rejected"

              Expect.throwsT<ArgumentException>
                  (fun () ->
                      AnthropicProvider
                          { AnthropicConfig.defaults with
                              RetryDelay = TimeSpan.FromMilliseconds -1.0 }
                      |> ignore)
                  "negative retry delays should be rejected"

              Expect.throwsT<ArgumentException>
                  (fun () ->
                      AnthropicProvider
                          { AnthropicConfig.defaults with
                              MaxTokens = 0 }
                      |> ignore)
                  "MaxTokens below one should be rejected"
          } ]
