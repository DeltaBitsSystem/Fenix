module Fenix.Ai.Tests.ModelCatalogTests

open System
open System.Net.Http
open System.Threading
open System.Threading.Tasks
open Expecto
open Fenix.Ai
open Fenix.Ai.Tests.FakeServer

let private run (work: Task<'a>) =
    work.WaitAsync(TimeSpan.FromSeconds 15.0).GetAwaiter().GetResult()

let private providerFor (server: FakeHttpServer) =
    { ProviderSettings.create "openai" "OpenAI" with
        BaseUrl = Some server.BaseUrl
        ModelId = Some "manual-model"
        KeySource = KeySource.Environment
        EnvironmentVariable = Some "OPENAI_API_KEY" }

let tests =
    testList
        "ModelCatalog"
        [ test "parses model ids and tolerates missing and unknown fields" {
              let body =
                  """{"object":"list","data":[{"id":"gpt-a","name":"GPT A","owned_by":"openai","extra":true},{"id":"gpt-b"},{"name":"no id"},{"id":""}]}"""

              match ModelCatalog.parseModels body with
              | Error error -> failtestf "parsing should succeed: %A" error
              | Ok models ->
                  Expect.equal
                      (models |> List.map (fun model -> model.Id))
                      [ "gpt-a"; "gpt-b" ]
                      "ids should be parsed and invalid entries skipped"

                  Expect.equal (List.item 0 models).DisplayName (Some "GPT A") "the name should be used"
                  Expect.equal (List.item 0 models).OwnedBy (Some "openai") "the owner should be parsed"
                  Expect.equal (List.item 1 models).DisplayName None "a missing name should stay absent"
          }

          test "empty and data-less model responses produce an empty list" {
              Expect.equal (ModelCatalog.parseModels """{"data":[]}""") (Ok []) "an empty data array should parse"

              Expect.equal
                  (ModelCatalog.parseModels """{"object":"list"}""")
                  (Ok [])
                  "a missing data array should parse"
          }

          test "malformed model responses produce a protocol error" {
              match ModelCatalog.parseModels "{ this is not json" with
              | Error(ProtocolError message) ->
                  Expect.stringContains message "model list" "the error should identify the model list"
              | other -> failtestf "expected a protocol error but got %A" other
          }

          test "lists models from an OpenAI-compatible endpoint and caches until refresh" {
              let requests = ResizeArray<string>()
              let paths = ResizeArray<string>()

              use server =
                  new FakeHttpServer(fun context ->
                      paths.Add context.Request.Url.AbsolutePath
                      requests.Add(context.Request.Headers["Authorization"])
                      respondStatus 200 """{"data":[{"id":"gpt-a"},{"id":"gpt-b"}]}""" context)

              use http = new HttpClient()
              let catalog = ModelCatalog http
              let provider = providerFor server
              let ct = CancellationToken.None

              match run (catalog.FetchAsync(provider, ApiKey(Some "secret-key"), false, ct)) with
              | Ok(Models models) ->
                  Expect.equal
                      (models |> List.map (fun model -> model.Id))
                      [ "gpt-a"; "gpt-b" ]
                      "the model ids should be listed"
              | other -> failtestf "expected listed models but got %A" other

              Expect.equal (paths |> List.ofSeq) [ "/v1/models" ] "the models endpoint should be used"

              Expect.equal (requests |> List.ofSeq) [ "Bearer secret-key" ] "the key should be sent as a bearer token"

              match run (catalog.FetchAsync(provider, NoCredentials, false, ct)) with
              | Ok(Models models) -> Expect.hasLength models 2 "the cached models should be returned"
              | other -> failtestf "expected cached models but got %A" other

              Expect.hasLength requests 1 "a cache hit must not make another request"

              match run (catalog.FetchAsync(provider, ApiKey(Some "secret-key"), true, ct)) with
              | Ok(Models models) -> Expect.hasLength models 2 "the refreshed models should be returned"
              | other -> failtestf "expected refreshed models but got %A" other

              Expect.hasLength requests 2 "an explicit refresh should make one more request"

              Expect.equal
                  (catalog.Cached provider
                   |> Option.map (fun models -> models |> List.map (fun model -> model.Id)))
                  (Some [ "gpt-a"; "gpt-b" ])
                  "the cache should hold the refreshed list"
          }

          test "maps authentication and server errors" {
              use server =
                  new FakeHttpServer(fun context ->
                      match context.Request.Headers["Authorization"] with
                      | "Bearer bad-key" -> respondStatus 401 """{"error":{"message":"invalid key"}}""" context
                      | _ -> respondStatus 500 """{"error":{"message":"boom"}}""" context)

              use http = new HttpClient()
              let catalog = ModelCatalog http
              let provider = providerFor server
              let ct = CancellationToken.None

              match run (catalog.FetchAsync(provider, ApiKey(Some "bad-key"), false, ct)) with
              | Error(AuthenticationFailure message) ->
                  Expect.equal message "invalid key" "the auth error should be mapped"
              | other -> failtestf "expected an authentication failure but got %A" other

              match run (catalog.FetchAsync(provider, ApiKey(Some "good-key"), false, ct)) with
              | Error(ServerError message) -> Expect.equal message "boom" "the server error should be mapped"
              | other -> failtestf "expected a server error but got %A" other
          }

          test "a bounded timeout produces a network error" {
              use server =
                  new FakeHttpServer(fun context ->
                      Thread.Sleep 500
                      respondStatus 200 """{"data":[]}""" context)

              use http = new HttpClient()
              let catalog = ModelCatalog(http, { Timeout = TimeSpan.FromMilliseconds 50.0 })
              let provider = providerFor server

              match run (catalog.FetchAsync(provider, ApiKey None, false, CancellationToken.None)) with
              | Error(NetworkError message) ->
                  Expect.stringContains message "timed out" "the timeout should be reported"
              | other -> failtestf "expected a timeout error but got %A" other
          }

          test "caller cancellation stops the model request" {
              use server =
                  new FakeHttpServer(fun context ->
                      Thread.Sleep 500
                      respondStatus 200 """{"data":[]}""" context)

              use http = new HttpClient()
              let catalog = ModelCatalog http
              let provider = providerFor server
              use cts = new CancellationTokenSource()
              cts.CancelAfter 50
              let work = catalog.FetchAsync(provider, ApiKey None, false, cts.Token)

              Expect.throws (fun () -> run work |> ignore) "a canceled request should propagate cancellation"
          }

          test "Anthropic has no list endpoint and manual model ids remain available" {
              use http = new HttpClient()
              let catalog = ModelCatalog http

              let provider =
                  { ProviderSettings.create "anthropic" "Anthropic" with
                      BaseUrl = Some "https://api.anthropic.com"
                      ModelId = Some "claude-sonnet-4-5" }

              match run (catalog.FetchAsync(provider, NoCredentials, false, CancellationToken.None)) with
              | Ok(Unsupported message) ->
                  Expect.stringContains message "manually" "the result should direct the user to manual entry"
              | other -> failtestf "expected an unsupported result but got %A" other

              Expect.equal
                  (ModelCatalog.manualModel "claude-sonnet-4-5")
                  (Ok
                      { Id = "claude-sonnet-4-5"
                        DisplayName = None
                        OwnedBy = None })
                  "a manual model id should be accepted without a catalog"

              Expect.isTrue
                  (ModelCatalog.manualModel "  " |> Result.isError)
                  "an empty manual model id should be rejected"
          }

          test "ChatGPT plan discovery reuses ChatGptAuth and makes one request" {
              let paths = ResizeArray<string>()
              let authHeaders = ResizeArray<string>()

              use server =
                  new FakeHttpServer(fun context ->
                      paths.Add context.Request.Url.AbsolutePath
                      authHeaders.Add(context.Request.Headers["Authorization"])

                      respondStatus
                          200
                          """{"data":[{"id":"gpt-5","name":"GPT-5"},{"id":"hidden","visibility":"hidden"}]}"""
                          context)

              let config =
                  { ChatGptAuthConfig.production with
                      ModelsEndpoint = Uri(server.RootUrl + "/v1/models")
                      ClientId = Some "client-test"
                      HostId = Some(HostId.create ())
                      RequireIdTokenSignature = false }

              let session =
                  { ClientId = "client-test"
                    HostId = HostId.create ()
                    Subject = "user-42"
                    Email = None
                    Issuer = config.Issuer
                    Tokens =
                      { AccessToken = "plan-token"
                        RefreshToken = Some "refresh-token"
                        IdToken = None
                        TokenType = "Bearer"
                        Scopes = config.Scopes
                        ExpiresIn = 3600
                        AccessTokenExpiresAt = DateTimeOffset.UtcNow.AddHours 1.0
                        EarliestRefreshAt = None
                        SavedAt = DateTimeOffset.UtcNow } }

              let auth = ChatGptAuthClient(config, InMemoryTokenStore())
              use http = new HttpClient()
              let catalog = ModelCatalog http

              let provider =
                  { ProviderSettings.create "chatgpt-plan" "ChatGPT plan" with
                      BaseUrl = Some server.RootUrl }

              match run (catalog.FetchAsync(provider, PlanSession(auth, session), false, CancellationToken.None)) with
              | Ok(Models models) ->
                  Expect.equal
                      (models |> List.map (fun model -> model.Id))
                      [ "gpt-5" ]
                      "plan discovery should return the visible models"
              | other -> failtestf "expected plan models but got %A" other

              Expect.hasLength paths 1 "discovery should reuse the auth client and make exactly one request"

              Expect.equal (authHeaders |> List.ofSeq) [ "Bearer plan-token" ] "the plan access token should be used"

              match run (catalog.FetchAsync(provider, PlanSession(auth, session), false, CancellationToken.None)) with
              | Ok(Models models) -> Expect.hasLength models 1 "the cached plan models should be returned"
              | other -> failtestf "expected cached plan models but got %A" other

              Expect.hasLength paths 1 "a cache hit must not make another request"

              match run (catalog.FetchAsync(provider, PlanSession(auth, session), true, CancellationToken.None)) with
              | Ok(Models models) -> Expect.hasLength models 1 "the refreshed plan models should be returned"
              | other -> failtestf "expected refreshed plan models but got %A" other

              Expect.hasLength paths 2 "an explicit refresh should make one more request"
          } ]
