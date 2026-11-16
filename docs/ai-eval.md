# AI loop evaluation

## Purpose

The evaluation harness answers one question before a prompt, model or tool
change is considered an improvement:

> Does the agent still complete real Fenix tasks with deterministic evidence?

It runs the same `TaskRuntime`, worktree, registry tools, build/test runners and
`inspect_app` path used by Studio. There is no separate agent implementation.

## Run

Fake provider (deterministic, CI-safe, no tokens, no network):

```bash
dotnet run --project src/Fenix.IDE -- \
  --ai-eval evals/ai-loop.json \
  --fake \
  --output /tmp/fenix-ai-eval.json
```

Real DeepSeek provider (manual/nightly, consumes tokens):

```bash
dotnet run --project src/Fenix.IDE -- \
  --ai-eval evals/ai-loop.json \
  --output /tmp/fenix-ai-eval.json
```

The real run uses the configured `AiSettings` provider and model. It requires
an API key in the OS keyring or the provider environment variable; the key is
never written to the report.

`scripts/gates.sh` runs only the fake suite. Real-provider results are recorded
as a baseline and compared before changing the system prompt, model or tool
schemas.

## Counter app acceptance

`evals/counter-app.json` is the realistic acceptance case: DeepSeek must read a
blank Fenix project, write a counter model/update/view, and leave a building
project. It is a real-provider test, not a scripted fake:

```bash
dotnet run --project src/Fenix.IDE --   --ai-eval evals/counter-app.json   --output /tmp/opencode/counter-deepseek.json
```

The run used the configured DeepSeek keyring credential and passed the build,
`Increment`, `Decrement` and `button` checks. It is not part of the token-free
gate; the fake suite remains the CI gate.

## Manifest

`evals/ai-loop.json` is a versioned task list:

```json
{
  "version": 1,
  "tasks": [
    {
      "id": "design-accent",
      "workspace": "samples/Sample.Counter",
      "title": "Design accent",
      "objective": "Change the title color through the design schema.",
      "acceptance": "The design is valid and the title uses $accent.",
      "script": [
        [
          {
            "tool": "fenix_design_apply",
            "arguments": "{\"document\":\"MainForm.fenix.json\",\"operations\":[{\"op\":\"set\",\"id\":\"title\",\"key\":\"Color\",\"value\":\"$accent\"}]}"
          }
        ],
        [{ "tool": "fenix_inspect_app", "arguments": "{}" }],
        []
      ],
      "checks": [
        { "kind": "design_property", "path": "samples/Sample.Counter/MainForm.fenix.json", "node": "title", "key": "Color", "value": "$accent" },
        { "kind": "inspect_contains", "name": "Fenix Counter" },
        { "kind": "build" }
      ]
    }
  ]
}
```

Fields:

- `workspace`: project directory relative to the repository root.
- `objective` and `acceptance`: passed to the same agent prompt as Studio.
- `script`: fake-provider rounds. Each round is a list of `tool` calls. An
  empty round ends the agent with a final message. Real providers ignore this.
- `checks`: deterministic post-conditions.

## Checks

| Kind | Meaning |
|---|---|
| `design_valid` | `DesignerSerializer` accepts the document. |
| `design_property` | a node property has an exact value. |
| `file_contains` | a text file contains a literal string. |
| `build` | `TaskValidationRunner.build` succeeds. |
| `test` | the project's declared test runner succeeds. |
| `inspect_contains` | `inspect_app` returns a semantic node with that name. |
| `diff_scope` | changed files are limited to the declared paths. |

## Result

The output JSON contains suite, provider/model, per-task checks and pass count.
Studio's Task Center shows the same validations for an interactive task.

## Adding a case

1. Pick a small task with one observable outcome.
2. Add a check that would fail if the agent only claimed success.
3. For a fake script, use the exact tool names from `Commands.Agent.definitions`.
4. Run the fake suite and the real suite.
5. Keep the workspace isolated; never point a task at an uncommitted main tree.
