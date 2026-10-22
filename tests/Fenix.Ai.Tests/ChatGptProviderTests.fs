module Fenix.Ai.Tests.ChatGptProviderTests

open System
open System.Text.Json
open System.Threading
open System.Threading.Tasks
open Expecto
open Fenix.Ai
open Fenix.Ai.Tests.FakeServer

let private run (work: Task<'a>) =
    work.WaitAsync(TimeSpan.FromSeconds 15.0).GetAwaiter().GetResult()

let private requireOk result =
    match result with
    | Ok value -> value
    | Error error -> failtestf "expected success but got %A" error

let private tryProperty (name: string) (element: JsonElement) =
    match element.TryGetProperty name with
    | true, value -> Some value
    | _ -> None

let private propertyString (name: string) (element: JsonElement) = element.GetProperty(name).GetString()

let private configFor (server: FakeHttpServer) =
    { ChatGptAuthConfig.production with
        AuthorizeEndpoint = Uri(server.RootUrl + "/api/accounts/authorize")
        TokenEndpoint = Uri(server.RootUrl + "/api/accounts/oauth/token")
        RevocationEndpoint = Uri(server.RootUrl + "/api/accounts/oauth/revoke")
        ModelsEndpoint = Uri(server.RootUrl + "/v1/models")
        ResponsesEndpoint = Uri(server.RootUrl + "/v1/responses")
        ClientId = Some "client-test"
        HostId = Some(HostId.create ())
        RequireIdTokenSignature = false }

let private sessionFor (config: ChatGptAuthConfig) (expiresAt: DateTimeOffset) =
    { ClientId = "client-test"
      HostId = HostId.create ()
      Subject = "user-42"
      Email = Some "plus@example.com"
      Issuer = config.Issuer
      Tokens =
        { AccessToken = "access-token"
          RefreshToken = Some "refresh-token"
          IdToken = None
          TokenType = "Bearer"
          Scopes = config.Scopes
          ExpiresIn = 3600
          AccessTokenExpiresAt = expiresAt
          EarliestRefreshAt = None
          SavedAt = DateTimeOffset.UtcNow } }

let private providerFor (auth: ChatGptAuthClient) (session: ChatGptSession) (maxAttempts: int) =
    ChatGptProvider
        { Session = session
          Auth = auth
          MaxAttempts = maxAttempts
          RetryDelay = TimeSpan.FromMilliseconds 10.0
          OnSessionChanged = ignore }
    :> IAiProvider

let private textChunks =
    [ sseChunk """{"type":"response.output_text.delta","delta":"Hel"}"""
      sseChunk """{"type":"response.output_text.delta","delta":"lo"}"""
      sseChunk """{"type":"response.completed","response":{"usage":{"input_tokens":9,"output_tokens":4}}}""" ]

let private textEvents =
    [ TextDelta "Hel"
      TextDelta "lo"
      UsageReported { InputTokens = 9; OutputTokens = 4 }
      MessageCompleted FinishReason.Stop ]

let private sampleRequest () =
    { ChatRequest.create
          "gpt-5"
          [ ChatMessage.system "be precise"
            ChatMessage.user "weather in Paris?"
            ChatMessage.assistantToolCalls
                [ { Id = "call-1"
                    Name = "lookup"
                    Arguments = """{"city":"Paris"}""" } ]
            ChatMessage.toolResult "call-1" "sunny" false ] with
        Tools =
            [ { Name = "lookup"
                Description = "Looks up the weather"
                ParametersSchema = """{"type":"object","properties":{"city":{"type":"string"}}}""" } ]
        Temperature = Some 0.7
        MaxTokens = Some 100 }

let tests =
    testList
        "ChatGptProvider"
        [ test "builds a plan-safe Responses request" {
              let bodies = ResizeArray<string>()
              let authHeaders = ResizeArray<string>()
              let paths = ResizeArray<string>()

              use server =
                  new FakeHttpServer(fun context ->
                      bodies.Add(readBody context)
                      authHeaders.Add(context.Request.Headers["Authorization"])
                      paths.Add context.Request.Url.AbsolutePath
                      respondStream textChunks context)

              let config = configFor server
              let auth = ChatGptAuthClient(config, InMemoryTokenStore())
              let session = sessionFor config (DateTimeOffset.UtcNow.AddHours 1.0)
              let provider = providerFor auth session 2

              let events =
                  run (AiProvider.collect provider (sampleRequest ()) CancellationToken.None)

              Expect.equal events textEvents "the streamed response should be mapped to events"
              Expect.sequenceEqual (paths |> List.ofSeq) [ "/v1/responses" ] "the Responses endpoint should be used"

              Expect.sequenceEqual
                  (authHeaders |> List.ofSeq)
                  [ "Bearer access-token" ]
                  "the access token should be sent"

              let root = JsonDocument.Parse(Seq.exactlyOne bodies).RootElement
              Expect.equal (propertyString "model" root) "gpt-5" "the model should be sent"
              Expect.isFalse (root.GetProperty("store").GetBoolean()) "store must be false for plan-funded calls"
              Expect.isTrue (root.GetProperty("stream").GetBoolean()) "stream must be true for plan-funded calls"
              Expect.equal (propertyString "instructions" root) "be precise" "system text should become instructions"

              for name in
                  [ "temperature"
                    "top_p"
                    "max_output_tokens"
                    "metadata"
                    "background"
                    "conversation"
                    "previous_response_id"
                    "prompt"
                    "truncation"
                    "user"
                    "safety_identifier"
                    "prompt_cache_retention"
                    "max_tool_calls"
                    "moderation"
                    "multi_agent" ] do
                  Expect.isNone (tryProperty name root) (sprintf "%s must be omitted" name)

              let items = root.GetProperty("input").EnumerateArray() |> Seq.toList

              let roles =
                  items
                  |> List.choose (fun item -> tryProperty "role" item |> Option.map (fun value -> value.GetString()))

              Expect.sequenceEqual roles [ "user" ] "system messages must not be sent as input items"

              let functionCall =
                  items
                  |> List.find (fun item ->
                      tryProperty "type" item
                      |> Option.exists (fun value -> value.GetString() = "function_call"))

              Expect.equal (propertyString "call_id" functionCall) "call-1" "the tool call id should be preserved"
              Expect.equal (propertyString "name" functionCall) "lookup" "the tool call name should be preserved"

              Expect.equal
                  (propertyString "arguments" functionCall)
                  """{"city":"Paris"}"""
                  "the tool arguments should be preserved"

              let toolOutput =
                  items
                  |> List.find (fun item ->
                      tryProperty "type" item
                      |> Option.exists (fun value -> value.GetString() = "function_call_output"))

              Expect.equal (propertyString "call_id" toolOutput) "call-1" "the tool output should reference the call"
              Expect.equal (propertyString "output" toolOutput) "sunny" "the tool output should be sent"

              let tools = root.GetProperty "tools"
              Expect.equal (tools.GetArrayLength()) 1 "one namespace should be sent"

              let namespaceTool = tools[0]
              Expect.equal (propertyString "type" namespaceTool) "namespace" "tools should be grouped in a namespace"
              Expect.equal (propertyString "name" namespaceTool) "fenix" "the namespace should be named"

              let functions = namespaceTool.GetProperty "tools"
              Expect.equal (functions.GetArrayLength()) 1 "the function should be nested in the namespace"
              Expect.equal (propertyString "type" functions[0]) "function" "the nested tool should be a function"
              Expect.equal (propertyString "name" functions[0]) "lookup" "the function name should be sent"

              Expect.equal
                  (functions[0].GetProperty("parameters").GetProperty("type").GetString())
                  "object"
                  "the parameter schema should be embedded"

              Expect.equal (propertyString "tool_choice" root) "auto" "tool choice should be automatic"
          }

          test "omits instructions and tools when they are not configured" {
              match ChatGptRequest.build (ChatRequest.create "gpt-5" [ ChatMessage.user "hi" ]) with
              | Error error -> failtestf "the request should build but failed with %A" error
              | Ok body ->
                  let root = JsonDocument.Parse(body).RootElement
                  Expect.isNone (tryProperty "instructions" root) "empty system text should be omitted"
                  Expect.isNone (tryProperty "tools" root) "tools should be omitted when none are configured"

                  Expect.isNone
                      (tryProperty "tool_choice" root)
                      "tool choice should be omitted when none are configured"
          }

          test "exposes plan provider metadata" {
              use server = new FakeHttpServer(fun context -> respondStream [] context)
              let config = configFor server
              let auth = ChatGptAuthClient(config, InMemoryTokenStore())

              let provider =
                  providerFor auth (sessionFor config (DateTimeOffset.UtcNow.AddHours 1.0)) 1

              Expect.equal provider.Info.Id "chatgpt-plan" "the provider id should be stable"
              Expect.equal provider.Info.DisplayName "ChatGPT plan" "the provider should be labelled"
              Expect.equal provider.Info.BaseUrl (Some server.RootUrl) "the base URL should be the API authority"
              Expect.isTrue provider.Info.SupportsStreaming "streaming should be supported"
              Expect.isTrue provider.Info.SupportsTools "tools should be supported"
          }

          test "streams function calls into start, delta and completion events" {
              let chunks =
                  [ sseChunk
                        """{"type":"response.output_item.added","output_index":0,"item":{"type":"function_call","call_id":"call-1","name":"lookup","arguments":""}}"""
                    sseChunk
                        """{"type":"response.function_call_arguments.delta","output_index":0,"item_id":"call-1","delta":"{\"city\":"}"""
                    sseChunk
                        """{"type":"response.function_call_arguments.delta","output_index":0,"item_id":"call-1","delta":"\"Paris\"}"}"""
                    sseChunk
                        """{"type":"response.function_call_arguments.done","output_index":0,"item_id":"call-1","arguments":"{\"city\":\"Paris\"}"}"""
                    sseChunk
                        """{"type":"response.output_item.done","output_index":0,"item":{"type":"function_call","call_id":"call-1","name":"lookup","arguments":"{\"city\":\"Paris\"}"}}"""
                    sseChunk
                        """{"type":"response.completed","response":{"usage":{"input_tokens":11,"output_tokens":7}}}""" ]

              use server = new FakeHttpServer(fun context -> respondStream chunks context)
              let config = configFor server
              let auth = ChatGptAuthClient(config, InMemoryTokenStore())
              let session = sessionFor config (DateTimeOffset.UtcNow.AddHours 1.0)
              let provider = providerFor auth session 1

              let events =
                  run (AiProvider.collect provider (sampleRequest ()) CancellationToken.None)

              Expect.equal
                  events
                  [ ToolCallStarted { Id = "call-1"; Name = "lookup" }
                    ToolCallArgumentsDelta
                        { Id = "call-1"
                          ArgumentsDelta = "{\"city\":" }
                    ToolCallArgumentsDelta
                        { Id = "call-1"
                          ArgumentsDelta = "\"Paris\"}" }
                    ToolCallCompleted
                        { Id = "call-1"
                          Name = "lookup"
                          Arguments = "{\"city\":\"Paris\"}" }
                    UsageReported { InputTokens = 11; OutputTokens = 7 }
                    MessageCompleted FinishReason.ToolCalls ]
                  "function calls should be reassembled"
          }

          test "rejects every unsupported tool before contacting the server" {
              let requests = ref 0

              use server =
                  new FakeHttpServer(fun context ->
                      requests.Value <- requests.Value + 1
                      respondStream textChunks context)

              let config = configFor server
              let auth = ChatGptAuthClient(config, InMemoryTokenStore())
              let session = sessionFor config (DateTimeOffset.UtcNow.AddHours 1.0)
              let provider = providerFor auth session 1

              for name in ChatGptRequest.unsupportedToolNames do
                  let request =
                      { ChatRequest.create "gpt-5" [ ChatMessage.user "hi" ] with
                          Tools =
                              [ { Name = name
                                  Description = "Unsupported"
                                  ParametersSchema = """{"type":"object"}""" } ] }

                  match run (AiProvider.collect provider request CancellationToken.None) with
                  | [ Failed(ProviderFailure("chatgpt-plan", "unsupported_tool", message)) ] ->
                      Expect.stringContains message name (sprintf "%s should be reported" name)
                  | other -> failtestf "expected %s to be rejected but got %A" name other

              Expect.equal requests.Value 0 "unsupported tools must be rejected before the request is sent"
          }

          test "rejects invalid tool definitions before contacting the server" {
              let requests = ref 0

              use server =
                  new FakeHttpServer(fun context ->
                      requests.Value <- requests.Value + 1
                      respondStream textChunks context)

              let config = configFor server
              let auth = ChatGptAuthClient(config, InMemoryTokenStore())
              let session = sessionFor config (DateTimeOffset.UtcNow.AddHours 1.0)
              let provider = providerFor auth session 1

              let cases =
                  [ "empty name",
                    { Name = ""
                      Description = ""
                      ParametersSchema = """{"type":"object"}""" }
                    "missing schema",
                    { Name = "lookup"
                      Description = ""
                      ParametersSchema = "" }
                    "invalid schema",
                    { Name = "lookup"
                      Description = ""
                      ParametersSchema = "{oops" }
                    "duplicate name",
                    { Name = "lookup"
                      Description = ""
                      ParametersSchema = """{"type":"object"}""" } ]

              for label, tool in cases do
                  let tools =
                      if label = "duplicate name" then
                          [ tool; tool ]
                      else
                          [ tool ]

                  let request =
                      { ChatRequest.create "gpt-5" [ ChatMessage.user "hi" ] with
                          Tools = tools }

                  match run (AiProvider.collect provider request CancellationToken.None) with
                  | [ Failed(InvalidRequest _) ] -> ()
                  | other -> failtestf "expected %s to be rejected but got %A" label other

              Expect.equal requests.Value 0 "invalid tools must be rejected before the request is sent"
          }

          test "does not retry or fall back when the plan usage limit is reached" {
              let attempts = ref 0

              use server =
                  new FakeHttpServer(fun context ->
                      attempts.Value <- attempts.Value + 1

                      respondStatus
                          429
                          """{"error":{"code":"subscription_sharing_usage_limit_exceeded","message":"The usage limit has been reached."}}"""
                          context)

              let config = configFor server
              let auth = ChatGptAuthClient(config, InMemoryTokenStore())

              let provider =
                  providerFor auth (sessionFor config (DateTimeOffset.UtcNow.AddHours 1.0)) 3

              let events =
                  run (AiProvider.collect provider (sampleRequest ()) CancellationToken.None)

              match events with
              | [ Failed(ProviderFailure("chatgpt-plan", "subscription_sharing_usage_limit_exceeded", message)) ] ->
                  Expect.stringContains message "Settings > Usage" "the user should be pointed at usage settings"
                  Expect.stringContains message ChatGptError.manageUsageUrl "the usage link should be included"
              | other -> failtestf "expected a usage limit failure but got %A" other

              Expect.equal attempts.Value 1 "usage limits must not be retried"
          }

          test "surfaces an ineligible account without retrying" {
              let attempts = ref 0

              use server =
                  new FakeHttpServer(fun context ->
                      attempts.Value <- attempts.Value + 1

                      respondStatus
                          403
                          """{"error":{"code":"subscription_sharing_user_not_eligible","message":"The account is not eligible."}}"""
                          context)

              let config = configFor server
              let auth = ChatGptAuthClient(config, InMemoryTokenStore())

              let provider =
                  providerFor auth (sessionFor config (DateTimeOffset.UtcNow.AddHours 1.0)) 3

              let events =
                  run (AiProvider.collect provider (sampleRequest ()) CancellationToken.None)

              match events with
              | [ Failed(ProviderFailure("chatgpt-plan", "subscription_sharing_user_not_eligible", message)) ] ->
                  Expect.stringContains message "not eligible" "the reason should be preserved"
              | other -> failtestf "expected an ineligible account failure but got %A" other

              Expect.equal attempts.Value 1 "ineligible accounts must not be retried"
          }

          test "retries usage-unavailable before streaming" {
              let attempts = ref 0

              use server =
                  new FakeHttpServer(fun context ->
                      attempts.Value <- attempts.Value + 1

                      if attempts.Value = 1 then
                          respondStatus
                              503
                              """{"error":{"code":"subscription_sharing_usage_unavailable","message":"Try later."}}"""
                              context
                      else
                          respondStream textChunks context)

              let config = configFor server
              let auth = ChatGptAuthClient(config, InMemoryTokenStore())

              let provider =
                  providerFor auth (sessionFor config (DateTimeOffset.UtcNow.AddHours 1.0)) 2

              let events =
                  run (AiProvider.collect provider (sampleRequest ()) CancellationToken.None)

              Expect.equal attempts.Value 2 "usage-unavailable should be retried once"
              Expect.equal events textEvents "the retried response should stream normally"
          }

          test "maps a response.failed usage limit event" {
              use server =
                  new FakeHttpServer(fun context ->
                      respondStream
                          [ sseChunk
                                """{"type":"response.failed","response":{"error":{"code":"subscription_sharing_usage_limit_exceeded","message":"Limit reached."}}}""" ]
                          context)

              let config = configFor server
              let auth = ChatGptAuthClient(config, InMemoryTokenStore())

              let provider =
                  providerFor auth (sessionFor config (DateTimeOffset.UtcNow.AddHours 1.0)) 1

              let events =
                  run (AiProvider.collect provider (sampleRequest ()) CancellationToken.None)

              match events with
              | [ Failed(ProviderFailure("chatgpt-plan", "subscription_sharing_usage_limit_exceeded", message)) ] ->
                  Expect.stringContains message "Settings > Usage" "the stream error should include the usage link"
              | other -> failtestf "expected a usage limit failure but got %A" other
          }

          test "a revoked session fails before the inference request" {
              let tokenRequests = ref 0
              let inferenceRequests = ref 0

              use server =
                  new FakeHttpServer(fun context ->
                      match context.Request.Url.AbsolutePath with
                      | "/api/accounts/oauth/token" ->
                          tokenRequests.Value <- tokenRequests.Value + 1

                          respondStatus
                              400
                              """{"error":"invalid_grant","error_description":"Refresh token revoked"}"""
                              context
                      | "/v1/responses" ->
                          inferenceRequests.Value <- inferenceRequests.Value + 1
                          respondStream textChunks context
                      | _ -> respondStatus 404 "{}" context)

              let config = configFor server
              let store = InMemoryTokenStore()
              let auth = ChatGptAuthClient(config, store)
              let session = sessionFor config (DateTimeOffset.UtcNow.AddMinutes 1.0)
              auth.SaveSession session |> requireOk
              let provider = providerFor auth session 2

              let events =
                  run (AiProvider.collect provider (sampleRequest ()) CancellationToken.None)

              Expect.equal
                  events
                  [ Failed(ProviderFailure("chatgpt-plan", "session_revoked", "Refresh token revoked")) ]
                  "a revoked session should surface a typed failure"

              Expect.equal tokenRequests.Value 1 "the refresh should be attempted once"
              Expect.equal inferenceRequests.Value 0 "revoked sessions must not send inference requests"
              Expect.equal (auth.LoadSession "client-test" |> requireOk) None "the revoked session should be deleted"
          }

          test "maps a truncated stream to a protocol error" {
              use server =
                  new FakeHttpServer(fun context ->
                      respondStream [ sseChunk """{"type":"response.output_text.delta","delta":"partial"}""" ] context)

              let config = configFor server
              let auth = ChatGptAuthClient(config, InMemoryTokenStore())

              let provider =
                  providerFor auth (sessionFor config (DateTimeOffset.UtcNow.AddHours 1.0)) 1

              let events =
                  run (AiProvider.collect provider (sampleRequest ()) CancellationToken.None)

              match events with
              | [ TextDelta "partial"; Failed(ProtocolError _) ] -> ()
              | other -> failtestf "expected a protocol error for the truncated stream but got %A" other
          }

          test "maps network failures to NetworkError" {
              let config =
                  { ChatGptAuthConfig.production with
                      AuthorizeEndpoint = Uri "http://127.0.0.1:1/api/accounts/authorize"
                      TokenEndpoint = Uri "http://127.0.0.1:1/api/accounts/oauth/token"
                      RevocationEndpoint = Uri "http://127.0.0.1:1/api/accounts/oauth/revoke"
                      ModelsEndpoint = Uri "http://127.0.0.1:1/v1/models"
                      ResponsesEndpoint = Uri(sprintf "http://127.0.0.1:%d/v1/responses" (freePort ()))
                      JwksEndpoint = None
                      ClientId = Some "client-test"
                      HostId = Some(HostId.create ())
                      RequireIdTokenSignature = false }

              let auth = ChatGptAuthClient(config, InMemoryTokenStore())

              let provider =
                  providerFor auth (sessionFor config (DateTimeOffset.UtcNow.AddHours 1.0)) 1

              let events =
                  run (AiProvider.collect provider (sampleRequest ()) CancellationToken.None)

              match events with
              | [ Failed(NetworkError _) ] -> ()
              | other -> failtestf "expected a network error but got %A" other
          } ]
