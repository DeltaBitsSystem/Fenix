namespace Fenix.Ai

open System
open System.Collections.Generic
open System.Net
open System.Net.Http
open System.Net.Http.Headers
open System.Security.Cryptography
open System.Text
open System.Text.Json
open System.Text.Json.Nodes
open System.Threading
open System.Threading.Tasks

module Base64Url =
    let encode (bytes: byte[]) =
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_')

    let decode (value: string) =
        let normalized = value.Replace('-', '+').Replace('_', '/')
        let padding = (4 - normalized.Length % 4) % 4
        Convert.FromBase64String(normalized + String('=', padding))

module UriQuery =
    let parse (query: string) =
        query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries)
        |> Array.map (fun pair ->
            let parts = pair.Split([| '=' |], 2)

            let decode (value: string) =
                value.Replace('+', ' ') |> Uri.UnescapeDataString

            let key = decode parts[0]
            let value = if parts.Length > 1 then decode parts[1] else ""
            key, value)
        |> Array.toList

    let tryValue (name: string) (query: string) =
        parse query
        |> List.tryPick (fun (key, value) -> if key = name then Some value else None)

module HostId =
    let create () =
        "urn:uuid:" + Guid.NewGuid().ToString("D")

    let isValid (value: string) =
        if String.IsNullOrWhiteSpace value then
            false
        elif value.StartsWith("urn:uuid:", StringComparison.Ordinal) then
            Guid.TryParse(value.Substring 9) |> fst
        elif value.StartsWith("urn:ietf:params:oauth:jwk-thumbprint:", StringComparison.Ordinal) then
            value.Length > "urn:ietf:params:oauth:jwk-thumbprint:".Length
        elif value.StartsWith("did:key:", StringComparison.Ordinal) then
            value.Length > "did:key:".Length
        else
            false

type PkceChallenge =
    { Verifier: string
      Challenge: string
      Method: string }

module Pkce =
    let challengeFor (verifier: string) =
        verifier |> Encoding.ASCII.GetBytes |> SHA256.HashData |> Base64Url.encode

    let create () =
        let verifier = Base64Url.encode (RandomNumberGenerator.GetBytes 32)

        { Verifier = verifier
          Challenge = challengeFor verifier
          Method = "S256" }

    let isValidVerifier (verifier: string) =
        verifier.Length >= 43
        && verifier.Length <= 128
        && verifier
           |> Seq.forall (fun character ->
               Char.IsAsciiLetterOrDigit character
               || character = '-'
               || character = '.'
               || character = '_'
               || character = '~')

type ChatGptTokens =
    { AccessToken: string
      RefreshToken: string option
      IdToken: string option
      TokenType: string
      Scopes: string list
      ExpiresIn: int
      AccessTokenExpiresAt: DateTimeOffset
      EarliestRefreshAt: DateTimeOffset option
      SavedAt: DateTimeOffset }

type ChatGptSession =
    { ClientId: string
      HostId: string
      Subject: string
      Email: string option
      Issuer: string
      Tokens: ChatGptTokens }

type ChatGptModel =
    { Slug: string
      DisplayName: string
      Visibility: string option }

type ChatGptError =
    | UsageLimitExceeded of string
    | UserNotEligible of string
    | UsageUnavailable of string
    | UnsupportedCapability of string
    | RouteNotSupported of string
    | InvalidUser of string
    | PermissionDenied of string
    | Unauthorized of string
    | SessionRevoked of string
    | InvalidClient of string
    | AuthorizationDeclined of string
    | StateMismatch of string
    | RegistrationIncomplete of string
    | ClientMismatch of string
    | ScopeNotGranted of string list
    | InvalidCallback of string
    | InvalidIdToken of string
    | InvalidTokenResponse of string
    | InvalidConfiguration of string
    | NetworkFailure of string
    | ProtocolFailure of string
    | UnexpectedResponse of int * string option * string option
    | UnsupportedTool of string
    | TokenStoreFailure of string

module ChatGptError =
    let manageUsageUrl = "https://chatgpt.com/settings/usage"

    let private withUsageLink (text: string) =
        if text.Contains("settings/usage", StringComparison.OrdinalIgnoreCase) then
            text
        else
            sprintf "%s Manage your plan usage in Settings > Usage: %s" text manageUsageUrl

    let code error =
        match error with
        | UsageLimitExceeded _ -> "subscription_sharing_usage_limit_exceeded"
        | UserNotEligible _ -> "subscription_sharing_user_not_eligible"
        | UsageUnavailable _ -> "subscription_sharing_usage_unavailable"
        | UnsupportedCapability _ -> "subscription_sharing_unsupported_capability"
        | RouteNotSupported _ -> "subscription_sharing_route_not_supported"
        | InvalidUser _ -> "subscription_sharing_invalid_user"
        | PermissionDenied _ -> "permission_denied"
        | Unauthorized _ -> "unauthorized"
        | SessionRevoked _ -> "session_revoked"
        | InvalidClient _ -> "invalid_client"
        | AuthorizationDeclined _ -> "access_denied"
        | StateMismatch _ -> "state_mismatch"
        | RegistrationIncomplete _ -> "registration_incomplete"
        | ClientMismatch _ -> "client_mismatch"
        | ScopeNotGranted _ -> "scope_not_granted"
        | InvalidCallback _ -> "invalid_callback"
        | InvalidIdToken _ -> "invalid_id_token"
        | InvalidTokenResponse _ -> "invalid_token_response"
        | InvalidConfiguration _ -> "invalid_request"
        | NetworkFailure _ -> "network_failure"
        | ProtocolFailure _ -> "protocol_failure"
        | UnexpectedResponse(_, value, _) -> defaultArg value "unexpected_response"
        | UnsupportedTool _ -> "unsupported_tool"
        | TokenStoreFailure _ -> "token_store_failure"

    let message error =
        match error with
        | UsageLimitExceeded value
        | UserNotEligible value
        | UsageUnavailable value
        | UnsupportedCapability value
        | RouteNotSupported value
        | InvalidUser value
        | PermissionDenied value
        | Unauthorized value
        | SessionRevoked value
        | InvalidClient value
        | AuthorizationDeclined value
        | StateMismatch value
        | RegistrationIncomplete value
        | ClientMismatch value
        | InvalidCallback value
        | InvalidIdToken value
        | InvalidTokenResponse value
        | InvalidConfiguration value
        | NetworkFailure value
        | ProtocolFailure value
        | UnsupportedTool value
        | TokenStoreFailure value -> value
        | ScopeNotGranted values ->
            sprintf "The sign-in did not grant the required scopes: %s." (String.concat ", " values)
        | UnexpectedResponse(status, _, description) ->
            defaultArg description (sprintf "The provider returned HTTP %d." status)

    let isTransient error =
        match error with
        | UsageUnavailable _
        | NetworkFailure _ -> true
        | UnexpectedResponse(status, _, _) -> status >= 500
        | UsageLimitExceeded _
        | UserNotEligible _
        | UnsupportedCapability _
        | RouteNotSupported _
        | InvalidUser _
        | PermissionDenied _
        | Unauthorized _
        | SessionRevoked _
        | InvalidClient _
        | AuthorizationDeclined _
        | StateMismatch _
        | RegistrationIncomplete _
        | ClientMismatch _
        | ScopeNotGranted _
        | InvalidCallback _
        | InvalidIdToken _
        | InvalidTokenResponse _
        | InvalidConfiguration _
        | UnsupportedTool _
        | ProtocolFailure _
        | TokenStoreFailure _ -> false

    let toAiError error =
        match error with
        | NetworkFailure message -> AiError.NetworkError message
        | ProtocolFailure message -> AiError.ProtocolError message
        | Unauthorized message -> AiError.AuthenticationFailure message
        | InvalidClient message -> AiError.AuthenticationFailure message
        | InvalidConfiguration message -> AiError.InvalidRequest message
        | _ -> AiError.ProviderFailure("chatgpt-plan", code error, message error)

    let ofCodeValue (code: string option) (description: string option) =
        let text =
            defaultArg description (defaultArg code "The provider reported an unknown error.")

        match code with
        | Some "subscription_sharing_usage_limit_exceeded" -> UsageLimitExceeded(withUsageLink text)
        | Some "subscription_sharing_user_not_eligible" -> UserNotEligible text
        | Some "subscription_sharing_usage_unavailable" -> UsageUnavailable text
        | Some "subscription_sharing_unsupported_capability" -> UnsupportedCapability text
        | Some "subscription_sharing_route_not_supported" -> RouteNotSupported text
        | Some "subscription_sharing_invalid_user" -> InvalidUser text
        | Some "subscription_sharing_user_unavailable" -> UsageUnavailable text
        | Some "chatpass_v2_scope_not_authorized" -> PermissionDenied text
        | Some "chatpass_v2_invalid_authorization_context" -> PermissionDenied text
        | Some "invalid_grant" -> SessionRevoked text
        | Some "invalid_refresh_token" -> SessionRevoked text
        | Some "token_expired" -> SessionRevoked text
        | Some "refresh_token_expired" -> SessionRevoked text
        | Some "refresh_token_invalidated" -> SessionRevoked text
        | Some "refresh_token_reused" -> SessionRevoked text
        | Some "invalid_client" -> InvalidClient text
        | Some value -> UnexpectedResponse(0, Some value, Some text)
        | None -> ProtocolFailure text

    let ofCode (status: int) (code: string option) (description: string option) =
        match code with
        | Some _ ->
            match ofCodeValue code description with
            | UnexpectedResponse(_, value, detail) -> UnexpectedResponse(status, value, detail)
            | error -> error
        | None ->
            let text = defaultArg description (sprintf "The provider returned HTTP %d." status)

            match status with
            | 401 -> Unauthorized text
            | 403 -> PermissionDenied text
            | 429 -> UsageLimitExceeded(withUsageLink text)
            | value when value >= 500 -> UsageUnavailable text
            | _ -> UnexpectedResponse(status, None, Some text)

    let private truncate (limit: int) (value: string) =
        if value.Length <= limit then
            value
        else
            value.Substring(0, limit)

    let private tryString (name: string) (element: JsonElement) =
        match element.TryGetProperty name with
        | true, value when value.ValueKind = JsonValueKind.String -> Some(value.GetString())
        | _ -> None

    let ofResponse (status: int) (body: string) =
        let parsed =
            let trimmed = body.Trim()

            if trimmed = "" then
                None, None
            else
                try
                    use document = JsonDocument.Parse trimmed
                    let root = document.RootElement

                    let fromError =
                        match root.TryGetProperty "error" with
                        | true, error when error.ValueKind = JsonValueKind.Object ->
                            tryString "code" error, tryString "message" error
                        | true, error when error.ValueKind = JsonValueKind.String ->
                            let code = error.GetString()
                            Some code, tryString "error_description" root
                        | _ -> None, None

                    match fromError with
                    | Some _, _ -> fromError
                    | None, _ ->
                        match tryString "code" root, tryString "message" root with
                        | Some _, _ as value -> value
                        | None, _ ->
                            match tryString "detail" root with
                            | Some detail -> None, Some detail
                            | None ->
                                match tryString "error_description" root with
                                | Some detail -> tryString "error" root, Some detail
                                | None -> None, None
                with :? JsonException ->
                    None, Some(truncate 500 trimmed)

        match parsed with
        | code, description -> ofCode status code description

module Jwt =
    type Header =
        { Algorithm: string
          KeyId: string option }

    type Claims =
        { Issuer: string option
          Audience: string list
          Subject: string option
          Email: string option
          ExpiresAt: DateTimeOffset option
          IssuedAt: DateTimeOffset option
          Nonce: string option }

    type Decoded =
        { Header: Header
          Claims: Claims
          SigningInput: string
          Signature: byte[] }

    type Identity =
        { Subject: string
          Email: string option
          Issuer: string }

    type Jwk =
        { KeyType: string
          KeyId: string option
          Algorithm: string option
          Modulus: string
          Exponent: string }

    let private tryString (name: string) (element: JsonElement) =
        match element.TryGetProperty name with
        | true, value when value.ValueKind = JsonValueKind.String -> Some(value.GetString())
        | _ -> None

    let private tryInt64 (name: string) (element: JsonElement) =
        match element.TryGetProperty name with
        | true, value when value.ValueKind = JsonValueKind.Number ->
            match value.TryGetInt64() with
            | true, number -> Some number
            | _ -> None
        | _ -> None

    let private dateOfEpoch (value: int64) =
        DateTimeOffset.FromUnixTimeSeconds value

    let decode (token: string) : Result<Decoded, ChatGptError> =
        let parts = token.Split('.')

        if parts.Length <> 3 then
            Error(InvalidIdToken "The ID token is not a three-part JWT.")
        else
            try
                use headerDocument = JsonDocument.Parse(Base64Url.decode parts[0])
                let header = headerDocument.RootElement
                use payloadDocument = JsonDocument.Parse(Base64Url.decode parts[1])
                let payload = payloadDocument.RootElement

                let algorithm = defaultArg (tryString "alg" header) "none"

                let audience =
                    match payload.TryGetProperty "aud" with
                    | true, value when value.ValueKind = JsonValueKind.String -> [ value.GetString() ]
                    | true, value when value.ValueKind = JsonValueKind.Array ->
                        value.EnumerateArray()
                        |> Seq.choose (fun item ->
                            if item.ValueKind = JsonValueKind.String then
                                Some(item.GetString())
                            else
                                None)
                        |> Seq.toList
                    | _ -> []

                let claims =
                    { Issuer = tryString "iss" payload
                      Audience = audience
                      Subject = tryString "sub" payload
                      Email = tryString "email" payload
                      ExpiresAt = tryInt64 "exp" payload |> Option.map dateOfEpoch
                      IssuedAt = tryInt64 "iat" payload |> Option.map dateOfEpoch
                      Nonce = tryString "nonce" payload }

                Ok
                    { Header =
                        { Algorithm = algorithm
                          KeyId = tryString "kid" header }
                      Claims = claims
                      SigningInput = parts[0] + "." + parts[1]
                      Signature = Base64Url.decode parts[2] }
            with error ->
                Error(InvalidIdToken(sprintf "The ID token could not be decoded: %s" error.Message))

    let validateClaims
        (expectedIssuer: string)
        (expectedAudience: string)
        (expectedNonce: string)
        (now: DateTimeOffset)
        (claims: Claims)
        =
        match claims.Issuer, claims.Subject, claims.ExpiresAt with
        | Some issuer, Some subject, Some expiresAt when issuer = expectedIssuer ->
            if not (claims.Audience |> List.contains expectedAudience) then
                Error(InvalidIdToken "The ID token audience does not match the issued client ID.")
            elif expiresAt <= now then
                Error(InvalidIdToken "The ID token has expired.")
            elif claims.Nonce <> Some expectedNonce then
                Error(InvalidIdToken "The ID token nonce does not match the pending sign-in.")
            else
                Ok
                    { Identity.Subject = subject
                      Email = claims.Email
                      Issuer = issuer }
        | Some issuer, _, _ when issuer <> expectedIssuer -> Error(InvalidIdToken "The ID token issuer is not OpenAI.")
        | _ -> Error(InvalidIdToken "The ID token is missing a required issuer, subject, or expiry claim.")

    let parseJwks (json: string) : Result<Jwk list, ChatGptError> =
        try
            use document = JsonDocument.Parse json
            let root = document.RootElement

            match root.TryGetProperty "keys" with
            | true, keys when keys.ValueKind = JsonValueKind.Array ->
                let parsed =
                    keys.EnumerateArray()
                    |> Seq.choose (fun key ->
                        let keyType = tryString "kty" key

                        match keyType, tryString "n" key, tryString "e" key with
                        | Some "RSA", Some modulus, Some exponent ->
                            Some
                                { KeyType = "RSA"
                                  KeyId = tryString "kid" key
                                  Algorithm = tryString "alg" key
                                  Modulus = modulus
                                  Exponent = exponent }
                        | _ -> None)
                    |> Seq.toList

                if parsed.IsEmpty then
                    Error(ProtocolFailure "The JWKS response did not include any RSA signing keys.")
                else
                    Ok parsed
            | _ -> Error(ProtocolFailure "The JWKS response did not include a keys array.")
        with :? JsonException as error ->
            Error(ProtocolFailure(sprintf "The JWKS response was invalid: %s" error.Message))

    let verify (jwk: Jwk) (decoded: Decoded) =
        try
            if decoded.Header.Algorithm <> "RS256" then
                false
            else
                use rsa = RSA.Create()

                let mutable parameters = RSAParameters()
                parameters.Modulus <- Base64Url.decode jwk.Modulus
                parameters.Exponent <- Base64Url.decode jwk.Exponent
                rsa.ImportParameters parameters

                rsa.VerifyData(
                    Encoding.ASCII.GetBytes decoded.SigningInput,
                    decoded.Signature,
                    HashAlgorithmName.SHA256,
                    RSASignaturePadding.Pkcs1
                )
        with _ ->
            false

    let verifyWithJwks (keys: Jwk list) (decoded: Decoded) =
        let candidates =
            match decoded.Header.KeyId with
            | Some keyId -> keys |> List.filter (fun key -> key.KeyId = Some keyId)
            | None -> keys

        candidates
        |> List.filter (fun key ->
            match key.Algorithm with
            | Some algorithm -> algorithm = "RS256"
            | None -> true)
        |> List.exists (fun key -> verify key decoded)

type ChatGptAuthConfig =
    { AuthorizeEndpoint: Uri
      TokenEndpoint: Uri
      RevocationEndpoint: Uri
      ModelsEndpoint: Uri
      ResponsesEndpoint: Uri
      JwksEndpoint: Uri option
      Issuer: string
      RedirectUri: Uri
      AgentName: string
      HostId: string option
      ClientId: string option
      Scopes: string list
      Resource: string
      IdTokenHint: string option
      LoginHint: string option
      PromptConsent: bool
      RequireIdTokenSignature: bool
      RequirePlanScope: bool }

module ChatGptAuthConfig =
    let production =
        { AuthorizeEndpoint = Uri "https://auth.openai.com/api/accounts/authorize"
          TokenEndpoint = Uri "https://auth.openai.com/api/accounts/oauth/token"
          RevocationEndpoint = Uri "https://auth.openai.com/api/accounts/oauth/revoke"
          ModelsEndpoint = Uri "https://api.openai.com/v1/models"
          ResponsesEndpoint = Uri "https://api.openai.com/v1/responses"
          JwksEndpoint = Some(Uri "https://auth.openai.com/.well-known/jwks.json")
          Issuer = "https://auth.openai.com"
          RedirectUri = Uri "http://127.0.0.1:1455/auth/callback"
          AgentName = "Fenix"
          HostId = None
          ClientId = None
          Scopes =
            [ "openid"
              "profile"
              "email"
              "offline_access"
              "resource.invoke"
              "chatgpt.tokens.use.direct" ]
          Resource = "https://api.openai.com/v1"
          IdTokenHint = None
          LoginHint = None
          PromptConsent = false
          RequireIdTokenSignature = true
          RequirePlanScope = true }

    let validate (config: ChatGptAuthConfig) : Result<unit, ChatGptError> =
        let isHttp (uri: Uri) =
            uri.IsAbsoluteUri
            && (uri.Scheme = Uri.UriSchemeHttp || uri.Scheme = Uri.UriSchemeHttps)

        if not (isHttp config.AuthorizeEndpoint) then
            Error(InvalidConfiguration "The authorization endpoint must be an absolute http(s) URL.")
        elif not (isHttp config.TokenEndpoint) then
            Error(InvalidConfiguration "The token endpoint must be an absolute http(s) URL.")
        elif not (isHttp config.RevocationEndpoint) then
            Error(InvalidConfiguration "The revocation endpoint must be an absolute http(s) URL.")
        elif not (isHttp config.ModelsEndpoint) then
            Error(InvalidConfiguration "The models endpoint must be an absolute http(s) URL.")
        elif not (isHttp config.ResponsesEndpoint) then
            Error(InvalidConfiguration "The Responses endpoint must be an absolute http(s) URL.")
        elif not config.RedirectUri.IsAbsoluteUri then
            Error(InvalidConfiguration "The redirect URI must be absolute.")
        elif config.RedirectUri.Scheme <> Uri.UriSchemeHttp then
            Error(InvalidConfiguration "The redirect URI must use http on 127.0.0.1.")
        elif config.RedirectUri.Host <> "127.0.0.1" then
            Error(InvalidConfiguration "The redirect URI host must be 127.0.0.1, not localhost.")
        elif config.RedirectUri.AbsolutePath <> "/auth/callback" then
            Error(InvalidConfiguration "The redirect URI path must be /auth/callback.")
        elif not (config.Scopes |> List.contains "openid") then
            Error(InvalidConfiguration "The scope set must include openid.")
        elif not (config.Scopes |> List.contains "offline_access") then
            Error(InvalidConfiguration "The scope set must include offline_access.")
        elif
            config.RequirePlanScope
            && not (config.Scopes |> List.contains "chatgpt.tokens.use.direct")
        then
            Error(InvalidConfiguration "The scope set must include chatgpt.tokens.use.direct.")
        elif String.IsNullOrWhiteSpace config.Resource then
            Error(InvalidConfiguration "The resource must be set to https://api.openai.com/v1.")
        elif String.IsNullOrWhiteSpace config.AgentName then
            Error(InvalidConfiguration "The agent name hint must not be empty.")
        else
            Ok()

type PendingSignIn =
    { State: string
      Nonce: string
      CodeVerifier: string
      RedirectUri: string
      ClientId: string option
      IsRegistration: bool
      HostId: string
      StartedAt: DateTimeOffset }

type SignInStart =
    { Pending: PendingSignIn
      AuthorizationUrl: string }

type AuthorizationGrant =
    { Code: string
      ClientId: string
      RedirectUri: string
      CodeVerifier: string
      Scopes: string list
      Nonce: string
      HostId: string
      IsRegistration: bool }

type SignInState =
    | SignedOut
    | AwaitingCallback of PendingSignIn
    | Authenticated of ChatGptSession
    | SignInFailed of ChatGptError

module SignIn =
    let dynamicClientId = "dynamic_agent_client"

    let private randomValue () =
        Base64Url.encode (RandomNumberGenerator.GetBytes 32)

    let private buildAuthorizationUrl (config: ChatGptAuthConfig) (pending: PendingSignIn) (pkce: PkceChallenge) =
        let parameters =
            [ yield "client_id", defaultArg pending.ClientId dynamicClientId

              if pending.IsRegistration then
                  yield "agent_name_hint", config.AgentName

              yield "ext_agent_host_id", pending.HostId

              if not pending.IsRegistration then
                  match config.IdTokenHint with
                  | Some value -> yield "id_token_hint", value
                  | None -> ()

              if not pending.IsRegistration then
                  match config.LoginHint with
                  | Some value -> yield "login_hint", value
                  | None -> ()

              yield "response_type", "code"
              yield "redirect_uri", pending.RedirectUri
              yield "scope", String.concat " " config.Scopes
              yield "resource", config.Resource
              yield "state", pending.State
              yield "nonce", pending.Nonce
              yield "code_challenge_method", pkce.Method
              yield "code_challenge", pkce.Challenge

              if config.PromptConsent then
                  yield "prompt", "consent" ]

        let query =
            parameters
            |> List.map (fun (key, value) -> Uri.EscapeDataString key + "=" + Uri.EscapeDataString value)
            |> String.concat "&"

        string config.AuthorizeEndpoint + "?" + query

    let beginSignIn
        (config: ChatGptAuthConfig)
        (hostId: string)
        (now: DateTimeOffset)
        : Result<SignInStart, ChatGptError> =
        match ChatGptAuthConfig.validate config with
        | Error error -> Error error
        | Ok() ->
            let pkce = Pkce.create ()
            let state = randomValue ()
            let nonce = randomValue ()

            let pending =
                { State = state
                  Nonce = nonce
                  CodeVerifier = pkce.Verifier
                  RedirectUri = string config.RedirectUri
                  ClientId = config.ClientId
                  IsRegistration = config.ClientId.IsNone
                  HostId = hostId
                  StartedAt = now }

            Ok
                { Pending = pending
                  AuthorizationUrl = buildAuthorizationUrl config pending pkce }

    let handleCallback (pending: PendingSignIn) (callbackUrl: string) : Result<AuthorizationGrant, ChatGptError> =
        let query =
            try
                Uri(callbackUrl, UriKind.Absolute).Query
            with _ ->
                ""

        let description =
            UriQuery.tryValue "error_description" query
            |> Option.defaultValue "The authorization request was not completed."

        match UriQuery.tryValue "state" query with
        | Some state when state <> pending.State ->
            Error(StateMismatch "The authorization callback state does not match the pending sign-in.")
        | None -> Error(StateMismatch "The authorization callback did not include state.")
        | Some _ ->
            match UriQuery.tryValue "error" query with
            | Some "access_denied" -> Error(AuthorizationDeclined description)
            | Some error -> Error(InvalidCallback(sprintf "%s: %s" error description))
            | None ->
                match UriQuery.tryValue "code" query with
                | None -> Error(InvalidCallback "The authorization callback did not include a code.")
                | Some code ->
                    let callbackClientId = UriQuery.tryValue "client_id" query

                    let clientId =
                        match pending.ClientId, callbackClientId with
                        | None, Some issued when not (String.IsNullOrWhiteSpace issued) -> Ok issued
                        | None, _ ->
                            Error(
                                RegistrationIncomplete
                                    "The new registration callback did not include an issued client_id."
                            )
                        | Some expected, Some issued when issued <> expected ->
                            Error(ClientMismatch "The callback client_id does not match the selected ChatGPT account.")
                        | Some expected, _ -> Ok expected

                    match clientId with
                    | Error error -> Error error
                    | Ok clientId ->
                        let scopes =
                            UriQuery.tryValue "scope" query
                            |> Option.map (fun value ->
                                value.Split(' ', StringSplitOptions.RemoveEmptyEntries) |> Array.toList)
                            |> Option.defaultValue []

                        Ok
                            { Code = code
                              ClientId = clientId
                              RedirectUri = pending.RedirectUri
                              CodeVerifier = pending.CodeVerifier
                              Scopes = scopes
                              Nonce = pending.Nonce
                              HostId = pending.HostId
                              IsRegistration = pending.IsRegistration }

    let authenticated (session: ChatGptSession) = Authenticated session

    let failed (error: ChatGptError) = SignInFailed error

    let signOut = SignedOut

module ChatGptSession =
    let private optionValue (value: string option) =
        match value with
        | Some text -> JsonValue.Create text
        | None -> null

    let toJson (session: ChatGptSession) =
        let root = JsonObject()
        root["email"] <- optionValue session.Email
        root["issuer"] <- JsonValue.Create session.Issuer
        root["subject"] <- JsonValue.Create session.Subject
        root["client_id"] <- JsonValue.Create session.ClientId
        root["ext_agent_host_id"] <- JsonValue.Create session.HostId
        root["id_token"] <- optionValue session.Tokens.IdToken
        root["access_token"] <- JsonValue.Create session.Tokens.AccessToken
        root["refresh_token"] <- optionValue session.Tokens.RefreshToken
        root["token_type"] <- JsonValue.Create session.Tokens.TokenType

        let scopes = JsonArray()

        for scope in session.Tokens.Scopes do
            scopes.Add(JsonValue.Create scope)

        root["scopes"] <- scopes
        root["expires_in"] <- JsonValue.Create session.Tokens.ExpiresIn

        root["expires_at"] <- JsonValue.Create(session.Tokens.AccessTokenExpiresAt.ToString("O"))

        root["earliest_refresh_at"] <-
            match session.Tokens.EarliestRefreshAt with
            | Some value -> JsonValue.Create(value.ToString "O")
            | None -> null

        root["saved_at"] <- JsonValue.Create(session.Tokens.SavedAt.ToString "O")
        root.ToJsonString()

    let private tryString (name: string) (element: JsonElement) =
        match element.TryGetProperty name with
        | true, value when value.ValueKind = JsonValueKind.String -> Some(value.GetString())
        | _ -> None

    let private requiredString name element =
        match tryString name element with
        | Some value when value <> "" -> Ok value
        | _ -> Error(InvalidTokenResponse(sprintf "The stored ChatGPT credential is missing '%s'." name))

    let private tryDate (name: string) (element: JsonElement) =
        match tryString name element with
        | Some value ->
            match DateTimeOffset.TryParse value with
            | true, parsed -> Some parsed
            | _ -> None
        | None -> None

    let private tryInt (name: string) (element: JsonElement) =
        match element.TryGetProperty name with
        | true, value when value.ValueKind = JsonValueKind.Number ->
            match value.TryGetInt32() with
            | true, number -> Some number
            | _ -> None
        | _ -> None

    let ofJson (json: string) : Result<ChatGptSession, ChatGptError> =
        try
            use document = JsonDocument.Parse json
            let root = document.RootElement

            match requiredString "client_id" root, requiredString "access_token" root with
            | Error error, _
            | _, Error error -> Error error
            | Ok clientId, Ok accessToken ->
                let scopes =
                    match root.TryGetProperty "scopes" with
                    | true, values when values.ValueKind = JsonValueKind.Array ->
                        values.EnumerateArray()
                        |> Seq.choose (fun value ->
                            if value.ValueKind = JsonValueKind.String then
                                Some(value.GetString())
                            else
                                None)
                        |> Seq.toList
                    | _ -> []

                let savedAt = tryDate "saved_at" root |> Option.defaultValue DateTimeOffset.UtcNow

                let expiresIn = tryInt "expires_in" root |> Option.defaultValue 3600

                let expiresAt =
                    tryDate "expires_at" root
                    |> Option.defaultValue (savedAt.AddSeconds(float expiresIn))

                let tokens =
                    { AccessToken = accessToken
                      RefreshToken = tryString "refresh_token" root
                      IdToken = tryString "id_token" root
                      TokenType = tryString "token_type" root |> Option.defaultValue "Bearer"
                      Scopes = scopes
                      ExpiresIn = expiresIn
                      AccessTokenExpiresAt = expiresAt
                      EarliestRefreshAt = tryDate "earliest_refresh_at" root
                      SavedAt = savedAt }

                Ok
                    { ClientId = clientId
                      HostId = tryString "ext_agent_host_id" root |> Option.defaultValue ""
                      Subject = tryString "subject" root |> Option.defaultValue ""
                      Email = tryString "email" root
                      Issuer = tryString "issuer" root |> Option.defaultValue "https://auth.openai.com"
                      Tokens = tokens }
        with :? JsonException as error ->
            Error(InvalidTokenResponse(sprintf "The stored credential is invalid: %s" error.Message))

    let parseTokens (now: DateTimeOffset) (body: string) : Result<ChatGptTokens, ChatGptError> =
        try
            use document = JsonDocument.Parse body
            let root = document.RootElement

            let tryString (name: string) =
                match root.TryGetProperty name with
                | true, value when value.ValueKind = JsonValueKind.String -> Some(value.GetString())
                | _ -> None

            let tryInt (name: string) =
                match root.TryGetProperty name with
                | true, value when value.ValueKind = JsonValueKind.Number ->
                    match value.TryGetInt32() with
                    | true, number -> Some number
                    | _ -> None
                | _ -> None

            let tryDate (name: string) =
                match tryString name with
                | Some value ->
                    match DateTimeOffset.TryParse value with
                    | true, parsed -> Some parsed
                    | _ -> None
                | None -> None

            match tryString "access_token" with
            | None -> Error(InvalidTokenResponse "The token response did not include an access_token.")
            | Some accessToken ->
                let expiresIn = tryInt "expires_in" |> Option.defaultValue 3600

                let scopes =
                    tryString "scope"
                    |> Option.map (fun value -> value.Split(' ', StringSplitOptions.RemoveEmptyEntries) |> Array.toList)
                    |> Option.defaultValue []

                Ok
                    { AccessToken = accessToken
                      RefreshToken = tryString "refresh_token"
                      IdToken = tryString "id_token"
                      TokenType = tryString "token_type" |> Option.defaultValue "Bearer"
                      Scopes = scopes
                      ExpiresIn = expiresIn
                      AccessTokenExpiresAt = now.AddSeconds(float expiresIn)
                      EarliestRefreshAt = tryDate "earliest_refresh_at"
                      SavedAt = now }
        with :? JsonException as error ->
            Error(InvalidTokenResponse(sprintf "The token response was invalid: %s" error.Message))

module ChatGptModels =
    let private tryString (name: string) (element: JsonElement) =
        match element.TryGetProperty name with
        | true, value when value.ValueKind = JsonValueKind.String -> Some(value.GetString())
        | _ -> None

    let parse (body: string) : Result<ChatGptModel list, ChatGptError> =
        try
            use document = JsonDocument.Parse body
            let root = document.RootElement

            let entries =
                match root.TryGetProperty "models" with
                | true, value when value.ValueKind = JsonValueKind.Array -> value.EnumerateArray() |> Seq.toList
                | _ ->
                    match root.TryGetProperty "data" with
                    | true, value when value.ValueKind = JsonValueKind.Array -> value.EnumerateArray() |> Seq.toList
                    | _ -> []

            let models =
                entries
                |> List.choose (fun entry ->
                    let slug =
                        match tryString "slug" entry with
                        | Some value -> Some value
                        | None -> tryString "id" entry

                    match slug with
                    | None -> None
                    | Some slug ->
                        let visibility = tryString "visibility" entry

                        let visible =
                            match visibility with
                            | Some value -> value = "list"
                            | None -> true

                        if visible then
                            let displayName =
                                match tryString "display_name" entry with
                                | Some value -> value
                                | None ->
                                    match tryString "name" entry with
                                    | Some value -> value
                                    | None -> slug

                            Some
                                { Slug = slug
                                  DisplayName = displayName
                                  Visibility = visibility }
                        else
                            None)

            Ok models
        with :? JsonException as error ->
            Error(ProtocolFailure(sprintf "The model list response was invalid: %s" error.Message))

type ChatGptAuthClient
    (config: ChatGptAuthConfig, tokenStore: ITokenStore, ?httpClient: HttpClient, ?clock: unit -> DateTimeOffset) =
    let http = defaultArg httpClient (new HttpClient())
    let clock = defaultArg clock (fun () -> DateTimeOffset.UtcNow)
    let hostIdKey = "__fenix_agent_host_id__"
    let mutable jwksCache: (Uri * Jwt.Jwk list * DateTimeOffset) option = None

    member _.Configuration = config

    member _.ResolveHostId() : Result<string, ChatGptError> =
        match config.HostId with
        | Some value when HostId.isValid value -> Ok value
        | Some value -> Error(InvalidConfiguration(sprintf "Invalid ext_agent_host_id '%s'." value))
        | None ->
            match tokenStore.Load hostIdKey with
            | Error message -> Error(TokenStoreFailure message)
            | Ok(Some value) when HostId.isValid value -> Ok value
            | Ok _ ->
                let value = HostId.create ()

                match tokenStore.Save(hostIdKey, value) with
                | Ok() -> Ok value
                | Error message -> Error(TokenStoreFailure message)

    member this.StartSignIn() : Result<SignInStart, ChatGptError> =
        match this.ResolveHostId() with
        | Error error -> Error error
        | Ok hostId -> SignIn.beginSignIn config hostId (clock ())

    member _.SaveSession(session: ChatGptSession) : Result<unit, ChatGptError> =
        match tokenStore.Save(session.ClientId, ChatGptSession.toJson session) with
        | Ok() -> Ok()
        | Error message -> Error(TokenStoreFailure message)

    member _.LoadSession(clientId: string) : Result<ChatGptSession option, ChatGptError> =
        match tokenStore.Load clientId with
        | Error message -> Error(TokenStoreFailure message)
        | Ok None -> Ok None
        | Ok(Some json) -> ChatGptSession.ofJson json |> Result.map Some

    member _.DeleteSession(clientId: string) : Result<unit, ChatGptError> =
        match tokenStore.Delete clientId with
        | Ok() -> Ok()
        | Error message -> Error(TokenStoreFailure message)

    member private _.GetAsync
        (
            endpoint: Uri,
            accessToken: string option,
            ct: CancellationToken
        ) : Task<Result<string, ChatGptError>> =
        task {
            try
                use request = new HttpRequestMessage(HttpMethod.Get, endpoint)

                match accessToken with
                | Some token -> request.Headers.Authorization <- AuthenticationHeaderValue("Bearer", token)
                | None -> ()

                request.Headers.Accept.Add(MediaTypeWithQualityHeaderValue "application/json")
                let! response = http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct)
                let! body = response.Content.ReadAsStringAsync ct

                if response.IsSuccessStatusCode then
                    return Ok body
                else
                    return Error(ChatGptError.ofResponse (int response.StatusCode) body)
            with
            | :? HttpRequestException as error -> return Error(NetworkFailure error.Message)
            | :? System.IO.IOException as error -> return Error(NetworkFailure error.Message)
            | :? OperationCanceledException when not ct.IsCancellationRequested ->
                return Error(NetworkFailure "The request timed out.")
        }

    member private _.PostFormAsync
        (
            endpoint: Uri,
            values: (string * string) list,
            ct: CancellationToken
        ) : Task<Result<string, ChatGptError>> =
        task {
            try
                use request = new HttpRequestMessage(HttpMethod.Post, endpoint)

                request.Content <-
                    new FormUrlEncodedContent(values |> List.map (fun (key, value) -> KeyValuePair(key, value)))

                request.Headers.Accept.Add(MediaTypeWithQualityHeaderValue "application/json")
                let! response = http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct)
                let! body = response.Content.ReadAsStringAsync ct

                if response.IsSuccessStatusCode then
                    return Ok body
                else
                    return Error(ChatGptError.ofResponse (int response.StatusCode) body)
            with
            | :? HttpRequestException as error -> return Error(NetworkFailure error.Message)
            | :? System.IO.IOException as error -> return Error(NetworkFailure error.Message)
            | :? OperationCanceledException when not ct.IsCancellationRequested ->
                return Error(NetworkFailure "The request timed out.")
        }

    member private this.LoadJwksAsync(endpoint: Uri, ct: CancellationToken) =
        task {
            let now = clock ()

            match jwksCache with
            | Some(cachedEndpoint, keys, fetchedAt) when
                cachedEndpoint = endpoint && now - fetchedAt < TimeSpan.FromHours 1.0
                ->
                return Ok keys
            | _ ->
                let! result = this.GetAsync(endpoint, None, ct)

                match result with
                | Error error -> return Error error
                | Ok body ->
                    match Jwt.parseJwks body with
                    | Error error -> return Error error
                    | Ok keys ->
                        jwksCache <- Some(endpoint, keys, now)
                        return Ok keys
        }

    member private this.ValidateIdToken
        (
            expectedAudience: string,
            expectedNonce: string,
            idToken: string,
            ct: CancellationToken
        ) : Task<Result<Jwt.Identity, ChatGptError>> =
        task {
            match Jwt.decode idToken with
            | Error error -> return Error error
            | Ok decoded ->
                match Jwt.validateClaims config.Issuer expectedAudience expectedNonce (clock ()) decoded.Claims with
                | Error error -> return Error error
                | Ok identity ->
                    if not config.RequireIdTokenSignature then
                        return Ok identity
                    else
                        match config.JwksEndpoint with
                        | None -> return Error(InvalidIdToken "ID token signature validation requires a JWKS endpoint.")
                        | Some endpoint ->
                            let! keys = this.LoadJwksAsync(endpoint, ct)

                            match keys with
                            | Error error -> return Error error
                            | Ok keys ->
                                if Jwt.verifyWithJwks keys decoded then
                                    return Ok identity
                                else
                                    return Error(InvalidIdToken "The ID token signature is invalid.")
        }

    member this.ExchangeCodeAsync
        (
            grant: AuthorizationGrant,
            ct: CancellationToken
        ) : Task<Result<ChatGptSession, ChatGptError>> =
        task {
            let values =
                [ "grant_type", "authorization_code"
                  "client_id", grant.ClientId
                  "code", grant.Code
                  "code_verifier", grant.CodeVerifier
                  "redirect_uri", grant.RedirectUri
                  "resource", config.Resource ]

            let! result = this.PostFormAsync(config.TokenEndpoint, values, ct)

            match result with
            | Error(SessionRevoked message) -> return Error(InvalidTokenResponse message)
            | Error error -> return Error error
            | Ok body ->
                match ChatGptSession.parseTokens (clock ()) body with
                | Error error -> return Error error
                | Ok tokens ->
                    if
                        config.RequirePlanScope
                        && not (tokens.Scopes |> List.contains "chatgpt.tokens.use.direct")
                    then
                        return Error(ScopeNotGranted [ "chatgpt.tokens.use.direct" ])
                    else
                        match tokens.IdToken with
                        | None -> return Error(InvalidTokenResponse "The token response did not include an ID token.")
                        | Some idToken ->
                            let! identity = this.ValidateIdToken(grant.ClientId, grant.Nonce, idToken, ct)

                            match identity with
                            | Error error -> return Error error
                            | Ok identity ->
                                let session =
                                    { ClientId = grant.ClientId
                                      HostId = grant.HostId
                                      Subject = identity.Subject
                                      Email = identity.Email
                                      Issuer = identity.Issuer
                                      Tokens = tokens }

                                match this.SaveSession session with
                                | Error error -> return Error error
                                | Ok() -> return Ok session
        }

    member this.RefreshAsync
        (
            session: ChatGptSession,
            ct: CancellationToken
        ) : Task<Result<ChatGptSession, ChatGptError>> =
        task {
            match session.Tokens.RefreshToken with
            | None ->
                let _ = this.DeleteSession session.ClientId
                return Error(SessionRevoked "The ChatGPT session has no refresh token.")
            | Some refreshToken ->
                let values =
                    [ "grant_type", "refresh_token"
                      "client_id", session.ClientId
                      "refresh_token", refreshToken
                      "resource", config.Resource ]

                let! result = this.PostFormAsync(config.TokenEndpoint, values, ct)

                match result with
                | Error(SessionRevoked _ as error) ->
                    let _ = this.DeleteSession session.ClientId
                    return Error error
                | Error error -> return Error error
                | Ok body ->
                    match ChatGptSession.parseTokens (clock ()) body with
                    | Error error -> return Error error
                    | Ok tokens ->
                        let tokens =
                            { tokens with
                                RefreshToken =
                                    match tokens.RefreshToken with
                                    | Some value -> Some value
                                    | None -> Some refreshToken
                                IdToken =
                                    match tokens.IdToken with
                                    | Some value -> Some value
                                    | None -> session.Tokens.IdToken
                                Scopes =
                                    if tokens.Scopes.IsEmpty then
                                        session.Tokens.Scopes
                                    else
                                        tokens.Scopes }

                        let refreshed = { session with Tokens = tokens }

                        match this.SaveSession refreshed with
                        | Error error -> return Error error
                        | Ok() -> return Ok refreshed
        }

    member this.EnsureFreshAsync
        (
            session: ChatGptSession,
            ct: CancellationToken
        ) : Task<Result<ChatGptSession, ChatGptError>> =
        task {
            if session.Tokens.AccessTokenExpiresAt - clock () > TimeSpan.FromMinutes 2.0 then
                return Ok session
            else
                return! this.RefreshAsync(session, ct)
        }

    member this.RevokeAsync(session: ChatGptSession, ct: CancellationToken) : Task<Result<unit, ChatGptError>> =
        task {
            match session.Tokens.RefreshToken with
            | None -> return Ok()
            | Some refreshToken ->
                let values =
                    [ "token", refreshToken
                      "token_type_hint", "refresh_token"
                      "client_id", session.ClientId ]

                let! result = this.PostFormAsync(config.RevocationEndpoint, values, ct)

                match result with
                | Ok _ -> return Ok()
                | Error error -> return Error error
        }

    member this.SignOutAsync(session: ChatGptSession, ct: CancellationToken) : Task<Result<unit, ChatGptError>> =
        task {
            let! revocation = this.RevokeAsync(session, ct)

            match this.DeleteSession session.ClientId with
            | Error error -> return Error error
            | Ok() ->
                match revocation with
                | Ok() -> return Ok()
                | Error error -> return Error error
        }

    member this.DiscoverModelsAsync
        (
            session: ChatGptSession,
            ct: CancellationToken
        ) : Task<Result<ChatGptModel list, ChatGptError>> =
        task {
            let! fresh = this.EnsureFreshAsync(session, ct)

            match fresh with
            | Error error -> return Error error
            | Ok session ->
                let! result = this.GetAsync(config.ModelsEndpoint, Some session.Tokens.AccessToken, ct)

                match result with
                | Error error -> return Error error
                | Ok body -> return ChatGptModels.parse body
        }
