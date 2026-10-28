# Sign in with ChatGPT plan usage

Status: implementation and fake-server tests are complete as of 2026-10-21. End-to-end
validation with a real ChatGPT Plus account is still pending, because the development
environment used for this task cannot complete an interactive OpenAI sign-in.

This document describes the implementation behind roadmap task P5.T17. It is not a
replacement for OpenAI's preview documentation.

Related: [AI settings, credentials and model catalog](ai-settings.md) covers the
provider settings file, the explicit file-fallback approval and `ModelCatalog`.

## What it does

Fenix can fund Responses API calls from a ChatGPT plan instead of an API key, using
OpenAI's official local-app sign-in flow for open-source clients:

- dynamic client registration with PKCE;
- an "Continue with ChatGPT" browser sign-in;
- a persisted agent host identifier;
- tokens stored in the operating system credential store;
- plan-scoped model discovery;
- plan-funded Responses calls with the preview constraints enforced in code.

Plan usage is account-scoped and shared with the ChatGPT plan's other usage. It is not
a separate API quota. Plan-funded calls are also preview functionality: endpoints,
constraints, and error codes may change.

## Preview limitations

- Plan-funded inference is available only to eligible paid ChatGPT accounts. An
  ineligible account receives `403 subscription_sharing_user_not_eligible`.
- The allowance is opaque. An app cap, a shared five-hour window on Plus, and an empty
  plan can all surface as `429 subscription_sharing_usage_limit_exceeded`; the client
  cannot distinguish them.
- The plan allowance is shared with ChatGPT and other plan-funded tools. Fenix does not
  estimate or reserve it.
- Only the documented Responses subset is supported. Hosted tools, background mode,
  stored responses, `previous_response_id`, and sampling controls are not available.
- OpenAI's preview terms may change. Treat a protocol failure as a signal to update
  Fenix, not as a reason to silently switch providers.
- An API key remains the production-stable path. Plan usage is an additional,
  user-selected funding source.

## Prerequisites

- An eligible ChatGPT Plus (or other eligible paid) account.
- A desktop session with a browser.
- The loopback callback port `1455` available. The redirect URI is fixed at
  `http://127.0.0.1:1455/auth/callback`; `localhost` is not accepted.
- A working credential store:
  - Linux: `secret-tool` (libsecret);
  - macOS: `security` (Keychain);
  - Windows: DPAPI.
  If the keyring is unavailable, Fenix can use an owner-only credential file,
  but only after the user approves the file fallback (see
  [ai-settings.md](ai-settings.md)).

## Sign-in flow

### 1. Agent host id

On the first sign-in Fenix creates an `ext_agent_host_id` and persists it in the token
store under `__fenix_agent_host_id__`. The value is a UUIDv4 URN:

```text
urn:uuid:0f8fad5b-d9cb-469f-a165-70867728950e
```

`HostId.isValid` also accepts a JWK thumbprint URI
(`urn:ietf:params:oauth:jwk-thumbprint:...`) and a `did:key:` identifier when a caller
supplies one explicitly. The generated value is stable across sign-ins and is sent on
every authorization request.

### 2. Dynamic client registration

When no client id is configured, the authorization request uses the reserved dynamic
client id `dynamic_agent_client` and sends `agent_name_hint=Fenix`. The callback
returns the issued `client_id`, which is stored with the session and reused for token
exchange, refresh, and revocation.

An installation that already has a registered client id can set `ClientId` in
`ChatGptAuthConfig`; Fenix then sends `id_token_hint` or `login_hint` when configured,
and validates that the callback returns the same client id.

### 3. Authorization request

The browser is sent to `https://auth.openai.com/api/accounts/authorize` with:

| Parameter | Value |
|---|---|
| `client_id` | `dynamic_agent_client` or the configured client id |
| `response_type` | `code` |
| `redirect_uri` | `http://127.0.0.1:1455/auth/callback` |
| `resource` | `https://api.openai.com/v1` |
| `scope` | `openid profile email offline_access resource.invoke chatgpt.tokens.use.direct` |
| `state` | random 256-bit base64url value |
| `nonce` | random 256-bit base64url value |
| `code_challenge_method` | `S256` |
| `code_challenge` | base64url(SHA-256(PKCE verifier)) |
| `ext_agent_host_id` | persisted host id |

The scope set always includes `chatgpt.tokens.use.direct`; it is the scope that
authorizes direct plan-funded inference. `offline_access` requests refresh tokens.
The PKCE verifier is 32 random bytes, base64url encoded, and kept only in the pending
sign-in state.

### 4. Callback validation

The callback listener passes the full callback URL to `SignIn.handleCallback`. Fenix
rejects:

- `error=access_denied` as `AuthorizationDeclined`;
- any other `error` as `InvalidCallback`;
- a missing or mismatched `state` as `StateMismatch`;
- a missing `code` as `InvalidCallback`;
- a dynamic registration callback without an issued `client_id` as
  `RegistrationIncomplete`;
- a callback whose `client_id` differs from the selected client as `ClientMismatch`.

Granted scopes are parsed from the callback and carried into the token exchange.

### 5. Token exchange

`ChatGptAuthClient.ExchangeCodeAsync` posts a form to
`https://auth.openai.com/api/accounts/oauth/token` with `grant_type=authorization_code`,
the code, the PKCE verifier, the redirect URI, the client id, and the resource.

Before a session is persisted Fenix requires:

- an `access_token`;
- an `id_token`;
- the `chatgpt.tokens.use.direct` scope (when `RequirePlanScope` is set, which is the
  default for the official flow).

The ID token is decoded and checked for issuer, audience, expiry, nonce, subject, and
an RS256 signature verified against the fetched JWKS. A failure in any check produces
`InvalidIdToken`; a malformed token response produces `InvalidTokenResponse`. A token
endpoint `invalid_grant` is also reported as `InvalidTokenResponse`: discard the code
and start a fresh authorization with the saved issued client id rather than treating
the existing account as revoked.

The resulting session is saved under the client id and contains the client id, host id,
subject, optional email, issuer, access token, optional refresh token, optional ID
token, scopes, expiry timestamps, and `earliest_refresh_at`.

### 6. Refresh

Access tokens are treated as one-hour credentials. `EnsureFreshAsync` refreshes when
the access token has two minutes or less remaining. A refresh response may rotate the
refresh token; Fenix stores the replacement and retains the previous one only when the
server omits it. Refresh tokens are documented as valid for 30 days.

If refresh fails with `invalid_grant`, `invalid_refresh_token`, `token_expired`,
`refresh_token_expired`, `refresh_token_invalidated`, or `refresh_token_reused`, the
session is considered revoked, the local credential is deleted, and the caller receives
`SessionRevoked` (surfaced as `ProviderFailure("chatgpt-plan", "session_revoked", ...)`).
A session with no refresh token is treated the same way.

### 7. Sign-out

`SignOutAsync` posts the refresh token to
`https://auth.openai.com/api/accounts/oauth/revoke` with
`token_type_hint=refresh_token` and the client id, then deletes the local session. A
revocation network failure is returned to the caller, but the local credential is still
deleted.

## Credential storage

`TokenStore.createDefault()` selects the best available backend. The file
fallback is opt-in; without approval, a machine with no usable keyring gets an
`UnavailableTokenStore` that fails with an explanatory error instead of
silently writing a key file.

| Platform | Primary store | Opt-in fallback |
|---|---|---|
| Linux | `secret-tool` (`dev.fenix.ai` service) | `~/.config/fenix/ai/<sha256>.cred` |
| macOS | `security` generic password | `~/Library/Application Support/fenix/ai` |
| Windows | DPAPI-protected file | `%APPDATA%\fenix\ai` (DPAPI is the OS protection) |

The session key is the ChatGPT client id. The host id uses a reserved key. File names
are SHA-256 hashes of the key, not user-controlled names. Files are written to a
temporary file, flushed, restricted to owner read/write (`0600`) on Unix, and moved
into place. Windows files are protected with DPAPI before they touch disk. Fenix
refuses credential directories under a project (an ancestor with `.git`, `*.sln`
or `*.fsproj`); the settings model records the fallback approval as
`allow_file_fallback`. See [ai-settings.md](ai-settings.md) for the policy and
the settings schema.

Tokens and authorization codes are never written to logs. The token store returns
`Result<_, string>`; `ChatGptAuthClient` converts failures to `TokenStoreFailure`.

## Model discovery

`DiscoverModelsAsync` calls `GET https://api.openai.com/v1/models` with the access
token as a bearer credential. It accepts either the OpenAI `data` container or the
plan-style `models` container. Entries are normalized to `ChatGptModel`; entries whose
`visibility` is present and not `list` are filtered out. Model availability depends on
the account and can change, so the UI must discover models instead of hardcoding a
list.

`ModelCatalog` wraps this for the Studio: `PlanSession` credentials delegate to
`DiscoverModelsAsync` and cache the result in memory, while manual model ids stay
available. See [ai-settings.md](ai-settings.md#model-catalog).

## Plan-funded Responses calls

`ChatGptProvider` posts to `https://api.openai.com/v1/responses` with a bearer access
token. `ChatGptRequest.build` enforces the preview contract:

- `store` is always `false`;
- `stream` is always `true`;
- system messages become the top-level `instructions` string and are never emitted as
  `{"type":"message","role":"system"}` input items;
- user text becomes a `user` message item;
- assistant text becomes an `assistant` message item;
- assistant tool calls become `function_call` items with `call_id`, `name`, and
  `arguments`;
- tool results become `function_call_output` items;
- tool definitions are local functions grouped under a `fenix` namespace object.

The following fields are never sent because they are not supported by plan-funded
calls: `background`, `conversation`, `max_output_tokens`, `max_tool_calls`, `metadata`,
`moderation`, `multi_agent`, `prompt`, `prompt_cache_retention`, `safety_identifier`,
`temperature`, `top_logprobs`, `top_p`, `truncation`, `user`, and
`previous_response_id`.

Only local function tools are allowed. The following tool names are rejected before
any request is sent, with `UnsupportedTool` (surfaced as
`ProviderFailure("chatgpt-plan", "unsupported_tool", ...)`):

`file_search`, `code_interpreter`, `image_generation`, `mcp`, `tool_search`,
`computer`, `computer_use`, `computer_use_preview`, `programmatic_tool_calling`,
`local_shell`, `shell`, and `apply_patch`.

Empty names, duplicate names, a missing parameter schema, and invalid parameter JSON
are rejected with `InvalidConfiguration` before any request is sent.

Streaming maps the plan Responses events:

| Event | Fenix event |
|---|---|
| `response.output_text.delta`, `response.refusal.delta` | `TextDelta` |
| `response.output_item.added` | `ToolCallStarted` |
| `response.function_call_arguments.delta` | `ToolCallArgumentsDelta` |
| `response.output_item.done` | `ToolCallCompleted` |
| `response.completed`, `response.incomplete` | `UsageReported`, then `MessageCompleted` |
| `response.failed`, `error` | `Failed` with the typed provider error |

A stream that ends without a terminal event produces `ProtocolError`. Transient
failures before the stream opens (network errors and
`subscription_sharing_usage_unavailable`) are retried with bounded exponential backoff.
A `subscription_sharing_usage_unavailable` event inside an open stream is surfaced as
`ProviderFailure` so the caller can retry later. Usage limits, ineligible accounts, and
other permanent errors are not retried.

## Error model

`ChatGptError` is the internal typed error. `ChatGptError.toAiError` maps it to the
shared `AiError` contract. Plan-specific failures become:

```fsharp
ProviderFailure("chatgpt-plan", code, message)
```

so a caller can branch on the code without parsing prose. The important branches are:

| Condition | `ChatGptError` | Shared code |
|---|---|---|
| 429 usage limit, app cap, five-hour window, or empty plan | `UsageLimitExceeded` | `subscription_sharing_usage_limit_exceeded` |
| 403 account not eligible | `UserNotEligible` | `subscription_sharing_user_not_eligible` |
| usage temporarily unavailable | `UsageUnavailable` | `subscription_sharing_usage_unavailable` |
| unsupported preview capability | `UnsupportedCapability` | `subscription_sharing_unsupported_capability` |
| route not supported | `RouteNotSupported` | `subscription_sharing_route_not_supported` |
| invalid user | `InvalidUser` | `subscription_sharing_invalid_user` |
| scope or authorization context denied | `PermissionDenied` | `permission_denied` |
| refresh or token revocation | `SessionRevoked` | `session_revoked` |
| 401 without a specific code | `Unauthorized` | `AiError.AuthenticationFailure` |
| rejected hosted or unsupported tool | `UnsupportedTool` | `unsupported_tool` |
| invalid local tool definition | `InvalidConfiguration` | `AiError.InvalidRequest` |
| credential store failure | `TokenStoreFailure` | `token_store_failure` |

The usage-limit message includes the Settings > Usage link
(`https://chatgpt.com/settings/usage`). The UI should pause the conversation, show the
message, and offer that link. It must not continue retrying.

### No silent fallback

Plan-funded exhaustion is never converted into an empty response or an automatic
provider switch. The caller receives a typed failure and applies the user's configured
policy: show the usage link, switch to an API key, or switch to a local model. This is
deliberate: silently spending a different credential would hide both cost and the
reason the plan call failed.

## API surface

| Type or module | Purpose |
|---|---|
| `ITokenStore` | `Save`/`Load`/`Delete` credential operations returning `Result<_, string>` |
| `InMemoryTokenStore` | Test and ephemeral store |
| `FileTokenStore` | Owner-only file store with optional protection functions |
| `CredentialPolicy` | Keyring-first policy with explicit file-fallback approval and project-path refusal |
| `AiSettings`, `ProviderSettings`, `KeySource` | Versioned settings file, environment key source and validation |
| `ModelCatalog` | OpenAI-compatible model listing, in-memory cache and manual model ids |
| `TokenStore.create`, `TokenStore.createDefault` | Backend selection |
| `HostId` | Generate and validate `ext_agent_host_id` |
| `Pkce` | S256 verifier and challenge |
| `ChatGptAuthConfig` | Endpoints, issuer, redirect URI, scopes, resource, client and host options |
| `SignIn` | `beginSignIn`, `handleCallback`, sign-in state |
| `Jwt` | JWT decode, claim validation, JWKS parsing, RS256 verification |
| `ChatGptSession` | Session model, JSON round-trip, token parsing |
| `ChatGptModels` | Model list parsing |
| `ChatGptError` | Typed errors, codes, messages, transient classification, `toAiError` |
| `ChatGptAuthClient` | Sign-in start, code exchange, refresh, revoke, models |
| `ChatGptRequest` | Plan-safe Responses request builder |
| `ChatGptStream` | SSE event mapping |
| `ChatGptProviderConfig`, `ChatGptProvider` | `IAiProvider` implementation for `chatgpt-plan` |

## Studio wiring (remaining)

P5.T17 delivers the layer and its tests. The Studio chat panel (P5.T8) and command
surface (P4.T1) still need to:

1. Create `TokenStore.createDefault()` and a `ChatGptAuthClient`; the settings
   panel should use `CredentialPolicy.createStore` with the user's explicit
   file-fallback approval instead of enabling the fallback implicitly.
2. Load the saved session, or start sign-in when none exists.
3. Open the authorization URL in the browser and listen on
   `http://127.0.0.1:1455/auth/callback` for the single callback.
4. Pass the callback to `SignIn.handleCallback`, then
   `ChatGptAuthClient.ExchangeCodeAsync`.
5. Populate the model selector from `DiscoverModelsAsync`.
6. Build a `ChatGptProvider` with an `OnSessionChanged` callback that updates the
   stored session after refresh.
7. Match `ProviderFailure` codes: on `subscription_sharing_usage_limit_exceeded`,
   pause, show the Settings > Usage link, and apply the configured fallback policy; on
   `session_revoked`, prompt for sign-in again; on `subscription_sharing_user_not_eligible`,
   explain eligibility and offer API key or local models.
8. Call `SignOutAsync` when the user disconnects the account.

Until that wiring lands, the modules are usable directly from F# but not exposed in
the IDE.

## Manual Plus-account validation (pending)

The fake-server suites exercise the protocol, but they cannot prove that a real account
and the live preview endpoints behave as documented. The following manual checks remain
outstanding:

- complete a real browser sign-in with a Plus account and confirm the dynamic
  registration callback returns a client id;
- confirm the live token response contains `chatgpt.tokens.use.direct` and an ID token
  that passes the live JWKS check;
- confirm the plan's model list is discovered and a model streams a text answer;
- confirm a tool call round-trips through the Responses endpoint;
- exercise a real usage-limit response and confirm the message and Settings > Usage link;
- confirm sign-out revokes the refresh token and that a subsequent refresh fails with a
  revoked-session error;
- confirm the Linux keyring (or the owner-only fallback file) is used on the target
  desktop.

Do not mark the end-to-end acceptance criterion of P5.T17 as verified until these checks
have been run on a machine with a real Plus account.

## Testing

The fake-server tests live in:

- `tests/Fenix.Ai.Tests/ChatGptAuthTests.fs` — host id, PKCE, authorization URL,
  callback errors, code exchange, RS256/JWKS validation, refresh rotation, revocation,
  model discovery, token storage, and error mapping;
- `tests/Fenix.Ai.Tests/ChatGptProviderTests.fs` — plan-safe request shape, unsupported
  tools, streaming text and tool calls, usage limits, ineligible accounts, transient
  retries, revoked sessions, truncated streams, and network failures.

Run them with:

```bash
dotnet build src/Fenix.Ai
dotnet build tests/Fenix.Ai.Tests
dotnet run --project tests/Fenix.Ai.Tests
```

Do not use `dotnet test`; these are Expecto console projects.

## Security notes

- Plan credentials are sent only to `auth.openai.com` and `api.openai.com`.
- The host id is a pseudonymous installation identifier, not an account identifier.
- `store` is always `false`, so plan-funded responses are not stored by the API.
- The credential file fallback is owner-only, is never the preferred backend when a
  keyring is available, and requires explicit user approval.
- Revocation is best-effort on sign-out; the local credential is removed regardless.
- Never log authorization codes, access tokens, refresh tokens, ID tokens, or the PKCE
  verifier.

## References

- OpenAI, Sign in with ChatGPT for open-source apps: `developers.openai.com/siwc`
- Token reference, models and inference, errors and recovery, and preview limitations
  sections of the same documentation.
- Fenix roadmap: `roadmap/plan/05-ai-layer.md`, task P5.T17.
