# P4 — Studio

> Status: planned. Depends on: P2. Studio is the IDE surface: projects, editor,
> build/run, diagnostics, and the command interface that makes P5 possible.

## Goal

Make Fenix Studio the daily driver for F# desktop development: real projects
(not a fixed demo), an editor that behaves like an editor, in-process
diagnostics with navigation, working Build/Run, and a command interface that
exposes every IDE operation to scripts and agents.

## Exit criteria

- [ ] Create, open and reopen projects from disk; recent projects; file tree
      operations; tabs with dirty state; settings persisted per project.
- [ ] Editor: selection, clipboard, scrollbars, multi-file tabs, search/replace
      with regex and case options, bracket matching, auto-indent.
- [ ] Completion, go-to-definition and inline diagnostics powered by
      FSharp.Compiler.Service, background and cancellable.
- [ ] Build and Run execute `dotnet` against the real project; output streams
      into the panel; Run can be stopped; exit codes reflected.
- [ ] Error list navigates to file/line/column; counts in the status bar.
- [ ] Every operation above is a command callable headlessly with JSON output,
      and the headless tests exercise the same command layer as the UI.
- [ ] `Program.fs` is split into document state, update, views and commands.

## Tasks

| ID | Task | Deliverable and acceptance | Size |
|---|---|---|---|
| [x] P4.T1 | Command interface | A command registry: each command has an id, typed parameters, validation, execution and JSON result. UI buttons/menus trigger commands; the CLI entry exposes the same registry (`dotnet run --project src/Fenix.IDE -- <command> [json]`). Record in ADR-0007. Start with: open/save/export/design ops/search. Acceptance: CLI tests calling the same handlers as UI tests. Done 2026-10-21: `src/Fenix.IDE/Commands.fs` holds `Command`/`CommandParam` metadata and `Registry.all|tryFind|execute` over `project.open`, `project.save`, `export`, `design.validate`, `design.inspect`, `design.apply`, `design.export` and `search`; `DesignCli` was factored into reusable load/save/apply/export functions and `TextSearch` is shared with the editor. CLI: `-- commands` lists `<id>\t<summary>`; `-- command <id> '<json>'` prints `{"ok":true,"command":...,"data":...}` on stdout or a failure envelope on stderr with exit 1 (usage 2, success 0); `--help`, `--design ...` and the GUI launch are preserved. The IDE export action and toolbar Export button call `Registry.execute "export"`. 12 new command tests (suite 35 green) cover listing, parameter validation, apply/export on a temp design, CLI JSON envelopes and UI/CLI handler parity. Limitation: project open/save target the single design workspace document until the P4.T3 project system; search is literal text only until P4.T8. See ADR-0007. | L |
| [x] P4.T2 | Module split and dead code | Split `src/Fenix.IDE/Program.fs` into model, update, view and command modules within the existing project; delete dead views/messages (`fileExplorer` duplicate, `rightSidebar`, unused `IdeMsg` cases) or wire them; connect or remove File/Edit/View menus; make the export reachable from the UI. Acceptance: behavior unchanged, tests green, no dead public code. Done 2026-10-21: `Program.fs` now only wires the SDL/Skia host and CLI startup; `Model.fs` holds `IdeState`, `IdeMsg`, theme, initial model and pure document helpers, `Update.fs` holds `Ide.init`/`Ide.update` with command execution injected into `updateWith`, and `View.fs` holds `IdeView.view` plus the menu, toolbar, sidebars, editor/designer split, output/errors/search panel and status bar. Deleted the duplicate `fileExplorer`/`rightSidebar` helpers, the never-dispatched `Search`/`SetStatusMessage`/`ToggleFileTree` messages, the dead `FileTreeExpanded` state and the unused `ErrorList` view (its state stays for P4.T6); removed the three no-op Archivo/Editar/Ver menu buttons so the only menu action is the wired Ejecutar. Export remains on the toolbar through `Commands.Registry.execute "export"`. IDE suite 36 green, including a new menu-action test; behavior unchanged. | L |
| [x] P4.T3 | Project system | Create/open/recent project; workspace state persisted (`.fenix/workspace.json`) independent of editor buffers; file explorer tree with new/rename/delete (path-safety validated); tabs with dirty markers and close prompts; open project file listing from `.fsproj` rather than hardcoding. Acceptance: IO tests plus manual flow. Done 2026-10-21: `ProjectSystem.fs` now discovers the single `.fsproj` (or an explicit `.fsproj` path), lists `<Compile Include>` items in declaration order, detects the design document and exposes `createProjectAt`/`openProject`/`applyFileOperation`. Workspace format is `.fenix/workspace.json` version 1 `{version,openTabs,activeFile}`, parsed with `System.Text.Json`, filtered through the same safe-relative rule, and written with a same-directory temp file plus atomic move; missing, corrupt or version-mismatched state falls back to defaults and never stores buffer text. Recents live in `LocalApplicationData/fenix/recent.json` (override `FENIX_RECENT_PATH`), are de-duplicated and capped at 10. New/rename/delete update the fsproj; path safety rejects empty, rooted, `..` and `.fenix` segments, checks the full-path prefix, then resolves symlink targets and requires the real path to remain under the real root. UI: File menu New/Open/Recent, `.fsproj`-driven explorer tree, new/rename/delete prompts, dirty `*` tabs and a Save/Discard/Cancel modal before closing a dirty tab. Commands `project.create`, `project.open` (real projects; the `.fenix.json` design branch and `project.save` design semantics are preserved) and `project.saveWorkspace` share `Commands.ProjectActions` with the UI, so `Ide.update` stays pure and IO runs only in `Cmd`s; CLI envelopes and exit codes follow ADR-0007. Nine new tests in `ProjectSystemTests.fs` cover create/open round-trip and fsproj order, workspace version/atomic/corrupt fallback, file operations and symlink escapes, close-prompt resolutions, recent cap/de-dupe, IDE workspace restore and CLI JSON (suite 45 green). Remaining manual flow: launch the IDE, create/open via dialogs and recent entries, and exercise the modal close prompt and explorer tree; no screenshot captured. | L |
| [x] P4.T4 | Build and run | Real Build/Run/Stop commands running `dotnet build`/`dotnet run` on the workspace project; stream stdout/stderr into the output panel; cancellation; exit status; disable during run; run in the workspace directory. Rework `FSharpCompiler` into a process runner used by the command layer. Acceptance: integration test building and running an exported project headlessly. Done 2026-10-27: `ProcessRunner.fs` runs `dotnet build <fsproj> --nologo` and `dotnet run --project <fsproj>` through `ArgumentList` in the project directory, pumps redirected stdout/stderr on two tasks with CRLF/partial-line splitting, per-stream ordering, a serialized callback and a bounded 2000-line buffer; cancellation kills the process tree and returns `Cancelled` with its exit code, while start failures return `Error` and exit code -1. `IdeRuntime` owns the dispatcher, active project and single token so `Ide.update` stays pure; `BuildProject`/`RunProject`/`StopProject` drive `ProcessIdle -> ProcessBuilding|ProcessRunning -> ProcessStopping -> ProcessFinished|ProcessStopped|ProcessFailed`, ignore stale run ids, reset on project switch, and disable Build/Run while active. The toolbar gains Stop, the output panel reuses `OutputPanel` with `stdout`/`stderr` markers, clear and auto-scroll, and the status bar shows the live state and exit code. Commands `build`, `run` (optional `project`) and `stop` return exit code, success, cancelled, output and summary JSON, sharing the runner with the UI; `FSharpCompiler` now delegates to it. IDE suite 54 green, adding argument/splitting/start-failure/cancellation tests, a guarded headless build-and-run integration test, state-transition and project-switch tests, and command JSON tests; the toolbar flow against a real workspace project still needs a manual screenshot check. | L |
| P4.T5 | FCS diagnostics spike | One-day spike: load the workspace project with `FSharp.Compiler.Service`, produce structured diagnostics (file, range, severity, message, code). Record ADR-0008 with the chosen path and the fallback (`dotnet build` + MSBuild diagnostic parsing). Acceptance: spike note plus ADR | M |
| P4.T6 | Background diagnostics | Implement the chosen diagnosis path: debounced compilation on edit, cancellation, structured `Diagnostic list` in the IDE model, error list with click-to-navigate, counts in the status bar, stale-result protection. Acceptance: tests with a broken and a fixed file | L |
| P4.T7 | Editor completion and navigation | Completion list from FCS at cursor, go-to-definition within the project, hover tooltips; keyboard-driven interactions (arrows, Enter, Escape); no blocking of the UI thread. Acceptance: tests using a small fixture project | L |
| P4.T8 | Search and replace upgrade | Regex, case sensitivity, whole word, scope (document/selection), results navigation; wire the existing `SearchState` flags that are currently unused. Acceptance: tests | M |
| P4.T9 | Editor chrome | Bracket matching highlight, auto-indent on Enter, current-line highlight correctness, scrollbars (from P2), per-tab undo state, external change detection with reload prompt. Acceptance: tests plus screenshots | M |
| P4.T10 | Settings | Theme (dark/light/custom), editor font and size, tab size, keybinding basics; per-user and per-project scopes; persist through the workspace store. Acceptance: round-trip tests | M |
| P4.T11 | Studio tests | Headless interaction tests: open project, edit file, see diagnostics, build, run a trivial app, navigate an error; CLI parity tests for every command. Acceptance: suite green; counts updated in `roadmap/testing.md` | L |
| P4.T12 | IDE documentation | A `docs/studio.md` guide: create project, designer flow, build/run, commands, CLI JSON schema. Keep README focused. Acceptance: doc reviewed against commands | S |

## Notes

- Local Studio rework (2026-11-06): native shell, palette/rail, contextual
  code/design/review, persisted splitters/settings, protected saves/reloads and
  close, navigable build diagnostics, local tests, approved NuGet changes and
  read-only Git are implemented. Evidence, commands and remaining limitations:
  [Studio local](../../docs/studio-local.md). This does not complete P4's FCS
  milestones or the approved integral redesign; native interaction validation
  remains separate from controller integration and offscreen GPU captures.
  Chat/agent/provider/cost/AI permissions are explicitly outside this delivery.

- The command registry is the backbone of P5: the AI layer calls commands, not
  internal functions. Keep parameters JSON-serializable and results
  deterministic.
- Diagnostics must be resilient: a crashed compiler service must not take the
  IDE down; log and surface the failure.
- `FSharp.Compiler.Service` becomes a real package reference in this phase
  (it is currently only a version entry).
- Embedded terminal design is in
  [docs/terminal.md](../../docs/terminal.md), with decisions ADR-0021 and
  ADR-0022. It is not part of P4's exit criteria until its T0 PTY gate passes.

## Verification

```bash
dotnet build Fenix.slnx -c Debug
dotnet run --project tests/Fenix.IDE.Tests
dotnet run --project src/Fenix.IDE -- --help
timeout 20s dotnet run --project src/Fenix.IDE
```
