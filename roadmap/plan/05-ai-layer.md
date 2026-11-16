# P5 — AI Layer

> Status: in-progress. Depends on: P4 for command/tool plumbing (provider core may
> start after P0). This is the OpenChamber replacement: an agent that operates
> the same project through the same commands as the human, inside Fenix Studio.
>
> Fastest-delivery order for subscription usage: P5.T16 external agent
> adapters (works today with ChatGPT plans through official first-party CLIs)
> before P5.T2 provider plumbing and P5.T17 official
> Sign in with ChatGPT plan usage.

## Goal

A provider-neutral, BYOK AI layer where an agent can read the workspace, propose
reviewable changes, apply them through the same validated commands the UI uses,
and run builds/tests — with explicit permissions, visible costs, transcripts,
and a headless mode for automation. Users can pay per token with any API key,
run local models, or spend an eligible ChatGPT plan allowance through OpenAI's
official Sign in with ChatGPT flow. The same layer is used to develop Fenix
itself (dogfooding).

## Exit criteria

- [ ] Configure any OpenAI-compatible endpoint or Anthropic key or local server
      (Ollama, llama.cpp, vLLM, LM Studio); keys live in the OS keyring.
- [ ] ChatGPT Plus/Pro plan usage works through the official Sign in with
      ChatGPT flow for this open-source, locally hosted app (P5.T17), including
      caps display, error recovery and disconnect handling.
- [ ] Subscription-backed first-party agent CLIs (Codex CLI and peers) can be
      used as external agents without Fenix handling their credentials
      (P5.T16).
- [ ] Chat with streaming, tool calls, stop/retry, model selector and sessions.
- [ ] Agent file edits appear as reviewable diffs; apply/revert per file;
      commands require approval with the exact command shown.
- [ ] Agent can run Build/Tests and iterate on failures.
- [ ] Every agent action is reproduced by a CLI command with JSON output; a
      full session can run headless.
- [ ] Token usage and estimated cost are visible per message and per session.
- [ ] The AI layer can complete a roadmap task in this repository end to end
      (edit, test, commit message) with human review.

## Tasks

| ID | Task | Deliverable and acceptance | Size |
|---|---|---|---|
| [x] P5.T1 | Contracts and ADR | `Fenix.Ai` contracts: message model (system/user/assistant/tool), streaming events, tool definitions and results, usage, provider info, errors. ADR-0009 records: BYOK only, no subscription assumptions, local-first support, no telemetry. Acceptance: contracts compile with a fake provider test. Done 2026-10-17: `Fenix.Ai` contracts and accepted ADR-0009 landed with a fake-provider streaming and tool round-trip test. | M |
| [x] P5.T2 | OpenAI-compatible provider | Streaming chat completions with tool calling against any base URL; retries with backoff on transient errors; cancellation; error mapping. Tests use a fake HTTP server. Acceptance: provider suite green. Done 2026-10-18: streaming OpenAI-compatible provider with SSE parsing, bounded retries, cancellation and error mapping; fake-server tests green. | M |
| [x] P5.T3 | Anthropic provider | Same contract via the Messages API with tool use; fake-server tests. Acceptance: provider suite green. Done 2026-10-19: Anthropic Messages provider with streaming, tool use and tool results, bounded retries, cancellation and error mapping; fake-server tests green. | M |
| [x] P5.T4 | Credentials and model catalog | OS keyring integration (Secret Service/libsecret on Linux, DPAPI on Windows, Keychain on macOS) with explicit fallback to a user-approved local file; provider settings UI; model list fetch where the API supports it; manual model id entry always possible. Acceptance: keys never written to project files or logs (test) Done 2026-10-27: `Fenix.Ai/Credentials.fs` adds `CredentialPolicy` (keyring first, explicit `allow_file_fallback`, project-path refusal), the `AiSettings`/`ProviderSettings` v1 JSON schema under `AiSettings.defaultPath()` (`version`, `active_provider`, `allow_file_fallback`, `providers[].id/display_name/base_url/model_id/key_source/environment_variable/chat_endpoint/models_endpoint/model_hints`), URL and model-id validation, atomic owner-only writes, corrupt/newer-version fallback to empty, and call-time environment keys that are never persisted. `TokenStore` now refuses the plain-file fallback unless approved and returns an explanatory `UnavailableTokenStore` otherwise. `Fenix.Ai/ModelCatalog.fs` fetches `GET <baseUrl>/models` with bearer auth, maps 401/500/transport/timeout to `AiError`, parses `data[].id` tolerantly, caches only in memory with explicit refresh, returns typed `Unsupported` for Anthropic, reuses `ChatGptAuthClient.DiscoverModelsAsync` for ChatGPT plan models, and keeps manual ids available through `ModelCatalog.manualModel`. 19 new fake-server tests (10 credentials, 9 catalog) bring the Fenix.Ai suite to 119 green; leak tests prove settings and errors contain no key and default paths stay under the user profile. `docs/ai-settings.md` documents keyring behavior, fallback risks, schema, env keys, catalog and redaction. Studio settings UI remains deferred to P5.T8. | M |
| P5.T5 | Agent runtime | Session store (transcripts under the user profile, per workspace), context assembly (selected files, designer document, diagnostics, git-less workspace map), token budget with pruning, tool registry, permission policy engine, audit log of every action. Acceptance: unit tests for permissions, pruning, transcript round-trip | L |
| P5.T6 | Core tools | Tools: read file, write file (proposal), search workspace, run command (approved), design operations (through `DesignCli` transactions), build/test/run (through P4 commands). Every tool validates inputs and returns structured results. Acceptance: per-tool tests with a temp workspace | L |
| P5.T7 | Diff review | Proposed file edits rendered as diffs; accept/reject per file; apply creates the edit through the same file layer as the editor; revert restores; design edits shown as document operations. Acceptance: UI tests plus screenshots | L |
| P5.T8 | Chat panel | Studio panel: message list with streaming, tool-call cards with status, stop/retry, model selector, session switcher, cost display; keyboard shortcuts; errors surfaced with provider context. Acceptance: interaction tests | L |
| P5.T9 | Inline actions | Context actions: fix error from the error list, explain selection, generate a form from a prompt into the designer, improve this control's properties. Each maps to a command so it is scriptable. Acceptance: one test per action | M |
| P5.T10 | Headless agent | `dotnet run --project src/Fenix.IDE -- ai run "<prompt>" --workspace <dir> [--yes]` with the same permissions and the same tools; structured final report; suitable for CI. Acceptance: headless test driving a mock provider | M |
| P5.T11 | Cost visibility | Token accounting per provider; editable price table; per-session totals; warning threshold; no data leaves the machine except provider calls. Acceptance: accounting tests | S |
| P5.T12 | Local models | Presets and documentation for Ollama, llama.cpp server, vLLM, LM Studio (OpenAI-compatible); offline end-to-end test against a fake local server. Acceptance: documented commands plus test | M |
| P5.T13 | Evaluation harness | Task suite (design edit, file edit, failing test fix, small feature) executed against mock and real providers; records success rate and failures; used before provider/prompt changes. Acceptance: harness runs and reports | M |
| P5.T14 | Dogfooding workflow | Documented workflow for using the agent on the Fenix repository itself: roadmap task in, reviewed commit out; prompt-injection considerations (treat file contents as untrusted); permission defaults for this repo. Acceptance: one roadmap task completed this way, documented | M |
| P5.T15 | Documentation and privacy | `docs/ai.md`: providers, keys, permissions, transcripts, privacy, limitations, subscription caveats. Acceptance: reviewed against behavior | S |
| [x] P5.T16 | External agent adapters | Run subscription-backed coding agent CLIs as external agents through an adapter registry that detects installed tools — Codex CLI (official OpenAI plan usage) plus opencode (this project's own daily workflow), Claude Code and Gemini CLI as peers — launches the selected agent in the workspace, streams its output into the Studio panel, surfaces its diffs through P5.T7 review, and keeps credentials entirely inside the external tool. Evaluate OpenAI's documented Codex app-server mode as the structured alternative to scraping CLI output. This is the fastest path to spending a ChatGPT plan inside Fenix and can start right after P0 as a CLI/panel-only slice. Acceptance: a session driven by an installed agent CLI completes a file edit with review, with tests using a fake external agent. Done 2026-10-20: `Fenix.Ai/AgentAdapters.fs` provides pure adapter metadata and command construction for `codex`, `opencode`, `claude` and `gemini` (executable, display name, workspace launch arguments, capabilities, external credential ownership), PATH detection with executable-bit checks, and `AgentRunner.run`: streamed stdout/stderr callbacks, cancellation that kills the process tree, timeout handling, exit status, duration, captured output and before/after workspace snapshots rendered as per-file unified diffs, enriched with `git status --porcelain` when the workspace is a repository. Fake-CLI tests cover detection with and without installed tools, streamed success, nonzero exit, cancellation, timeout and added/modified/deleted change capture; no network or real agent CLI is needed. Credentials stay entirely with the external CLI, which owns its own login. Remaining for Studio: a P4 panel calls `AgentAdapters.detectIn` and `AgentRunner.run`, maps `OnOutput` to transcript messages, cancels by passing a `CancellationToken` to `AgentRunner.run` and feeds `AgentRunResult.Changes` into P5.T7 review. Codex app-server evaluated but not adopted: it offers JSON-RPC 2.0 over stdin/stdout with JSONL thread/turn/item events and approval requests, which removes text scraping for Codex; it is deferred because it covers only Codex and adds a stateful protocol, while the adapter record can host a future protocol variant alongside CLI line streaming. | L |
| [x] P5.T17 | Sign in with ChatGPT plan usage | Implement OpenAI's official open-source flow (`developers.openai.com/siwc/token-sharing-open-source`): dynamic client registration, PKCE sign-in with "Continue with ChatGPT" UI, scopes including `chatgpt.tokens.use.direct`, persisted `ext_agent_host_id` (UUIDv4 or JWK thumbprint URI), tokens in the OS keyring, model discovery per plan, and plan-funded Responses API calls under its constraints: `store: false`, `stream: true`, no explicit system-role message items, sampling fields omitted, and no unsupported tools (file search, code interpreter, image generation, hosted MCP, tool_search). Handle the error model: 429 `subscription_sharing_usage_limit_exceeded` (app cap, shared 5-hour window on Plus, or empty plan — cannot be distinguished; pause, link to Settings > Usage, fall back), 403 `subscription_sharing_user_not_eligible`, and revoked sessions detected through failed refresh/requests; revoke the refresh token on sign-out; plan-funded exhaustion never falls back silently — Fenix routes to API key or local per the user's configured policy. Acceptance: end-to-end manual validation with a Plus account plus fake-server tests covering every error branch. Done 2026-10-21: `Fenix.Ai/TokenStore.fs` adds `ITokenStore` with in-memory, owner-only atomic file, Linux `secret-tool`, macOS `security` and Windows DPAPI backends. `ChatGptAuth.fs` implements dynamic registration, PKCE S256, persisted UUIDv4 `ext_agent_host_id`, ID-token JWKS/claim validation, code exchange, refresh rotation, revocation on sign-out, model discovery, and typed `ChatGptError` mappings for 429 usage limits (clear message plus Settings > Usage link; no retry or silent fallback), 403 ineligible accounts, revoked sessions, scope, callback and protocol failures. `ChatGptProvider.fs` enforces `store: false`, `stream: true`, system-to-`instructions`, omitted sampling and unsupported fields, function-only tools under a namespace, rejects hosted/unsupported tools before sending, and maps Responses SSE text, tool calls, usage and failures. Fake-server and RS256 tests cover every typed error branch (56 new tests: 43 auth, storage and error mapping, 13 provider); the Fenix.Ai suite is green at 100 tests. `docs/ai-chatgpt.md` documents the flow, storage, constraints and Studio wiring. Remaining: manual end-to-end validation with a real Plus account (sign-in, live JWKS, model list, tool call, usage limit, sign-out revocation) and Studio wiring in P5.T8/P4.T1. | L |

## Agentic loop completion (2026-11-15)

Baseline: `TaskRuntime`, `TaskRunner`, `TaskWorkspace`, `TaskStore` and
`TaskPanel` already implement most of P5.T5/T6, and `--task-run` is a first
headless path. The remaining gap is not another agent stack; it is the closed
loop described in [docs/ai-native-loop.md](../../docs/ai-native-loop.md):
the agent cannot inspect an arbitrary Fenix app, cannot edit the design through
a typed schema, and does not use the command registry as its tool source.
P5.T18-P5.T24 close that gap. P5.T18 and P5.T19 may run in parallel; P5.T20
depends on P5.T19.

| ID | Task | Deliverable and acceptance | Size |
|---|---|---|---|
| [x] P5.T18 | Generic app inspection | Add `Fenix.Elmish/Inspection.fs` and a `--fenix-inspect <json>` runtime mode that renders the initial view headlessly and serializes the existing `SemanticTree` with theme, size, measurement kind and optional capture/golden status. Add `ICapturePresenter` as a presentation seam (implemented by `WebGpuSdlPresenter`), `inspect.app` to `Commands.Registry`, `TaskCandidateRunner.inspect`, and an `inspect_app` task tool. Use `--semantics-studio` for `Fenix.IDE.fsproj`; use the generic path for every other Fenix app. Acceptance: `dotnet run --project samples/Sample.Counter -- --fenix-inspect /tmp/counter.json` returns `Fenix Counter`, the count and the action buttons; the Studio shell returns menu, rail, workspace and status; agent tests can read the report; no interactive window is required. | L |
| [x] P5.T19 | Typed design catalog and schema | Add `Fenix.Designer/DesignCatalog.fs` as the source of truth for control kinds, typed property metadata, defaults and allowed values; make `DesignerProperties` delegate to it. Add an optional `properties` object to `insert` operations and validate it transactionally. Expose `design.schema` as a Registry command (with an optional control filter) and expose `design.inspect`, `design.validate` and `design.apply` as typed agent tools in P5.T20. Acceptance: every default is valid; every supported control appears in the schema; invalid keys/values are rejected before mutation; insert-with-properties round-trips; existing design documents and designer/runtime parity tests stay green. | M |
| [x] P5.T20 | Registry-backed agent tools | Add `Commands.Agent` with an explicit allowlist mapping Registry command ids to provider-safe tool names (`fenix_design_apply`, `fenix_inspect_app`, ...). Generate parameter schemas from `CommandParam` and resolve relative tool paths against the task root. Extend `TaskToolHost`/`TaskRuntime` to execute those tools. Reject direct `.fenix.json` writes from `apply_patch`/`create_file` in agent mode; design changes must use `design.apply`. Acceptance: tool definitions are generated, every exposed tool has a CLI parity test, a fake-provider task can apply a design operation and inspect the result, and no new capability needs a second implementation in `TaskRuntime`. | M |
| [x] P5.T21 | Evidence-aware agent loop | Extend task context with the design document, selected node, schema availability and latest inspection. Make Goal Mode completion evidence-aware: code needs build, tests need the declared runner or an explicit limitation, design needs `design.validate`, UI needs `inspect_app` with a non-empty semantic tree. Update the system prompt to require design operations and semantic inspection. Acceptance: fake-provider tasks that skip evidence stop in `Review` with a reason; a task with build/test/design/inspection evidence can complete; no task can claim a UI change without an inspection report. | M |
| [x] P5.T22 | DeepSeek provider factory and headless agent | Centralize provider construction from `AiSettings`: provider id, base URL, model, keyring lookup and model capabilities. Remove hardcoded `deepseek-flash`/base URLs from `TaskRunner`, `Update`, `TaskCli` and `Program`. Add `--ai-run` (alias of the task runner) with model/provider/workspace flags and a `--yes` review mode. Default to `deepseek-chat`; allow `deepseek-reasoner` only when tool calling is supported, with an explicit error otherwise. Acceptance: fake-provider tests cover provider/model selection and key absence; `--ai-run` uses the same TaskRuntime and tools as the UI; a manual DeepSeek smoke run succeeds; keys never appear in settings, task JSON, logs or prompts. | M |
| [x] P5.T23 | Evaluation harness | Add `src/Fenix.IDE/EvalCli.fs`, `evals/ai-loop.json`, fixtures and `docs/ai-eval.md`. Support a deterministic fake provider for CI and a real DeepSeek provider for manual/nightly runs. Tasks: design property edit, failing Expecto test fix, design slot insertion, Studio shell change. Checks: design validation, build, tests, inspection assertions, diff scope and evidence. Record success rate, rounds, tokens, duration and stop reasons. Acceptance: the fake suite reports four passing tasks in CI; a real DeepSeek baseline is recorded with the same manifest; prompt/model changes compare against the baseline. | L |
| [x] P5.T24 | Agent review UX and dogfooding | Extend `TaskPanel` with provider/model/key status, a tool timeline, design-operation review, semantic-tree summary and capture/evidence links. Keep apply-to-main human-only. Document the first Fenix-on-Fenix workflow and complete one real task through Studio using only the internal DeepSeek agent. Acceptance: UI tests/screenshots for the new review surface; a documented task changes Fenix itself, passes build/tests/inspection and is applied after human review; no OpenChamber process is used. | L |

Implementation note (2026-11-15): P5.T18-P5.T24 landed. The fake evaluation
suite is part of `scripts/gates.sh`; P5.T24's real DeepSeek dogfood run remains a
manual acceptance step because it needs a user credential and a reviewed change.

## Notes

- Provider neutrality is structural: no provider-specific types above the
  provider package. The agent layer speaks only the Fenix.Ai contracts.
- Subscription usage: OpenAI officially supports spending an eligible ChatGPT
  Plus/Pro plan inside open-source, locally hosted apps through Sign in with
  ChatGPT plan usage (scope `chatgpt.tokens.use.direct`). This is the supported
  route for subscriptions; consumer subscriptions still do not act as API
  credentials for arbitrary providers. Other providers are supported the same
  way only where they document an equivalent official flow.
- Plan usage mechanics to respect: per-app weekly caps are set by the user in
  ChatGPT settings and are a cap, not a reserved pool; Plus shares one 5-hour
  window across connected apps; credit use is off by default and can trigger
  card charges if enabled with automatic purchases — Fenix must never enable it
  and must surface caps clearly.
- Agent edits are transactions: one accepted diff equals one undo entry in the
  editor and one entry in the audit log.
- Security baseline: keys never logged; command approvals show exact argv;
  writes outside the workspace require explicit confirmation.

## Verification

```bash
dotnet build Fenix.slnx -c Debug
dotnet run --project tests/Fenix.IDE.Tests
dotnet run --project src/Fenix.IDE -- ai models list
dotnet run --project src/Fenix.IDE -- ai run "summarize this workspace" --workspace .
```
