module Fenix.Ai.Tests.ChatGptAuthTests

open System
open System.IO
open System.Net.Http
open System.Security.Cryptography
open System.Text
open System.Text.Json
open System.Text.Json.Nodes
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

let private newRsa () =
    let rsa = RSA.Create()
    rsa.KeySize <- 2048
    rsa

let private encodePart (value: string) =
    value |> Encoding.UTF8.GetBytes |> Base64Url.encode

let private unsignedToken (claims: (string * JsonNode) list) =
    let header = JsonObject()
    header["alg"] <- JsonValue.Create "RS256"
    header["typ"] <- JsonValue.Create "JWT"
    let payload = JsonObject()

    for name, value in claims do
        payload[name] <- value

    encodePart (header.ToJsonString())
    + "."
    + encodePart (payload.ToJsonString())
    + "."
    + Base64Url.encode [| 0uy |]

let private signedToken
    (rsa: RSA)
    (issuer: string)
    (audience: string)
    (subject: string)
    (email: string option)
    (nonce: string)
    (expiresAt: DateTimeOffset)
    =
    let header = JsonObject()
    header["alg"] <- JsonValue.Create "RS256"
    header["kid"] <- JsonValue.Create "test-key"
    header["typ"] <- JsonValue.Create "JWT"

    let payload = JsonObject()
    payload["iss"] <- JsonValue.Create issuer
    payload["sub"] <- JsonValue.Create subject
    payload["aud"] <- JsonValue.Create audience
    payload["exp"] <- JsonValue.Create(expiresAt.ToUnixTimeSeconds())
    payload["iat"] <- JsonValue.Create(DateTimeOffset.UtcNow.ToUnixTimeSeconds())
    payload["nonce"] <- JsonValue.Create nonce

    match email with
    | Some value -> payload["email"] <- JsonValue.Create value
    | None -> ()

    let signingInput =
        encodePart (header.ToJsonString()) + "." + encodePart (payload.ToJsonString())

    let signature =
        rsa.SignData(Encoding.ASCII.GetBytes signingInput, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1)

    signingInput + "." + Base64Url.encode signature

let private jwksJson (rsa: RSA) =
    let parameters = rsa.ExportParameters false
    let key = JsonObject()
    key["kty"] <- JsonValue.Create "RSA"
    key["kid"] <- JsonValue.Create "test-key"
    key["alg"] <- JsonValue.Create "RS256"
    key["use"] <- JsonValue.Create "sig"
    key["n"] <- JsonValue.Create(Base64Url.encode parameters.Modulus)
    key["e"] <- JsonValue.Create(Base64Url.encode parameters.Exponent)
    let keys = JsonArray()
    keys.Add key
    let root = JsonObject()
    root["keys"] <- keys
    root.ToJsonString()

let private tokenJson
    (accessToken: string option)
    (refreshToken: string option)
    (idToken: string option)
    (scope: string)
    =
    let root = JsonObject()

    match accessToken with
    | Some value -> root["access_token"] <- JsonValue.Create value
    | None -> ()

    match refreshToken with
    | Some value -> root["refresh_token"] <- JsonValue.Create value
    | None -> ()

    match idToken with
    | Some value -> root["id_token"] <- JsonValue.Create value
    | None -> ()

    root["token_type"] <- JsonValue.Create "Bearer"
    root["expires_in"] <- JsonValue.Create 3600
    root["scope"] <- JsonValue.Create scope
    root.ToJsonString()

let private configFor (server: FakeHttpServer) =
    { ChatGptAuthConfig.production with
        AuthorizeEndpoint = Uri(server.RootUrl + "/api/accounts/authorize")
        TokenEndpoint = Uri(server.RootUrl + "/api/accounts/oauth/token")
        RevocationEndpoint = Uri(server.RootUrl + "/api/accounts/oauth/revoke")
        ModelsEndpoint = Uri(server.RootUrl + "/v1/models")
        ResponsesEndpoint = Uri(server.RootUrl + "/v1/responses")
        JwksEndpoint = Some(Uri(server.RootUrl + "/.well-known/jwks.json"))
        ClientId = Some "client-test" }

let private sessionFor (config: ChatGptAuthConfig) (expiresAt: DateTimeOffset) =
    { ClientId = "client-test"
      HostId = HostId.create ()
      Subject = "user-42"
      Email = Some "plus@example.com"
      Issuer = config.Issuer
      Tokens =
        { AccessToken = "access-old"
          RefreshToken = Some "refresh-old"
          IdToken = Some "id-old"
          TokenType = "Bearer"
          Scopes = config.Scopes
          ExpiresIn = 3600
          AccessTokenExpiresAt = expiresAt
          EarliestRefreshAt = None
          SavedAt = DateTimeOffset.UtcNow } }

let private startSignIn (auth: ChatGptAuthClient) =
    match auth.StartSignIn() with
    | Ok start -> start
    | Error error -> failtestf "sign-in failed: %A" error

let private grantFrom (start: SignInStart) (query: string) =
    let callback =
        start.Pending.RedirectUri
        + "?state="
        + Uri.EscapeDataString start.Pending.State
        + query

    match SignIn.handleCallback start.Pending callback with
    | Ok grant -> grant
    | Error error -> failtestf "callback failed: %A" error

type private FailingTokenStore() =
    interface ITokenStore with
        member _.Save(_, _) = Error "keyring unavailable"
        member _.Load _ = Error "keyring unavailable"
        member _.Delete _ = Error "keyring unavailable"

let private tokenStoreTests =
    testList
        "TokenStore"
        [ test "in-memory store round-trips and deletes values" {
              let store = InMemoryTokenStore()
              let tokens = store :> ITokenStore
              Expect.equal (tokens.Save("client", "payload")) (Ok()) "saving should succeed"
              Expect.equal (tokens.Load "client") (Ok(Some "payload")) "loading should return the saved value"
              Expect.equal store.Count 1 "the value should be counted"
              Expect.equal (tokens.Delete "client") (Ok()) "deleting should succeed"
              Expect.equal (tokens.Load "client") (Ok None) "the deleted value should be gone"
              Expect.equal store.Count 0 "the store should be empty"
          }

          test "file store writes owner-only credentials atomically" {
              let directory =
                  Path.Combine(Path.GetTempPath(), "fenix-ai-tests-" + Guid.NewGuid().ToString("N"))

              try
                  let store = FileTokenStore(directory) :> ITokenStore
                  Expect.equal (store.Save("client", "payload")) (Ok()) "saving should succeed"
                  Expect.equal (store.Load "client") (Ok(Some "payload")) "loading should return the value"

                  let file = Directory.GetFiles directory |> Array.exactlyOne

                  if not (OperatingSystem.IsWindows()) then
                      Expect.equal
                          (File.GetUnixFileMode file)
                          (UnixFileMode.UserRead ||| UnixFileMode.UserWrite)
                          "the credential file should be owner read/write only"

                  Expect.equal (store.Save("client", "replacement")) (Ok()) "overwriting should succeed"
                  Expect.equal (store.Load "client") (Ok(Some "replacement")) "the new value should replace the old one"
                  Expect.equal (store.Delete "client") (Ok()) "deleting should succeed"
                  Expect.equal (store.Load "client") (Ok None) "the deleted value should be gone"
              finally
                  if Directory.Exists directory then
                      Directory.Delete(directory, true)
          }

          test "file store applies the protection function before writing" {
              let directory =
                  Path.Combine(Path.GetTempPath(), "fenix-ai-tests-" + Guid.NewGuid().ToString("N"))

              try
                  let reverse (bytes: byte[]) = Array.rev bytes
                  let store = FileTokenStore(directory, reverse, reverse) :> ITokenStore
                  Expect.equal (store.Save("client", "secret-value")) (Ok()) "saving should succeed"
                  Expect.equal (store.Load "client") (Ok(Some "secret-value")) "loading should unprotect the value"

                  let file = Directory.GetFiles directory |> Array.exactlyOne

                  let raw = File.ReadAllText file
                  Expect.isFalse (raw.Contains("secret-value")) "the raw file should not contain the plaintext"
              finally
                  if Directory.Exists directory then
                      Directory.Delete(directory, true)
          }

          test "create honors the explicit directory and disables the keyring" {
              let directory =
                  Path.Combine(Path.GetTempPath(), "fenix-ai-tests-" + Guid.NewGuid().ToString("N"))

              try
                  let store =
                      TokenStore.create
                          { TokenStore.Options.defaults with
                              Directory = Some directory
                              AllowKeyring = false
                              AllowFileFallback = true }

                  Expect.equal (store.Save("client", "payload")) (Ok()) "saving should succeed"
                  Expect.equal (store.Load "client") (Ok(Some "payload")) "loading should return the value"
                  Expect.isTrue (Directory.Exists directory) "the configured directory should be created"
              finally
                  if Directory.Exists directory then
                      Directory.Delete(directory, true)
          }

          test "a failing store surfaces TokenStoreFailure" {
              let auth = ChatGptAuthClient(ChatGptAuthConfig.production, FailingTokenStore())

              match auth.StartSignIn() with
              | Error(TokenStoreFailure "keyring unavailable") -> ()
              | other -> failtestf "expected a token store failure but got %A" other

              match auth.LoadSession "client" with
              | Error(TokenStoreFailure "keyring unavailable") -> ()
              | other -> failtestf "expected a token store failure but got %A" other
          } ]

let private identityTests =
    testList
        "Identity"
        [ test "host identifiers are persisted as UUIDv4 URNs" {
              let value = HostId.create ()
              Expect.isTrue (HostId.isValid value) "a generated host id should be valid"
              Expect.stringContains value "urn:uuid:" "the host id should be a UUID URN"

              match Guid.TryParse(value.Substring "urn:uuid:".Length) with
              | true, guid ->
                  Expect.equal
                      (guid.ToString "D")
                      (value.Substring "urn:uuid:".Length)
                      "the URN should contain a canonical UUID"
              | _ -> failtest "the host id should contain a parseable UUID"

              Expect.isTrue
                  (HostId.isValid "urn:ietf:params:oauth:jwk-thumbprint:sha-256:abc")
                  "JWK thumbprint URIs should be accepted"

              Expect.isTrue (HostId.isValid "did:key:z6Mk") "did:key identifiers should be accepted"
              Expect.isFalse (HostId.isValid "urn:uuid:not-a-guid") "invalid UUIDs should be rejected"
              Expect.isFalse (HostId.isValid "") "empty host ids should be rejected"
          }

          test "PKCE uses S256 and a valid verifier" {
              let pkce = Pkce.create ()
              Expect.equal pkce.Method "S256" "the PKCE method should be S256"
              Expect.equal pkce.Challenge (Pkce.challengeFor pkce.Verifier) "the challenge should hash the verifier"
              Expect.isTrue (Pkce.isValidVerifier pkce.Verifier) "the generated verifier should be valid"
              Expect.isFalse (Pkce.isValidVerifier "short") "short verifiers should be rejected"
              Expect.isFalse (Pkce.isValidVerifier (String('a', 129))) "overlong verifiers should be rejected"

              Expect.equal
                  (Base64Url.encode (Base64Url.decode pkce.Verifier))
                  pkce.Verifier
                  "base64url should round-trip"
          }

          test "sign-in persists the host id across attempts" {
              let store = InMemoryTokenStore()
              let auth = ChatGptAuthClient(ChatGptAuthConfig.production, store)
              let first = startSignIn auth
              let second = startSignIn auth
              Expect.equal first.Pending.HostId second.Pending.HostId "the host id should be reused"

              Expect.equal
                  ((store :> ITokenStore).Load "__fenix_agent_host_id__")
                  (Ok(Some first.Pending.HostId))
                  "the host id should be stored"
          }

          test "configuration validation rejects unsafe settings" {
              match ChatGptAuthConfig.validate ChatGptAuthConfig.production with
              | Ok() -> ()
              | Error error -> failtestf "the production configuration should be valid but got %A" error

              let invalidRedirect =
                  { ChatGptAuthConfig.production with
                      RedirectUri = Uri("/auth/callback", UriKind.Relative) }

              match ChatGptAuthConfig.validate invalidRedirect with
              | Error(InvalidConfiguration _) -> ()
              | other -> failtestf "a relative redirect should be invalid but got %A" other

              let missingPlanScope =
                  { ChatGptAuthConfig.production with
                      Scopes = [ "openid"; "offline_access" ] }

              match ChatGptAuthConfig.validate missingPlanScope with
              | Error(InvalidConfiguration _) -> ()
              | other -> failtestf "a missing plan scope should be invalid but got %A" other

              let missingOffline =
                  { ChatGptAuthConfig.production with
                      Scopes = [ "openid"; "chatgpt.tokens.use.direct" ] }

              match ChatGptAuthConfig.validate missingOffline with
              | Error(InvalidConfiguration _) -> ()
              | other -> failtestf "a missing offline scope should be invalid but got %A" other
          }

          test "the authorization URL matches the official sign-in flow" {
              let auth =
                  ChatGptAuthClient(
                      { ChatGptAuthConfig.production with
                          HostId = Some(HostId.create ()) },
                      InMemoryTokenStore()
                  )

              let start = startSignIn auth
              let url = start.AuthorizationUrl
              Expect.isTrue start.Pending.IsRegistration "a missing client id should start dynamic registration"

              Expect.stringContains
                  url
                  "client_id=dynamic_agent_client"
                  "dynamic registration should use the reserved client id"

              Expect.stringContains url "agent_name_hint=Fenix" "the agent name hint should be sent"

              Expect.stringContains
                  url
                  ("ext_agent_host_id=" + Uri.EscapeDataString start.Pending.HostId)
                  "the host id should be sent"

              Expect.stringContains url "response_type=code" "the code flow should be requested"
              Expect.stringContains url "code_challenge_method=S256" "PKCE S256 should be used"
              Expect.stringContains url "chatgpt.tokens.use.direct" "the plan scope should be requested"
              Expect.stringContains url "offline_access" "refresh tokens should be requested"
              Expect.stringContains url "resource=https%3A%2F%2Fapi.openai.com%2Fv1" "the API resource should be sent"
              Expect.stringContains url "state=" "state should be sent"
              Expect.stringContains url "nonce=" "nonce should be sent"
          } ]

let private callbackTests =
    testList
        "Callback"
        [ test "a valid dynamic registration callback yields a grant" {
              let start =
                  match SignIn.beginSignIn ChatGptAuthConfig.production (HostId.create ()) DateTimeOffset.UtcNow with
                  | Ok value -> value
                  | Error error -> failtestf "sign-in failed: %A" error

              let grant =
                  grantFrom
                      start
                      "&code=code-123&client_id=client-issued&scope=openid+offline_access+chatgpt.tokens.use.direct"

              Expect.equal grant.Code "code-123" "the code should be extracted"
              Expect.equal grant.ClientId "client-issued" "the issued client id should be used"
              Expect.equal grant.CodeVerifier start.Pending.CodeVerifier "the PKCE verifier should be retained"
              Expect.equal grant.RedirectUri start.Pending.RedirectUri "the redirect URI should be retained"
              Expect.equal grant.Nonce start.Pending.Nonce "the nonce should be retained"
              Expect.equal grant.HostId start.Pending.HostId "the host id should be retained"
              Expect.isTrue grant.IsRegistration "the grant should be marked as registration"

              Expect.sequenceEqual
                  grant.Scopes
                  [ "openid"; "offline_access"; "chatgpt.tokens.use.direct" ]
                  "the granted scopes should be parsed"
          }

          test "a mismatched state is rejected" {
              let start =
                  match SignIn.beginSignIn ChatGptAuthConfig.production (HostId.create ()) DateTimeOffset.UtcNow with
                  | Ok value -> value
                  | Error error -> failtestf "sign-in failed: %A" error

              let callback = start.Pending.RedirectUri + "?state=wrong&code=code-123"

              match SignIn.handleCallback start.Pending callback with
              | Error(StateMismatch _) -> ()
              | other -> failtestf "expected a state mismatch but got %A" other
          }

          test "a missing state is rejected" {
              let start =
                  match SignIn.beginSignIn ChatGptAuthConfig.production (HostId.create ()) DateTimeOffset.UtcNow with
                  | Ok value -> value
                  | Error error -> failtestf "sign-in failed: %A" error

              let callback = start.Pending.RedirectUri + "?code=code-123"

              match SignIn.handleCallback start.Pending callback with
              | Error(StateMismatch _) -> ()
              | other -> failtestf "expected a state mismatch but got %A" other
          }

          test "a declined authorization is rejected" {
              let start =
                  match SignIn.beginSignIn ChatGptAuthConfig.production (HostId.create ()) DateTimeOffset.UtcNow with
                  | Ok value -> value
                  | Error error -> failtestf "sign-in failed: %A" error

              let callback =
                  start.Pending.RedirectUri
                  + "?error=access_denied&error_description=User+declined&state="
                  + Uri.EscapeDataString start.Pending.State

              match SignIn.handleCallback start.Pending callback with
              | Error(AuthorizationDeclined message) ->
                  Expect.stringContains message "User declined" "the decline reason should be preserved"
              | other -> failtestf "expected a declined authorization but got %A" other
          }

          test "a declined callback still requires a matching state" {
              let start =
                  match SignIn.beginSignIn ChatGptAuthConfig.production (HostId.create ()) DateTimeOffset.UtcNow with
                  | Ok value -> value
                  | Error error -> failtestf "sign-in failed: %A" error

              let callback = start.Pending.RedirectUri + "?error=access_denied&state=wrong"

              match SignIn.handleCallback start.Pending callback with
              | Error(StateMismatch _) -> ()
              | other -> failtestf "expected a state mismatch but got %A" other
          }

          test "a missing code is rejected" {
              let start =
                  match SignIn.beginSignIn ChatGptAuthConfig.production (HostId.create ()) DateTimeOffset.UtcNow with
                  | Ok value -> value
                  | Error error -> failtestf "sign-in failed: %A" error

              let callback =
                  start.Pending.RedirectUri + "?state=" + Uri.EscapeDataString start.Pending.State

              match SignIn.handleCallback start.Pending callback with
              | Error(InvalidCallback _) -> ()
              | other -> failtestf "expected an invalid callback but got %A" other
          }

          test "a registration callback without a client id is rejected" {
              let start =
                  match SignIn.beginSignIn ChatGptAuthConfig.production (HostId.create ()) DateTimeOffset.UtcNow with
                  | Ok value -> value
                  | Error error -> failtestf "sign-in failed: %A" error

              let callback =
                  start.Pending.RedirectUri
                  + "?state="
                  + Uri.EscapeDataString start.Pending.State
                  + "&code=code-123"

              match SignIn.handleCallback start.Pending callback with
              | Error(RegistrationIncomplete _) -> ()
              | other -> failtestf "expected incomplete registration but got %A" other
          }

          test "a callback for another client is rejected" {
              let start =
                  match
                      SignIn.beginSignIn
                          { ChatGptAuthConfig.production with
                              ClientId = Some "client-selected" }
                          (HostId.create ())
                          DateTimeOffset.UtcNow
                  with
                  | Ok value -> value
                  | Error error -> failtestf "sign-in failed: %A" error

              let callback =
                  start.Pending.RedirectUri
                  + "?state="
                  + Uri.EscapeDataString start.Pending.State
                  + "&code=code-123&client_id=client-other"

              match SignIn.handleCallback start.Pending callback with
              | Error(ClientMismatch _) -> ()
              | other -> failtestf "expected a client mismatch but got %A" other
          } ]

let private exchangeTests =
    testList
        "Token exchange"
        [ test "exchanges a code, validates the ID token and persists the session" {
              use rsa = newRsa ()
              let now = DateTimeOffset.UtcNow
              let bodies = ResizeArray<string>()
              let mutable idToken = ""

              use server =
                  new FakeHttpServer(fun context ->
                      match context.Request.Url.AbsolutePath with
                      | "/.well-known/jwks.json" -> respondStatus 200 (jwksJson rsa) context
                      | "/api/accounts/oauth/token" ->
                          bodies.Add(readBody context)

                          respondStatus
                              200
                              (tokenJson
                                  (Some "access-new")
                                  (Some "refresh-new")
                                  (Some idToken)
                                  "openid profile email offline_access chatgpt.tokens.use.direct")
                              context
                      | _ -> respondStatus 404 "{}" context)

              let config = configFor server
              let store = InMemoryTokenStore()
              let auth = ChatGptAuthClient(config, store, clock = (fun () -> now))
              let start = startSignIn auth

              idToken <-
                  signedToken
                      rsa
                      config.Issuer
                      "client-test"
                      "user-42"
                      (Some "plus@example.com")
                      start.Pending.Nonce
                      (now.AddMinutes 10.0)

              let grant = grantFrom start "&code=code-123"

              let session =
                  run (auth.ExchangeCodeAsync(grant, CancellationToken.None)) |> requireOk

              Expect.equal session.ClientId "client-test" "the client id should be retained"
              Expect.equal session.HostId start.Pending.HostId "the host id should be retained"
              Expect.equal session.Subject "user-42" "the subject should come from the ID token"
              Expect.equal session.Email (Some "plus@example.com") "the email should come from the ID token"
              Expect.equal session.Issuer config.Issuer "the issuer should come from the ID token"
              Expect.equal session.Tokens.AccessToken "access-new" "the access token should be stored"
              Expect.equal session.Tokens.RefreshToken (Some "refresh-new") "the refresh token should be stored"
              Expect.equal session.Tokens.IdToken (Some idToken) "the ID token should be stored"

              Expect.isTrue
                  (session.Tokens.Scopes |> List.contains "chatgpt.tokens.use.direct")
                  "the plan scope should be granted"

              let form = Seq.exactlyOne bodies

              Expect.equal
                  (UriQuery.tryValue "grant_type" form)
                  (Some "authorization_code")
                  "the code grant should be sent"

              Expect.equal (UriQuery.tryValue "client_id" form) (Some "client-test") "the client id should be sent"
              Expect.equal (UriQuery.tryValue "code" form) (Some "code-123") "the code should be sent"

              Expect.equal
                  (UriQuery.tryValue "code_verifier" form)
                  (Some start.Pending.CodeVerifier)
                  "the PKCE verifier should be sent"

              Expect.equal
                  (UriQuery.tryValue "redirect_uri" form)
                  (Some start.Pending.RedirectUri)
                  "the redirect URI should be sent"

              Expect.equal (UriQuery.tryValue "resource" form) (Some config.Resource) "the resource should be sent"

              let stored = auth.LoadSession "client-test" |> requireOk
              Expect.isSome stored "the session should be persisted"
          }

          test "rejects a token response without the plan scope" {
              use server =
                  new FakeHttpServer(fun context ->
                      match context.Request.Url.AbsolutePath with
                      | "/api/accounts/oauth/token" ->
                          respondStatus
                              200
                              (tokenJson
                                  (Some "access-new")
                                  (Some "refresh-new")
                                  None
                                  "openid profile email offline_access")
                              context
                      | _ -> respondStatus 404 "{}" context)

              let config = configFor server
              let store = InMemoryTokenStore()
              let auth = ChatGptAuthClient(config, store)
              let start = startSignIn auth
              let grant = grantFrom start "&code=code-123"

              match run (auth.ExchangeCodeAsync(grant, CancellationToken.None)) with
              | Error(ScopeNotGranted scopes) ->
                  Expect.sequenceEqual scopes [ "chatgpt.tokens.use.direct" ] "the missing scope should be reported"
              | other -> failtestf "expected a scope failure but got %A" other

              Expect.equal (auth.LoadSession "client-test" |> requireOk) None "no session should be stored"
          }

          test "rejects a token response without an ID token" {
              use server =
                  new FakeHttpServer(fun context ->
                      match context.Request.Url.AbsolutePath with
                      | "/api/accounts/oauth/token" ->
                          respondStatus
                              200
                              (tokenJson
                                  (Some "access-new")
                                  (Some "refresh-new")
                                  None
                                  "openid offline_access chatgpt.tokens.use.direct")
                              context
                      | _ -> respondStatus 404 "{}" context)

              let auth = ChatGptAuthClient(configFor server, InMemoryTokenStore())
              let start = startSignIn auth
              let grant = grantFrom start "&code=code-123"

              match run (auth.ExchangeCodeAsync(grant, CancellationToken.None)) with
              | Error(InvalidTokenResponse message) ->
                  Expect.stringContains message "ID token" "the missing ID token should be reported"
              | other -> failtestf "expected an invalid token response but got %A" other
          }

          test "a rejected authorization code does not create a session" {
              use server =
                  new FakeHttpServer(fun context ->
                      match context.Request.Url.AbsolutePath with
                      | "/api/accounts/oauth/token" ->
                          respondStatus
                              400
                              """{"error":"invalid_grant","error_description":"The code expired."}"""
                              context
                      | _ -> respondStatus 404 "{}" context)

              let config = configFor server
              let auth = ChatGptAuthClient(config, InMemoryTokenStore())
              let start = startSignIn auth
              let grant = grantFrom start "&code=code-123"

              match run (auth.ExchangeCodeAsync(grant, CancellationToken.None)) with
              | Error(InvalidTokenResponse message) ->
                  Expect.stringContains message "code expired" "the token endpoint reason should be preserved"
              | other -> failtestf "expected a rejected code but got %A" other

              Expect.equal (auth.LoadSession "client-test" |> requireOk) None "no session should be stored"
          }

          test "rejects an ID token signed by another key" {
              use signingKey = newRsa ()
              use wrongKey = newRsa ()
              let now = DateTimeOffset.UtcNow
              let mutable idToken = ""

              use server =
                  new FakeHttpServer(fun context ->
                      match context.Request.Url.AbsolutePath with
                      | "/.well-known/jwks.json" -> respondStatus 200 (jwksJson signingKey) context
                      | "/api/accounts/oauth/token" ->
                          respondStatus
                              200
                              (tokenJson
                                  (Some "access-new")
                                  (Some "refresh-new")
                                  (Some idToken)
                                  "openid offline_access chatgpt.tokens.use.direct")
                              context
                      | _ -> respondStatus 404 "{}" context)

              let config = configFor server
              let auth = ChatGptAuthClient(config, InMemoryTokenStore(), clock = (fun () -> now))
              let start = startSignIn auth

              idToken <-
                  signedToken
                      wrongKey
                      config.Issuer
                      "client-test"
                      "user-42"
                      None
                      start.Pending.Nonce
                      (now.AddMinutes 10.0)

              let grant = grantFrom start "&code=code-123"

              match run (auth.ExchangeCodeAsync(grant, CancellationToken.None)) with
              | Error(InvalidIdToken message) ->
                  Expect.stringContains message "signature" "the signature failure should be reported"
              | other -> failtestf "expected an invalid ID token but got %A" other

              Expect.equal (auth.LoadSession "client-test" |> requireOk) None "no session should be stored"
          } ]

let private claimTests =
    testList
        "ID token claims"
        [ test "accepts matching issuer, audience, nonce and expiry" {
              let now = DateTimeOffset.UtcNow

              let token =
                  unsignedToken
                      [ "iss", JsonValue.Create "https://auth.openai.com"
                        "sub", JsonValue.Create "user-42"
                        "aud", JsonValue.Create "client-test"
                        "exp", JsonValue.Create(now.AddMinutes(5.0).ToUnixTimeSeconds())
                        "nonce", JsonValue.Create "nonce-1" ]

              let decoded = Jwt.decode token |> requireOk

              match Jwt.validateClaims "https://auth.openai.com" "client-test" "nonce-1" now decoded.Claims with
              | Ok identity ->
                  Expect.equal identity.Subject "user-42" "the subject should be extracted"
                  Expect.equal identity.Issuer "https://auth.openai.com" "the issuer should be extracted"
              | Error error -> failtestf "expected valid claims but got %A" error
          }

          test "rejects mismatched, expired and incomplete claims" {
              let now = DateTimeOffset.UtcNow

              let validate claims =
                  Jwt.validateClaims "https://auth.openai.com" "client-test" "nonce-1" now claims

              let claimsWith (overrides: (string * JsonNode) list) =
                  let baseClaims: (string * JsonNode) list =
                      [ "iss", JsonValue.Create "https://auth.openai.com"
                        "sub", JsonValue.Create "user-42"
                        "aud", JsonValue.Create "client-test"
                        "exp", JsonValue.Create(now.AddMinutes(5.0).ToUnixTimeSeconds())
                        "nonce", JsonValue.Create "nonce-1" ]

                  let merged =
                      (baseClaims
                       |> List.filter (fun (name, _) -> overrides |> List.exists (fun (key, _) -> key = name) |> not))
                      @ overrides

                  Jwt.decode (unsignedToken merged)
                  |> requireOk
                  |> fun decoded -> decoded.Claims

              match validate (claimsWith [ "iss", JsonValue.Create "https://example.com" ]) with
              | Error(InvalidIdToken message) ->
                  Expect.stringContains message "issuer" "the issuer mismatch should be reported"
              | other -> failtestf "expected an issuer failure but got %A" other

              match validate (claimsWith [ "aud", JsonValue.Create "other-client" ]) with
              | Error(InvalidIdToken message) ->
                  Expect.stringContains message "audience" "the audience mismatch should be reported"
              | other -> failtestf "expected an audience failure but got %A" other

              match validate (claimsWith [ "exp", JsonValue.Create(now.AddMinutes(-1.0).ToUnixTimeSeconds()) ]) with
              | Error(InvalidIdToken message) -> Expect.stringContains message "expired" "the expiry should be reported"
              | other -> failtestf "expected an expiry failure but got %A" other

              match validate (claimsWith [ "nonce", JsonValue.Create "other-nonce" ]) with
              | Error(InvalidIdToken message) ->
                  Expect.stringContains message "nonce" "the nonce mismatch should be reported"
              | other -> failtestf "expected a nonce failure but got %A" other

              let withoutSubject =
                  Jwt.decode (
                      unsignedToken
                          [ "iss", JsonValue.Create "https://auth.openai.com"
                            "aud", JsonValue.Create "client-test"
                            "exp", JsonValue.Create(now.AddMinutes(5.0).ToUnixTimeSeconds())
                            "nonce", JsonValue.Create "nonce-1" ]
                  )
                  |> requireOk

              match validate withoutSubject.Claims with
              | Error(InvalidIdToken _) -> ()
              | other -> failtestf "expected an incomplete claim failure but got %A" other
          }

          test "rejects a malformed JWT" {
              match Jwt.decode "not-a-jwt" with
              | Error(InvalidIdToken _) -> ()
              | other -> failtestf "expected an invalid ID token but got %A" other
          }

          test "verifies signatures against the JWKS key set" {
              use rsa = newRsa ()
              use other = newRsa ()
              let now = DateTimeOffset.UtcNow

              let claims =
                  signedToken rsa "https://auth.openai.com" "client-test" "user-42" None "nonce-1" (now.AddMinutes 5.0)

              let decoded = Jwt.decode claims |> requireOk
              let keys = Jwt.parseJwks (jwksJson rsa) |> requireOk
              Expect.isTrue (Jwt.verifyWithJwks keys decoded) "the matching key should verify the token"

              let foreign =
                  signedToken
                      other
                      "https://auth.openai.com"
                      "client-test"
                      "user-42"
                      None
                      "nonce-1"
                      (now.AddMinutes 5.0)

              Expect.isFalse
                  (Jwt.verifyWithJwks keys (Jwt.decode foreign |> requireOk))
                  "a foreign key should not verify"
          } ]

let private refreshTests =
    testList
        "Refresh and sign-out"
        [ test "refreshes an expiring session, rotates the refresh token and persists it" {
              let now = DateTimeOffset.UtcNow
              let bodies = ResizeArray<string>()
              let mutable response = ""

              use server =
                  new FakeHttpServer(fun context ->
                      match context.Request.Url.AbsolutePath with
                      | "/api/accounts/oauth/token" ->
                          bodies.Add(readBody context)
                          respondStatus 200 response context
                      | _ -> respondStatus 404 "{}" context)

              let config = configFor server
              let store = InMemoryTokenStore()
              let auth = ChatGptAuthClient(config, store, clock = (fun () -> now))
              let session = sessionFor config (now.AddMinutes 1.0)
              auth.SaveSession session |> requireOk

              response <-
                  tokenJson
                      (Some "access-new")
                      (Some "refresh-new")
                      (Some "id-new")
                      "openid offline_access chatgpt.tokens.use.direct"

              let refreshed =
                  run (auth.EnsureFreshAsync(session, CancellationToken.None)) |> requireOk

              Expect.equal refreshed.Tokens.AccessToken "access-new" "the access token should be replaced"
              Expect.equal refreshed.Tokens.RefreshToken (Some "refresh-new") "the refresh token should rotate"
              Expect.equal refreshed.Tokens.IdToken (Some "id-new") "the ID token should be replaced"

              let form = Seq.exactlyOne bodies

              Expect.equal
                  (UriQuery.tryValue "grant_type" form)
                  (Some "refresh_token")
                  "the refresh grant should be sent"

              Expect.equal (UriQuery.tryValue "client_id" form) (Some "client-test") "the client id should be sent"

              Expect.equal
                  (UriQuery.tryValue "refresh_token" form)
                  (Some "refresh-old")
                  "the refresh token should be sent"

              Expect.equal (UriQuery.tryValue "resource" form) (Some config.Resource) "the resource should be sent"

              let stored = auth.LoadSession "client-test" |> requireOk

              match stored with
              | Some value ->
                  Expect.equal value.Tokens.AccessToken "access-new" "the refreshed session should be persisted"
              | None -> failtest "the refreshed session should be stored"

              let fresh = sessionFor config (now.AddHours 1.0)

              let unchanged =
                  run (auth.EnsureFreshAsync(fresh, CancellationToken.None)) |> requireOk

              Expect.equal unchanged.Tokens.AccessToken "access-old" "a fresh session should not be refreshed"
              Expect.equal bodies.Count 1 "a fresh session should not contact the token endpoint"
          }

          test "a failed refresh revokes the session and deletes it" {
              use server =
                  new FakeHttpServer(fun context ->
                      match context.Request.Url.AbsolutePath with
                      | "/api/accounts/oauth/token" ->
                          respondStatus
                              400
                              """{"error":"invalid_grant","error_description":"Refresh token revoked"}"""
                              context
                      | _ -> respondStatus 404 "{}" context)

              let config = configFor server
              let store = InMemoryTokenStore()
              let auth = ChatGptAuthClient(config, store)
              let session = sessionFor config (DateTimeOffset.UtcNow.AddMinutes 1.0)
              auth.SaveSession session |> requireOk

              match run (auth.RefreshAsync(session, CancellationToken.None)) with
              | Error(SessionRevoked message) ->
                  Expect.stringContains message "revoked" "the revocation reason should be preserved"
              | other -> failtestf "expected a revoked session but got %A" other

              Expect.equal (auth.LoadSession "client-test" |> requireOk) None "the revoked session should be deleted"

              match ChatGptError.toAiError (SessionRevoked "revoked") with
              | ProviderFailure("chatgpt-plan", "session_revoked", _) -> ()
              | other -> failtestf "expected a typed provider failure but got %A" other
          }

          test "a session without a refresh token is revoked" {
              let config = ChatGptAuthConfig.production
              let store = InMemoryTokenStore()
              let auth = ChatGptAuthClient(config, store)

              let session =
                  let baseSession = sessionFor config (DateTimeOffset.UtcNow.AddMinutes 1.0)

                  { baseSession with
                      Tokens =
                          { baseSession.Tokens with
                              RefreshToken = None } }

              auth.SaveSession session |> requireOk

              match run (auth.RefreshAsync(session, CancellationToken.None)) with
              | Error(SessionRevoked _) -> ()
              | other -> failtestf "expected a revoked session but got %A" other

              Expect.equal (auth.LoadSession "client-test" |> requireOk) None "the session should be deleted"
          }

          test "sign-out revokes the refresh token and deletes the session" {
              let bodies = ResizeArray<string>()

              use server =
                  new FakeHttpServer(fun context ->
                      match context.Request.Url.AbsolutePath with
                      | "/api/accounts/oauth/revoke" ->
                          bodies.Add(readBody context)
                          respondStatus 200 "{}" context
                      | _ -> respondStatus 404 "{}" context)

              let config = configFor server
              let store = InMemoryTokenStore()
              let auth = ChatGptAuthClient(config, store)
              let session = sessionFor config (DateTimeOffset.UtcNow.AddHours 1.0)
              auth.SaveSession session |> requireOk
              run (auth.SignOutAsync(session, CancellationToken.None)) |> requireOk

              let form = Seq.exactlyOne bodies
              Expect.equal (UriQuery.tryValue "token" form) (Some "refresh-old") "the refresh token should be revoked"

              Expect.equal
                  (UriQuery.tryValue "token_type_hint" form)
                  (Some "refresh_token")
                  "the token type should be sent"

              Expect.equal (UriQuery.tryValue "client_id" form) (Some "client-test") "the client id should be sent"
              Expect.equal (auth.LoadSession "client-test" |> requireOk) None "the session should be deleted"
          } ]

let private modelTests =
    testList
        "Model discovery"
        [ test "discovers plan models and filters hidden entries" {
              let headers = ResizeArray<string>()
              let paths = ResizeArray<string>()

              use server =
                  new FakeHttpServer(fun context ->
                      headers.Add(context.Request.Headers["Authorization"])
                      paths.Add context.Request.Url.AbsolutePath

                      respondStatus
                          200
                          """{"models":[{"slug":"gpt-5","display_name":"GPT-5","visibility":"list"},{"slug":"internal","display_name":"Internal","visibility":"hidden"},{"id":"gpt-4.1","name":"GPT-4.1"}]}"""
                          context)

              let config = configFor server
              let auth = ChatGptAuthClient(config, InMemoryTokenStore())
              let session = sessionFor config (DateTimeOffset.UtcNow.AddHours 1.0)

              let models =
                  run (auth.DiscoverModelsAsync(session, CancellationToken.None)) |> requireOk

              Expect.sequenceEqual
                  (models |> List.map (fun model -> model.Slug))
                  [ "gpt-5"; "gpt-4.1" ]
                  "only visible models should be returned"

              Expect.equal
                  (models |> List.map (fun model -> model.DisplayName))
                  [ "GPT-5"; "GPT-4.1" ]
                  "display names should be preserved"

              Expect.sequenceEqual (paths |> List.ofSeq) [ "/v1/models" ] "the models endpoint should be used"
              Expect.sequenceEqual (headers |> List.ofSeq) [ "Bearer access-old" ] "the access token should be sent"
          }

          test "parses the data container used by the OpenAI API" {
              match ChatGptModels.parse """{"data":[{"id":"gpt-5-codex"},{"id":"hidden","visibility":"hidden"}]}""" with
              | Ok models ->
                  Expect.sequenceEqual
                      (models |> List.map (fun model -> model.Slug))
                      [ "gpt-5-codex" ]
                      "the data container should be parsed"
              | Error error -> failtestf "expected parsed models but got %A" error
          } ]

let private errorMappingTests =
    testList
        "Error mapping"
        [ test "429 usage limits carry a clear message and the Settings > Usage link" {
              let error =
                  ChatGptError.ofResponse
                      429
                      """{"error":{"code":"subscription_sharing_usage_limit_exceeded","message":"The usage limit has been reached."}}"""

              match error with
              | UsageLimitExceeded message ->
                  Expect.stringContains message "Settings > Usage" "the UI hint should be present"
                  Expect.stringContains message ChatGptError.manageUsageUrl "the usage link should be present"
              | other -> failtestf "expected a usage limit error but got %A" other

              Expect.isFalse (ChatGptError.isTransient error) "usage limits must not be retried"

              match ChatGptError.toAiError error with
              | ProviderFailure("chatgpt-plan", "subscription_sharing_usage_limit_exceeded", _) -> ()
              | other -> failtestf "expected a typed provider failure but got %A" other
          }

          test "429 without a code still maps to the usage limit" {
              match ChatGptError.ofResponse 429 """{"error":{"message":"Too many requests"}}""" with
              | UsageLimitExceeded message ->
                  Expect.stringContains message "Settings > Usage" "the usage link should be added"
              | other -> failtestf "expected a usage limit error but got %A" other
          }

          test "403 user-not-eligible is not retried" {
              let error =
                  ChatGptError.ofResponse
                      403
                      """{"error":{"code":"subscription_sharing_user_not_eligible","message":"The account is not eligible."}}"""

              match error with
              | UserNotEligible message -> Expect.stringContains message "not eligible" "the reason should be preserved"
              | other -> failtestf "expected an ineligible user error but got %A" other

              Expect.isFalse (ChatGptError.isTransient error) "ineligible users must not be retried"

              match ChatGptError.toAiError error with
              | ProviderFailure("chatgpt-plan", "subscription_sharing_user_not_eligible", _) -> ()
              | other -> failtestf "expected a typed provider failure but got %A" other
          }

          test "usage-unavailable is transient" {
              let error =
                  ChatGptError.ofResponse
                      503
                      """{"error":{"code":"subscription_sharing_usage_unavailable","message":"Try later."}}"""

              match error with
              | UsageUnavailable _ ->
                  Expect.isTrue (ChatGptError.isTransient error) "unavailable usage should be retried"
              | other -> failtestf "expected an unavailable usage error but got %A" other
          }

          test "maps the remaining subscription error codes" {
              let codeOf body = ChatGptError.ofResponse 403 body

              match codeOf """{"error":{"code":"subscription_sharing_unsupported_capability"}}""" with
              | UnsupportedCapability _ -> ()
              | other -> failtestf "expected an unsupported capability but got %A" other

              match codeOf """{"error":{"code":"subscription_sharing_route_not_supported"}}""" with
              | RouteNotSupported _ -> ()
              | other -> failtestf "expected an unsupported route but got %A" other

              match codeOf """{"error":{"code":"subscription_sharing_invalid_user"}}""" with
              | InvalidUser _ -> ()
              | other -> failtestf "expected an invalid user but got %A" other

              match codeOf """{"error":{"code":"chatpass_v2_scope_not_authorized"}}""" with
              | PermissionDenied _ -> ()
              | other -> failtestf "expected a permission error but got %A" other

              match codeOf """{"error":{"code":"invalid_client"}}""" with
              | InvalidClient _ -> ()
              | other -> failtestf "expected an invalid client but got %A" other

              match codeOf """{"error":{"code":"something_new"}}""" with
              | UnexpectedResponse(403, Some "something_new", _) -> ()
              | other -> failtestf "expected an unexpected response but got %A" other
          }

          test "maps generic HTTP statuses" {
              match ChatGptError.ofResponse 401 """{"message":"nope"}""" with
              | Unauthorized _ -> ()
              | other -> failtestf "expected an unauthorized error but got %A" other

              match ChatGptError.ofResponse 403 "" with
              | PermissionDenied _ -> ()
              | other -> failtestf "expected a permission error but got %A" other

              match ChatGptError.ofResponse 500 """{"message":"boom"}""" with
              | UsageUnavailable _ -> ()
              | other -> failtestf "expected an unavailable error but got %A" other

              match ChatGptError.ofResponse 400 "" with
              | UnexpectedResponse(400, None, _) -> ()
              | other -> failtestf "expected an unexpected response but got %A" other
          }

          test "session revocation codes are typed" {
              for code in
                  [ "invalid_grant"
                    "invalid_refresh_token"
                    "token_expired"
                    "refresh_token_expired"
                    "refresh_token_invalidated"
                    "refresh_token_reused" ] do
                  match ChatGptError.ofResponse 400 (sprintf """{"error":"%s"}""" code) with
                  | SessionRevoked _ -> ()
                  | other -> failtestf "expected %s to revoke the session but got %A" code other
          }

          test "unexpected responses carry the provider code" {
              let error =
                  ChatGptError.ofResponse 422 """{"error":{"code":"preview_changed","message":"Changed."}}"""

              Expect.equal (ChatGptError.code error) "preview_changed" "the code should be preserved"
              Expect.equal (ChatGptError.message error) "Changed." "the message should be preserved"
          } ]

let tests =
    testList
        "ChatGptAuth"
        [ tokenStoreTests
          identityTests
          callbackTests
          exchangeTests
          claimTests
          refreshTests
          modelTests
          errorMappingTests ]
