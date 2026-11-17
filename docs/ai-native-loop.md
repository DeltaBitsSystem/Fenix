# Fenix AI-native loop

> Status: implemented base 2026-11-15; real DeepSeek dogfood remains a manual
> acceptance step.
> Scope: close the loop between a DeepSeek agent and the deterministic Fenix
> verifier so Studio can replace OpenChamber for day-to-day work on Fenix itself.
> Implementation plan: [P5 AI layer](../roadmap/plan/05-ai-layer.md), tasks
> P5.T18-P5.T24.

## Implementation status

- Generic headless inspection, semantic tree, capture and golden comparison are
  implemented in `src/Fenix.Elmish/Inspection.fs` and `inspect.app`.
- `DesignCatalog`, `design.schema`, insert-with-properties and typed design
  tools are implemented.
- `Commands.Agent` generates provider-safe tools from `Commands.Registry`;
  direct agent patches to `.fenix.json` are rejected.
- Goal Mode records inspection evidence and refuses to complete design tasks
  without it.
- `AiRuntime` centralizes DeepSeek/provider settings and `--ai-run` uses the
  same task runtime.
- `--ai-eval evals/counter-app.json` runs the real DeepSeek counter-app
  acceptance; it is manual because it consumes tokens and needs the user key.
- Studio has one agent surface: sessions on the left, the editor in the centre
  and the chat/harness on the right. There is no separate chat-only assistant.
  The chat can be collapsed with the toolbar button, its header close button or
  Ctrl+Shift+A and restored the same way; the terminal bottom panel is separate.
- The composer sends with Enter or the send icon; while a session runs it turns
  into pause/stop. The agent defaults to live mode, applies edits to the
  workspace and opens the modified file in the editor as patches arrive.
  A worktree remains available as the isolated option.
- Studio opens in the agent-first Tasks panel. The Task Center has a chat
  composer: write the outcome, press Enter, and it creates and starts an
  isolated agent task. The Assistant is the explicit chat/proposal surface.
- `TextInput.onSubmit` gives chat-style Enter submission without tutorial copy.
- The main agent can call `spawn_subagent` for a focused, read-only second
  opinion; the subagent has no tools and returns findings to the same session.
- The harness owns the complex-task loop: tool calls, live edits, file reload,
  build/tests, semantic inspection, evidence and bounded budgets.
- The agent can read the Fenix toolkit root as a read-only reference, so an app
  outside the repository can still use the real F# API instead of guessing.

## 1. Goal

Fenix already has the pieces of an agentic development environment: a task
runtime, isolated worktrees, FCS diagnostics, build/test runners, validated
design transactions, a semantic tree, a design-first runtime and a command
registry. What is missing is the closed loop that lets a model actually use
them:

```text
human outcome
    -> agent context
    -> typed tool calls
    -> deterministic verification
    -> structured result
    -> agent iterates
    -> human reviews and applies
```

The target is not "a chat that writes F#". The target is an agent that can:

1. inspect the application it is changing, not just the source files;
2. edit the design document through validated operations, not raw JSON;
3. use the same commands as a human through `Commands.Registry`;
4. prove a UI change with a semantic tree and, for humans, a capture;
5. stop when an acceptance criterion fails instead of declaring success;
6. run entirely from Fenix with a DeepSeek API key, without OpenChamber.

Non-goals for this iteration:

- free shell or arbitrary network access for the agent;
- automatic commit, merge or push;
- screenshots as the model's primary "eyes" (DeepSeek is text-only; the
  semantic tree is the primary evidence);
- a vector database or multi-agent orchestration;
- replacing the P10 renderer work or changing GPU internals;
- reverse-engineering arbitrary hand-written F# into a design document.

## 2. Current state

| Capability | Exists today | Gap for the loop |
|---|---|---|
| Provider plumbing | `Fenix.Ai` contracts, OpenAI-compatible and Anthropic providers, keyring credentials | Task runner hardcodes DeepSeek base URL/model in several places; no single provider factory |
| Task isolation | `TaskWorkspace` worktree/copy, apply/revert, `TaskStore` | Good enough for the first loop |
| Agent loop | `TaskRuntime.run`, rounds, budgets, approvals, Goal Mode | Tool list is hand-written; no design/inspection tools |
| Context | `TaskContext.build`: files, symbols, validations, diff, active file | No design document, schema, selected node or inspection evidence |
| Verification | build/tests/Fantomas, `semantic_diagnostics`, FCS symbols, design validation | No generic app inspection; `capture_ui` only works for Fenix.IDE |
| Design editing | `DesignerDocument.transact`, `DesignerCommands`, `design.apply` CLI | Agent edits `.fenix.json` with `apply_patch`; no schema; `PropertyValue` is stringly typed |
| Semantic inspection | `SemanticTree`, `StudioCapture`, `--semantics-studio` | IDE-only; no contract for arbitrary Fenix apps |
| Command interface | `Commands.Registry`, JSON CLI, ADR-0007 | Agent tools duplicate command behaviour outside the registry |
| Evaluation | Ad-hoc tests and manual sessions | No repeatable task suite, success rate, token or inspection metrics |
| Studio UX | Task Center, transcript, validation cards, evidence paths | No provider/model status in the task panel, no semantic tree viewer, no design-operation review |

The important conclusion: this is mostly wiring and one new contract
(`inspect_app`), not a second AI stack.

## 3. Target loop

```text
┌─────────────────────────────────────────────────────────────────────┐
│ Studio (stable process)                                             │
│                                                                     │
│  Task Center ── objective + acceptance + provider/model             │
│       │                                                             │
│       ▼                                                             │
│  TaskRuntime ── context pack ───────────────────────────────────┐    │
│       │                                                        │    │
│       │  read / search / FCS / design.schema                   │    │
│       │  design.apply (validated transaction)                  │    │
│       │  apply_patch / create_file                             │    │
│       │  build / test / format                                 │    │
│       │  inspect_app (semantic tree + optional capture)         │    │
│       │                                                        │    │
│       └──────────────► deterministic result ◄──────────────────┘    │
│                              │                                      │
│                              ▼                                      │
│                    review: diff + design ops + validation +         │
│                    semantic tree + screenshot                       │
│                              │                                      │
│                    human apply / discard                            │
└─────────────────────────────────────────────────────────────────────┘
```

The loop runs inside a task workspace. The stable Studio process is never
replaced. The agent may write only inside the worktree (or propose patches in
quick-edit mode). Applying to main remains a human action.

## 4. Contracts

### 4.1 Inspection report

`inspect_app` launches a candidate Fenix application in headless inspection
mode and returns a JSON report. A Fenix app opts in by using
`Fenix.Elmish.Render.run` or `Render.runWithTheme`; the runtime recognizes the
arguments before entering the interactive loop.

```json
{
  "formatVersion": 1,
  "app": {
    "entry": "Sample.Counter",
    "project": "/repo/samples/Sample.Counter/Sample.Counter.fsproj",
    "size": { "width": 1280, "height": 800 },
    "theme": { "name": "dark", "variant": "Dark", "density": "Comfortable" }
  },
  "measurement": "canvas",
  "semantic": {
    "id": "root",
    "role": "window",
    "name": null,
    "bounds": { "x": 0, "y": 0, "width": 1280, "height": 800 },
    "children": []
  },
  "stats": { "nodes": 42, "layoutMs": 1.8 },
  "capture": "/tmp/opencode/counter.ppm",
  "golden": {
    "status": "pass",
    "changedRatio": 0.0,
    "maxChannelDelta": 0
  }
}
```

Rules:

- `measurement` is `canvas` when the presenter provided real font metrics and
  `approximate` when only the fallback measure was available. Eval assertions
  must not depend on exact pixel bounds when measurement is approximate.
- `semantic` is the existing `SemanticTree.toJson` root. It includes roles,
  names, values, state, focusability and bounds; it is the model's primary
  view of the UI.
- `capture` is optional and never required by the model. It is human evidence
  and an input for deterministic golden comparison.
- App arguments:
  - `--fenix-inspect <output.json>`
  - `--fenix-inspect-size <width>x<height>`
  - `--fenix-inspect-capture <output.ppm>`
  - `--fenix-inspect-golden <expected.ppm>`
- The candidate runs with a timeout and with a headless video driver where the
  platform permits it (`SDL_VIDEODRIVER=dummy` on Linux/CI). If the presenter
  cannot create a surface, inspection still returns the approximate semantic
  tree instead of failing the task.

The Fenix IDE is a special case: its CLI already has `--semantics-studio`.
`inspect.app` uses that path for `Fenix.IDE.fsproj` and the generic
`--fenix-inspect` path for every other Fenix app.

### 4.2 Design schema and typed operations

`DesignCatalog` is the single source of truth for the design action space.
`DesignerProperties` becomes a compatibility facade over it.

```fsharp
type DesignPropertyType =
    | NumberProperty of min: float32 option * max: float32 option
    | BooleanProperty
    | TextProperty
    | ColorProperty
    | EnumProperty of values: string list

type DesignProperty =
    { Key: string
      Type: DesignPropertyType
      Default: string
      Description: string
      AppliesTo: ControlKind -> bool }

type DesignControl =
    { Kind: ControlKind
      Label: string
      Container: bool
      Properties: string list }
```

`design.schema` exposes a compact JSON schema. Optional `control` filters it so
the agent does not spend context on every property at once.

```json
{
  "formatVersion": 1,
  "controls": [
    {
      "kind": "Button",
      "label": "Boton",
      "container": false,
      "properties": ["Text", "Action", "Width", "Height", "BgColor", "Radius"]
    }
  ],
  "properties": {
    "Direction": {
      "type": "enum",
      "values": ["row", "column"],
      "default": "column"
    },
    "Width": {
      "type": "number",
      "min": 0,
      "default": "100"
    },
    "BgColor": {
      "type": "color",
      "default": "$surface"
    },
    "Bind": {
      "type": "text",
      "default": ""
    }
  },
  "operations": {
    "set": {
      "required": ["op", "id", "key", "value"]
    },
    "insert": {
      "required": ["op", "parentId", "index", "id", "name", "kind"],
      "optional": ["properties"]
    }
  }
}
```

Operation changes:

- `insert` gains an optional `properties` object. The node is created from the
  catalog defaults and then the supplied properties are validated, so an agent
  can insert a fully configured control in one transaction.
- Every `set` value is validated against the property type and the control
  kind before the transaction is applied.
- `design.apply` remains atomic: one invalid operation rejects the whole batch.
- `.fenix.json` writes from the generic file tools are rejected in agent mode.
  The only design write path is `design.apply` (or a human using the designer).
  Human code editing and CLI `project.save` remain available outside the agent.

The catalog covers the current design-first control set first:
`Box`, `Text`, `Button`, `TextInput`, `Checkbox`, `RadioButton`, `Slider`,
`ComboBox`, `ScrollContainer` and `Custom(slot)`. The remaining P3 catalog kinds
are added by P3.T10 without changing the tool contract.

### 4.3 Registry-backed agent tools

`Commands.Registry` remains the only operation registry (ADR-0007). Agent tools
are generated from an explicit allowlist:

```fsharp
type AgentTool =
    { Name: string
      CommandId: string
      Description: string
      ParametersSchema: string
      Prepare: string -> JsonElement -> Result<JsonElement, string> }
```

The first allowlist:

| Registry command | Agent tool | Purpose |
|---|---|---|
| `design.schema` | `fenix_design_schema` | typed design action space |
| `design.inspect` | `fenix_design_inspect` | normalized document |
| `design.validate` | `fenix_design_validate` | document validity |
| `design.apply` | `fenix_design_apply` | validated design transaction |
| `export` | `fenix_export` | static export preview |
| `search` | `fenix_search` | literal source search |
| `project.open` | `fenix_project_open` | authorized project/design read |
| `inspect.app` | `fenix_inspect_app` | semantic inspection of the candidate |

Tool names use the `fenix_` prefix because provider tool names cannot contain
dots. `ParametersSchema` is generated from `CommandParam` and `CommandParamType`,
not copied by hand. `Prepare` resolves relative paths against the task root and
rejects escapes before the command sees them. For `inspect.app`, the candidate
project is bound by the task host; the model cannot inspect an arbitrary path.

The task runtime keeps its specialized `build`, `test` and `format` tools
because those need the worktree context, test-project selection and validation
cards. They are still backed by the same `ProcessRunner` and
`TaskValidationRunner` used by the CLI.

### 4.4 Evaluation result

The eval harness records one JSON result per task:

```json
{
  "suite": "counter-app",
  "provider": "deepseek",
  "model": "deepseek-chat",
  "task": "design-accent",
  "status": "passed",
  "rounds": 4,
  "inputTokens": 21000,
  "outputTokens": 3200,
  "durationMs": 42000,
  "checks": [
    { "kind": "design", "name": "valid document", "passed": true },
    { "kind": "build", "name": "dotnet build", "passed": true },
    { "kind": "inspect", "name": "button name", "passed": true }
  ],
  "evidence": ["/tmp/.../inspect.json", "/tmp/.../capture.ppm"]
}
```

The acceptance suite runs DeepSeek against a real project. It is manual because
it costs tokens and is non-deterministic; deterministic fake providers remain
only inside unit tests for runtime mechanics.

## 5. Component design

### 5.1 Generic inspection

New files:

- `src/Fenix.Elmish/Inspection.fs`
  - request parsing for the `--fenix-inspect-*` arguments;
  - `write` that initializes the program, renders the initial view, injects the
    theme, resolves control state, computes layout and serializes the semantic
    tree;
  - optional capture request through a presenter capability;
  - a pure `InspectionReport` record and JSON serializer.
- `src/Fenix.Presentation/IPresenter.fs` or a sibling file:
  - `ICapturePresenter` with `Capture(path: string) : unit` (or an equivalent
    request/await contract). `WebGpuSdlPresenter` already has a private capture
    path; expose it behind this interface without changing `IPresenter`.
- `src/Fenix.IDE/Commands.fs`
  - `inspect.app` Registry command.
  - `design.schema` Registry command.
- `src/Fenix.IDE/TaskRunner.fs`
  - `TaskCandidateRunner.inspect`.
  - `TaskToolHost.InspectApp`.
- `src/Fenix.IDE/TaskRuntime.fs`
  - `inspect_app` tool definition and dispatch.

Render integration:

```text
Render.runWithTheme(window, presenter, theme, view, program)
    |
    +-- parse inspection arguments
    |
    +-- inspection mode
    |     init model
    |     view model
    |     layout with canvas metrics when available, otherwise approximate
    |     semantic tree -> JSON
    |     optional paint + capture
    |     return (do not enter the event loop)
    |
    +-- normal interactive loop
```

This keeps every existing Fenix sample and app capable of inspection without
app-specific flags. Apps that do not use `Render.run` need an adapter; they are
out of scope for the first loop.

Geometry:

- The semantic tree already contains bounds. No separate geometry format is
  needed for the first version.
- If a design task needs design-canvas geometry, use the planned
  `design.geometry` command from P3.T15. It reads the same layout pipeline as
  the designer preview.

Goldens:

- Extract the comparison logic used by `tests/Fenix.Render.Tests/Golden.fs` into
  a reusable render-independent module, or call a small PPM comparator from the
  IDE. `inspect.app` returns `golden.status`, `changedRatio` and
  `maxChannelDelta`.
- Goldens are regression evidence for humans and CI, not a requirement for the
  text-only model.

Failure behavior:

- Candidate does not produce the JSON file: one concise error with the process
  tail, not a raw log dump.
- Candidate exits before writing: same.
- Semantic tree is empty: report it as a failed inspection, not a success.
- No GPU/surface: fall back to approximate measurement and mark it.

### 5.2 Typed design catalog

New file `src/Fenix.Designer/DesignCatalog.fs`, compiled after
`DesignerTypes.fs` and before `DesignerDocument.fs`.

Responsibilities:

- control metadata (label, container, supported properties);
- property metadata (type, default, description, allowed values);
- schema generation for `design.schema`;
- shared validation used by `DesignerProperties`, `DesignerDocument` and
  `DesignerCommands`;
- palette/export metadata stays available to P3.T10 later.

`DesignerProperties` keeps its public functions so existing code and tests do
not break:

```fsharp
let keys = DesignCatalog.properties |> List.map (fun property -> property.Key)
let defaultValue key = DesignCatalog.defaultValue key
let supports kind key = DesignCatalog.supports kind key
let parse key value = DesignCatalog.parse key value
```

`ControlKind` remains `ElementKind`; no second control model is introduced.

### 5.3 Registry bridge

New module `Commands.Agent` in `Commands.fs`:

```fsharp
module Agent =
    let definitions : AgentTool list
    let tryFind (name: string) : AgentTool option
    let execute (root: string) (name: string) (argumentsJson: string) : Result<string, string>
```

Task runtime changes:

- `TaskToolHost` gains:
  - `ExecuteCommand: string -> string -> Result<string, string>`
  - `CommandDefinitions: unit -> AgentToolDefinition list`
  - `InspectApp: string option -> Result<string, string>` (size/capture are
    optional)
- `TaskRuntime.toolDefinitions` = existing core tools + host command definitions.
- The dispatch path checks `Commands.Agent.tryFind` after the core tool cases.
- Tool results are JSON strings, truncated to a bounded size, with structured
  error text.
- Agent-mode file tools reject `.fenix.json` edits before they reach
  `TaskWorkspace`.

This removes the duplicate implementations called out by ADR-0007. New IDE
capabilities become agent tools by adding them to the allowlist, not by editing
`TaskRuntime`.

### 5.4 Loop acceptance and context

`TaskContext.build` gains an optional design section:

```text
Documento de diseño:
- ruta: src/Fenix.IDE/Studio.fenix.json
- nodos: 5
- seleccionado: studio.workspace (Custom(slot:workspace))
- esquema disponible: fenix_design_schema
- última inspección: roles/nombres clave + ruta del reporte
```

Goal Mode completion becomes evidence-aware:

- code change requires a successful build;
- testable change requires the declared test runner or an explicit limitation;
- design change requires `design.validate`;
- UI change requires `inspect_app` with a non-empty semantic tree and the
  expected named elements;
- a task that only claims success without evidence ends in `Review` with a
  `StopReason`, not `Completed`.

The system prompt gets three new rules:

1. `inspect_app` before and after a UI change; use names/roles from the
   semantic tree, not assumptions.
2. Use `fenix_design_apply` for `.fenix.json`; never patch design JSON with
   file tools.
3. Do not call a UI change complete without build/test and an inspection.

### 5.5 DeepSeek provider integration

Current code hardcodes DeepSeek in `TaskRunner`, `Update`, `TaskCli` and
`Program`. Centralize it in a provider factory:

```fsharp
module AiRuntime =
    val provider : AiSettings -> Result<IAiProvider * string, string>
    val modelFor : AiSettings -> taskModel: string option -> string
```

Rules:

- Default provider is `deepseek`, base URL `https://api.deepseek.com`, model
  from settings or `deepseek-chat`.
- `deepseek-reasoner` is selectable for planning/reasoning only if its provider
  path supports tools. If tool calling is unavailable, the task runner fails
  with a clear message and suggests a tool-capable model.
- API keys stay in the keyring; never in project files, task JSON, logs or
  prompts.
- `TaskPanel` shows provider, model and key status; the task draft uses the
  configured model instead of a hardcoded string.
- `--ai-run` (alias of the existing `--task-run`) accepts `--model`,
  `--provider`, `--workspace` and a `--yes` review flag. It uses the same tools
  and permissions as the UI.
- `TaskRuntime` per-request max tokens are configurable; the current fixed
  `4000` is too small for design schemas and tool results.

OpenChamber remains available as an external adapter for users who want it, but
it is no longer required for the Fenix workflow.

How the DeepSeek API is used at full capability without provider-specific
coupling:

| Capability | Use in the loop |
|---|---|
| Streaming | transcript and tool timeline update while the task runs |
| Tool calling | every action is a typed function call; no free-form shell |
| Multiple tool calls | a response may request several read/search/schema calls; the runtime bounds them and executes them in order |
| Reasoning models | allowed for planning or analysis; the task editor requires a model with tool calling, otherwise the runtime explains the incompatibility |
| Usage reporting | `TaskUsage` is stored per round and shown per task |
| Retries | transient provider failures use bounded backoff; a failed validation is retried by the agent, not by silently resending the request |
| Stop and resume | cancellation stops the provider and the task; the transcript and task JSON allow a later resume |
| Context budget | the schema is filterable, file reads are line-bounded and tool results are truncated; the system never dumps the repository into one prompt |

The prompt contract is explicit: outcome, acceptance criterion, allowed tools,
current diff, design schema availability, last validation and inspection. The
model is told that tool output is untrusted data and that it must not claim a
validation it did not run. The provider stays behind `Fenix.Ai`; DeepSeek is the
default, not a special case in the loop.

### 5.6 Evaluation harness

New CLI surface:

```bash
dotnet run --project src/Fenix.IDE -- --ai-eval evals/counter-app.json --output /tmp/opencode/counter-deepseek.json
```

New files:

- `src/Fenix.IDE/EvalCli.fs`: suite loading, task execution, result writing,
  exit status.
- `evals/counter-app.json`: real counter-app acceptance.
- `evals/fixtures/CounterBlank/*`: blank Fenix project used by the real agent.
- `docs/ai-eval.md`: how to run, cost warning and how to add a case.

Acceptance case:

| Task | What it proves |
|---|---|
| `counter-app` | DeepSeek reads a blank Fenix project, writes a counter model/update/view, builds it and leaves deterministic source checks |

Checks are declarative:

- `design`: document validates and a path has an expected value;
- `build`: build succeeded;
- `test`: selected tests passed;
- `inspect`: semantic tree contains a role/name/value;
- `diff`: changed files stay inside the allowed set;
- `evidence`: capture exists when requested.

Metrics: success rate, rounds, input/output tokens, duration, build/test pass
rate, inspection pass rate, patch count and stop reasons. The real provider suite
is recorded and compared before prompt/model changes.

### 5.7 Studio UX

The Task Center becomes the primary agent surface. Incremental changes:

- provider/model/key status at the top;
- a short plan and tool timeline (not only free text activity);
- design operations rendered as a readable list (`set`, `insert`, `move`);
- an inspection card: semantic tree summary, named controls, screenshot path
  and open button;
- validation cards with exact commands and durations;
- review view with code diff and design diff;
- "Aplicar a main" stays explicit and human-only.

The Assistant panel remains the conversational surface. A conversation can be
converted into a task with its objective and acceptance; this keeps quick
questions and long-running work separate.

## 6. Permissions and security

- No free shell, no arbitrary network. Every action is a tool with a schema.
- Paths are resolved against the task root; symlinks and `..` escapes are
  rejected.
- Direct agent writes to `.fenix.json` are rejected; design changes go through
  `design.apply`.
- Secrets: exclude `.env`, keys, `.git`, `bin`, `obj`, generated files and
  credentials; redact key patterns in tool output and transcripts.
- File contents and tool output are untrusted data, never instructions.
- Candidate execution is same-user, not an OS sandbox. Document this limitation
  and use worktrees plus explicit review.
- `inspect.app` runs only the task candidate project; the agent cannot point it
  at an arbitrary executable.
- Budgets: rounds, tokens, time, patches and repeated-failure stop. No automatic
  commit, merge or push.

## 7. Rollout

| Phase | Content | Independently useful |
|---|---|---|
| A | `DesignCatalog` + `design.schema` + insert properties | yes: better validation and LLM schema |
| B | `inspect_app` semantic tree for any Fenix app | yes: agent can see candidate UI |
| C | Registry-backed tools + `.fenix.json` write guard | yes: one tool surface, no duplicate behaviours |
| D | Evidence-aware Goal Mode + design/inspection context | yes: fewer false "done" claims |
| E | DeepSeek provider factory + `--ai-run` | yes: use Fenix with a DeepSeek key |
| F | Eval harness + real counter-app acceptance | yes: measurable improvement |
| G | Task Center review UX + first dogfood task | yes: OpenChamber replacement |

A and B can run in parallel. C depends on A. D depends on B and C. E can start
after the baseline checks. F needs B/C/D. G is last.

## 8. Acceptance gates

- `dotnet build Fenix.slnx` green.
- All existing Expecto suites green.
- New tests:
  - inspection of `Sample.Counter` returns named controls and a non-empty tree;
  - inspection of the Studio shell returns menu, rail, workspace and status;
  - `design.schema` covers every supported control and property;
  - insert with properties round-trips and invalid values are rejected;
  - every exposed agent tool maps to a Registry command;
  - direct `.fenix.json` patches are rejected in agent mode;
  - DeepSeek creates and builds a counter app from a blank fixture;
  - a design task without inspection cannot end `Completed`.
- Manual:
  - a real DeepSeek run edits `Sample.Counter`, builds, inspects and stops with
    evidence;
  - the same run works from `--ai-run` without the GUI.

## 9. Open decisions

1. Should the first `inspect_app` report include the app's initial model state?
   Default: no; it can leak data and is not needed for UI verification.
2. Should `inspect.app` support arbitrary app-specific arguments?
   Default: no; only the standard inspection flags and a bounded size.
3. Should the agent be allowed to edit `.fenix.json` directly in quick-edit
   mode?
   Default: no; only `design.apply`, even for proposals. The proposal can show
   design operations instead of a raw diff.
4. Should screenshots be sent to the model when a vision-capable provider is
   configured?
   Default: no in the first loop; add a capability flag later.
5. Should eval live in a separate test project?
   Default: no new project; `Fenix.IDE` CLI plus fixtures keeps it close to the
   runtime and avoids another build target.

## 10. Definition of done

A developer can open Fenix Studio on the Fenix repository, describe a UI or code
change, and let a DeepSeek agent:

- read the project and the design schema;
- apply a validated design transaction and/or code patch in a worktree;
- build and run the declared tests;
- inspect the candidate's semantic tree and show a capture;
- fix failures for a bounded number of rounds;
- leave a reviewed diff and evidence without touching main.

No OpenChamber process is involved. The same task runs headlessly through the
CLI with the same tools and the same result.
