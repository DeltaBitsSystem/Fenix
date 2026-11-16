# AI loop evaluation

## Purpose

The evaluation harness runs the real agent against a real project. It uses the
same `TaskRuntime`, worktree/live modes, registry tools, build/test runners and
`inspect_app` path as Studio. There is no scripted provider in the acceptance
path.

## Run

The API key lives in the OS keyring or `DEEPSEEK_API_KEY`; it is never written
to the report.

```bash
dotnet run --project src/Fenix.IDE -- \
  --ai-eval evals/counter-app.json \
  --output /tmp/opencode/counter-deepseek.json
```

This consumes tokens. It is not part of `scripts/gates.sh`; run it manually
after prompt, model or tool changes.

## Counter app acceptance

`evals/counter-app.json` starts from
`evals/fixtures/CounterBlank`: a compiling Fenix project with only a model
skeleton. DeepSeek must read the project, write the counter model, update and
view, and leave a building project.

The checks are deterministic post-conditions:

- `build`: `dotnet build` succeeds;
- `file_contains`: the source contains `Increment`, `Decrement` and `button`.

The run on 2026-11-16 with the configured DeepSeek keyring credential passed all
four checks. The generated source and the validation output remain in the task
worktree until review.

## Manifest

`evals/counter-app.json`:

```json
{
  "version": 1,
  "tasks": [
    {
      "id": "counter-app",
      "workspace": "evals/fixtures/CounterBlank",
      "title": "Counter app",
      "objective": "Create a Fenix counter with model, update and view.",
      "acceptance": "The project builds and contains increment/decrement behavior.",
      "checks": [
        { "kind": "build" },
        { "kind": "file_contains", "path": "evals/fixtures/CounterBlank/Program.fs", "text": "Increment" },
        { "kind": "file_contains", "path": "evals/fixtures/CounterBlank/Program.fs", "text": "Decrement" },
        { "kind": "file_contains", "path": "evals/fixtures/CounterBlank/Program.fs", "text": "button" }
      ]
    }
  ]
}
```

Fields:

- `workspace`: project directory relative to the repository root.
- `objective` and `acceptance`: passed to the same agent prompt as Studio.
- `checks`: deterministic post-conditions; there is no script.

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

## Adding a case

1. Pick a small task with one observable outcome.
2. Add a check that would fail if the agent only claimed success.
3. Use a fixture that builds before the agent starts.
4. Run the real provider and record the result before comparing prompts/models.

Deterministic unit tests in `tests/Fenix.IDE.Tests` use fake providers internally
to test the runtime mechanics; they are not the acceptance suite.
