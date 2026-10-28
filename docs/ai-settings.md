# AI settings, credentials and model catalog

Status: layer implementation and fake-server tests are complete as of 2026-10-27.
The Studio settings panel is deferred to P5.T8.

This document describes the P5.T4 surface in `Fenix.Ai`: the credential policy,
the provider settings file, the environment key source, and model discovery.
The ChatGPT plan flow itself is described in [Sign in with ChatGPT plan usage](ai-chatgpt.md).

## Credential policy

Fenix keeps keys in the operating system credential store first:

| Platform | Primary store | Notes |
|---|---|---|
| Linux | `secret-tool` (Secret Service/libsecret) | Service name `dev.fenix.ai` |
| macOS | `security` generic password (Keychain) | Same service name |
| Windows | DPAPI-protected file | OS-protected with the current user account |

A plain local file is only used when the user explicitly approves the file
fallback. The settings model records that approval as `allow_file_fallback`;
`TokenStore.Options.AllowFileFallback` defaults to `false`. When no keyring is
available and the fallback is not approved, `TokenStore.create` returns an
`UnavailableTokenStore` whose operations fail with an explanatory error instead
of silently writing a key file.

The fallback itself is owner-only:

- the default directory is under the user profile:
  - Linux: `$XDG_CONFIG_HOME/fenix/ai` or `~/.config/fenix/ai`;
  - macOS: `~/Library/Application Support/fenix/ai`;
  - Windows: `%APPDATA%\fenix\ai`;
- credential files are named after a SHA-256 hash of the storage key, not a
  user-controlled name;
- writes go to a temporary file, are flushed, restricted to owner read/write
  (`0600`), and moved into place;
- on Windows the file contents are protected with DPAPI before they touch disk.

`TokenStore.create` refuses a directory that is under a project: it walks the
target path and its ancestors looking for `.git`, `*.sln` or `*.fsproj`.
`CredentialPolicy.validate` returns the same refusal as a `Result` before a
store is created. Keys are therefore never written to the repository.

`CredentialPolicy` is the explicit seam used by the future settings UI:

```fsharp
let settings = AiSettings.load (AiSettings.defaultPath ())

match CredentialPolicy.createStore "dev.fenix.ai" (CredentialPolicy.fromSettings settings) with
| Ok store -> // pass the store to ProviderSettings.readKey / ChatGptAuthClient
| Error message -> // explain the keyring/file-fallback choice to the user
```

## Settings file

The settings file lives next to the credential files:

```text
<user profile>/.../fenix/ai/settings.json
```

`AiSettings.defaultPath ()` returns that path. The file is written atomically by
`AiSettings.save` with the same owner-only permissions as credentials. It never
contains a key or a bearer token.

### Schema, version 1

```json
{
  "version": 1,
  "active_provider": "openai",
  "allow_file_fallback": false,
  "providers": [
    {
      "id": "openai",
      "display_name": "OpenAI",
      "base_url": "https://api.openai.com/v1",
      "model_id": "gpt-4o-mini",
      "key_source": "environment",
      "environment_variable": "OPENAI_API_KEY",
      "chat_endpoint": null,
      "models_endpoint": null,
      "model_hints": ["gpt-4o-mini", "gpt-4o"]
    }
  ]
}
```

| Field | Meaning |
|---|---|
| `version` | Schema version. Current version is `1`; a newer file loads as empty rather than being misread. |
| `active_provider` | Provider id selected in the UI, or `null`. |
| `allow_file_fallback` | Explicit approval for the local file credential fallback. Defaults to `false`. |
| `providers` | Provider settings. Provider ids must be unique and are 1-64 letters, digits, `-`, `_` or `.`. |
| `id` | Stable provider id: for example `openai`, `anthropic`, `chatgpt-plan`, `openrouter`, `ollama`. |
| `display_name` | Human-readable name. Defaults to the id when absent. |
| `base_url` | Optional absolute `http`/`https` URL. Embedded credentials and query strings are rejected. |
| `model_id` | Optional model id. When present it must not be empty. |
| `key_source` | `keyring`, `local_file`, `environment` or `none`. |
| `environment_variable` | Variable name read at call time when `key_source` is `environment`. |
| `chat_endpoint` | Optional endpoint hint stored for the UI and future providers. |
| `models_endpoint` | Optional model-list hint: an absolute URL or a path appended to `base_url`. |
| `model_hints` | Optional model ids remembered by the UI. |

`AiSettings.tryLoad` reports parse and schema-version errors.
`AiSettings.load` is the forgiving variant used at startup: a missing, corrupt
or newer file falls back to `AiSettings.empty` (`providers = []`). Individual
provider entries that fail validation are skipped.

### Validation

`AiSettings.validate` and `ProviderSettings.validate` check:

- provider id shape and uniqueness;
- `base_url`: absolute `http` or `https`, no user info, no query or fragment;
- `model_id`: non-empty when present;
- `environment_variable`: required for the `environment` key source;
- `key_source = local_file` requires `allow_file_fallback = true`;
- `active_provider` must name a configured provider.

Validation errors never echo a URL that contained credentials and never include
a key value.

## Key sources

| `key_source` | Read at call time by | Persisted by Fenix |
|---|---|---|
| `keyring` | `ProviderSettings.readKey` through the `ITokenStore` | Yes, in the OS keyring |
| `local_file` | `ProviderSettings.readKey` through the `ITokenStore` | Yes, owner-only file (explicit approval required) |
| `environment` | `Environment.GetEnvironmentVariable` | No |
| `none` | Returns `None` | Nothing (local models without keys) |

`ProviderSettings.readKey` reads the environment variable on every call, so a
value changed in the shell or by a launcher is picked up without restarting the
application. The environment value is never copied into `settings.json`, the
token store or a cache; only the variable name is stored.

## Model catalog

`ModelCatalog` exposes model discovery without requiring a model list:

- `ModelCatalog.parseModels` parses an OpenAI-compatible `GET /models` body.
  It reads `data[].id`, optionally `display_name`, `name` and `owned_by`, skips
  entries without an id, and tolerates missing or unknown fields. An empty or
  data-less response is an empty list; malformed JSON is an `AiError.ProtocolError`.
- `ModelCatalog.fetchOpenAiAsync` requests `GET <base_url>/models` (or the
  absolute `models_endpoint`), sends the key as a bearer token when one exists,
  and maps HTTP 401/403 to `AuthenticationFailure`, 429 to `RateLimited`, 5xx to
  `ServerError`, other 4xx to `InvalidRequest`, and transport failures to
  `NetworkError`. The default timeout is 10 seconds; caller cancellation
  propagates as cancellation.
- `ModelCatalog` caches results in memory per provider id, base URL and models
  endpoint. `refresh = true` bypasses the cache; `Clear` empties it. Cache keys
  contain no keys or tokens.
- `ModelCatalog.FetchAsync` dispatches by provider id:
  - `anthropic` returns `Unsupported` because Anthropic does not publish a model
    list endpoint;
  - `chatgpt-plan` with `PlanSession` credentials delegates to
    `ChatGptAuthClient.DiscoverModelsAsync`, so the plan flow makes one request
    (plus a token refresh only when needed) and filters hidden models;
  - any other provider is treated as OpenAI-compatible.

A model id is always editable manually. `ModelCatalog.manualModel` validates and
normalizes a typed id, and `ProviderSettings.ModelId` accepts it regardless of
what the catalog returns. The UI must keep the manual field enabled when the
result is `Unsupported`, empty, or an error.

## Redaction rules

- Settings JSON has no secret field, and `AiSettings.toJson` never serializes an
  environment value.
- Validation errors describe the rule broken, not the offending URL value.
- Catalog and provider errors carry the server's message; Fenix does not add
  authorization headers, keys or token values to messages.
- The in-memory model cache is keyed by provider id, base URL and endpoint only.
- Never log authorization codes, access tokens, refresh tokens, ID tokens, API
  keys, the PKCE verifier or the content of credential files.

## Studio UI wiring (P5.T8)

P5.T4 delivers the model, serialization, credential policy and catalog. The
Studio still needs a settings surface that:

1. Loads `AiSettings.load (AiSettings.defaultPath ())` and writes changes with
   `AiSettings.save`.
2. Shows the operating-system keyring as the preferred source and requires an
   explicit checkbox before setting `allow_file_fallback = true`; shows the
   fallback path and its risks when enabled.
3. Creates the token store with
   `CredentialPolicy.createStore "dev.fenix.ai" (CredentialPolicy.fromSettings settings)`
   and surfaces the `UnavailableTokenStore` error when the fallback is off.
4. Lets each provider choose `keyring`, `local_file`, `environment` or `none`;
   for `environment`, edits only the variable name and displays the current
   availability without showing the value.
5. Offers a "Refresh models" action backed by `ModelCatalog.FetchAsync` and a
   manual model id field that stays enabled for `Unsupported` results.
6. Never renders a stored key value and never passes keys to logs.

The chat panel itself (message list, streaming, model selector) remains P5.T8,
as does wiring the ChatGPT plan sign-in from [ai-chatgpt.md](ai-chatgpt.md).

## Tests

`tests/Fenix.Ai.Tests/CredentialsTests.fs` and `ModelCatalogTests.fs` cover the
settings round-trip, version and corrupt-file fallback, key and project-path
leak checks, the explicit fallback approval, Unix `0600` permissions, the
environment key source, URL validation, model parsing, HTTP 401/500, timeout,
cancellation, manual model ids and ChatGPT plan discovery reuse. They use a fake
HTTP server and never touch the network.

```bash
dotnet build src/Fenix.Ai
dotnet build tests/Fenix.Ai.Tests
dotnet run --project tests/Fenix.Ai.Tests
```

Do not use `dotnet test`; the suite is an Expecto console application.
