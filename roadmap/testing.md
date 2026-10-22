# Testing Strategy

> Last updated: 2026-10-21. Counts verified by running every suite.
> Roadmap context: [ROADMAP.md](../ROADMAP.md). Baseline: [audit-2026-10-17.md](audit-2026-10-17.md).

All test projects are Expecto console applications. Run them with
`dotnet run`; `dotnet test` does not discover these tests and silently passes
with zero tests.

## Current coverage (2026-10-21)

| Project | Tests | Status |
|---|---:|---|
| `Fenix.Core.Tests` | 27 | Passing |
| `Fenix.Layout.Tests` | 145 | Passing; incremental layout and text layout |
| `Fenix.Dsl.Tests` | 32 | Passing; paint states, wrapping and truncation |
| `Fenix.Elmish.Tests` | 84 | Passing; runtime, focus, input routing, clipboard, modal focus trap, cancellable async commands and the headless interaction suite |
| `Fenix.Controls.Tests` | 361 | Passing; editing model, tokenizer, TabControl/DocumentTabs, TreeView/ListView/DataGrid, scroll panels, Dialog and interaction states |
| `Fenix.Designer.Tests` | 27 | Passing |
| `Fenix.IDE.Tests` | 35 | Passing; includes real compilation of an exported project |
| `Fenix.Platform.Tests` | 29 | Passing; SDL input mapping and services |
| `Fenix.Ai.Tests` | 46 | Passing; OpenAI-compatible and Anthropic providers plus external agent adapters against fake servers |
| **Executable total** | **786** | All green |

## Required commands

```bash
dotnet fantomas --check src/ tests/ samples/
dotnet build Fenix.slnx -c Debug

dotnet run --project tests/Fenix.Core.Tests
dotnet run --project tests/Fenix.Layout.Tests
dotnet run --project tests/Fenix.Dsl.Tests
dotnet run --project tests/Fenix.Elmish.Tests
dotnet run --project tests/Fenix.Controls.Tests
dotnet run --project tests/Fenix.Designer.Tests
dotnet run --project tests/Fenix.IDE.Tests
dotnet run --project tests/Fenix.Platform.Tests
dotnet run --project tests/Fenix.Ai.Tests
```

Filter with Expecto arguments:

```bash
dotnet run --project tests/Fenix.Layout.Tests -- --filter "Align.Stretch"
```

## Test ownership by phase

The roadmap assigns coverage growth explicitly; a feature without an acceptance
test does not exist for agents.

| Area | Owning phase | Target |
|---|---|---|
| Platform/runtime contracts (frames, input, disposal) | P1.T8 | `Fenix.Platform.Tests` and runtime tests in `Fenix.Elmish.Tests` |
| Layout invalidation queues | P1.T7 | `Fenix.Layout.Tests` |
| Text editing model, tokenizer, text layout | P2.T5..T9 | `Fenix.Controls.Tests`, `Fenix.Layout.Tests` |
| Control interaction (synthetic input) | P2.T20 | `Fenix.Controls.Tests` driven through the headless runtime |
| Designer geometry and gestures | P3.T1..T15 | `Fenix.Designer.Tests` plus CLI tests in `Fenix.IDE.Tests` |
| Studio commands, diagnostics, build/run | P4.T11 | `Fenix.IDE.Tests` |
| AI providers, agent permissions, tools | P5.* | new provider/agent suites with fake servers |
| Packaging and template smoke | P6.T2, P7.T2/T3 | template smoke test in CI |

## Current gaps

- Rendering and presentation behavior has no dedicated test project yet (P1.T8).
- SDL backend behavior is validated manually until P1 completes.
- No pixel-level visual regression tests; screenshots are reviewed manually.
- No accessibility or multi-monitor automation (P7, P8).
- Windows/macOS are not exercised in CI until P7.T1.

## Conventions

- Test files live under `tests/<Project>.Tests/` and are listed in the `.fsproj`.
- Each project has an `[<EntryPoint>]` in `Program.fs` registering its modules.
- Use descriptive `test` names and Expecto assertions (`Expect.equal`,
  `Expect.isTrue`, `Expect.hasLength`) or FsCheck for properties.
- Backend-specific tests stay behind the corresponding abstraction or backend
  project; runtime tests use headless fakes, never a native window.
- Tests that shell out (`dotnet build`) write under `/tmp/opencode` and clean
  after themselves, as `Fenix.IDE.Tests` already does.
