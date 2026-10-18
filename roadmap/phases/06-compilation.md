# Phase 6: Compilation & Debugging

> Historical: superseded by [ROADMAP.md](../../ROADMAP.md) and [roadmap/plan/](../plan/). Kept for traceability.

> Last updated: 2026-08-10
> Status: planned

Background compilation, error reporting, and step-through debugging.

---

## Overview

**Duration**: 3-4 weeks (1 developer) | **AI-automatable**: 35% | **Risk**: High

The existing `FSharpCompiler.fs` uses `dotnet build` via process execution. This phase adds in-process type checking with `FSharp.Compiler.Service`, background compilation with debouncing, inline error squiggles, and a debugger with breakpoints.

**Existing foundations** (do not redefine):
- `CompileResult`, `CompileError`, `ErrorSeverity` — `src/Fenix.IDE/FSharpCompiler.fs:8`
- `FSharpCompiler.checkProject` — `src/Fenix.IDE/FSharpCompiler.fs:48`
- `FSharpCompiler.compileAndRun` — `src/Fenix.IDE/FSharpCompiler.fs:114`
- `ErrorListState` — `src/Fenix.IDE/ErrorList.fs:10`
- `ErrorList.create` — `src/Fenix.IDE/ErrorList.fs:22`
- `FSharp.Compiler.Service` v43.9.300 — `Directory.Packages.props:16`

---

## 6.1 F# Compiler Service Integration

**Duration**: 1 week | **AI-automatable**: 40%

In-process type checking using `FSharp.Compiler.Service` for real-time error feedback.

**File**: `src/Fenix.IDE/FSharpCompiler.fs` (modify)

### New types

```fsharp
type CheckFileResult = {
    Errors: CompileError list
    Warnings: CompileError list
    TypeCheckOK: bool
    CompletionData: DeclarationItem list option
}

type BackgroundCheckState = {
    Checker: FSharpChecker option
    ProjectOptions: FSharpProjectOptions option
    LastCheckResult: CheckFileResult option
    PendingChanges: (string * string) list
    CancellationTokenSource: CancellationTokenSource option
    IsChecking: bool
    DebounceTimer: System.Timers.Timer option
}
```

### New functions

```fsharp
module FSharpCompiler =
    val createChecker : unit -> FSharpChecker
    val getProjectOptions : FenixProject -> Async<FSharpProjectOptions>
    val checkFile : FSharpChecker -> FSharpProjectOptions -> string -> string -> Async<CheckFileResult>
    val getDeclarations : FSharpChecker -> FSharpProjectOptions -> string -> string -> Position -> Async<DeclarationItem list>
    val getSymbolAtPosition : FSharpChecker -> FSharpProjectOptions -> string -> string -> Position -> Async<Symbol option>
    val getDefinitionLocation : FSharpChecker -> FSharpProjectOptions -> string -> string -> Position -> Async<Option<string * int * int>>
```

### Tasks

| Task | Estimate | AI % |
|------|----------|------|
| Initialize `FSharpChecker.Create()` with configuration | 3h | 50% |
| Implement `getProjectOptions` from `FenixProject` | 5h | 30% |
| Implement `checkFile` for single file type checking | 6h | 25% |
| Parse `FSharpErrorInfo` into `CompileError` | 3h | 45% |
| Implement `getDeclarations` for IntelliSense | 5h | 20% |
| Implement `getSymbolAtPosition` for navigation | 4h | 25% |
| Implement `getDefinitionLocation` for go-to-definition | 4h | 25% |
| Handle project references and `--reference` flags | 3h | 35% |
| Unit tests with mock project options | 4h | 40% |

---

## 6.2 Background Compilation

**Duration**: 3 days | **AI-automatable**: 50%

Debounced background type checking that produces real-time error feedback.

**File**: `src/Fenix.IDE/FSharpCompiler.fs` (modify)

### Behavior

- Trigger check 500ms after last text change (debounce)
- Use `CancellationTokenSource` to cancel previous check
- Incremental: only re-check changed files
- Store results in `BackgroundCheckState.LastCheckResult`
- Dispatch `CompilationDone` to IDE on completion

### New functions

```fsharp
module BackgroundChecker =
    val create : unit -> BackgroundCheckState
    val enqueueChange : string -> string -> BackgroundCheckState -> BackgroundCheckState
    val startCheck : BackgroundCheckState -> Async<BackgroundCheckState * CompileResult>
    val cancelCheck : BackgroundCheckState -> BackgroundCheckState
    val dispose : BackgroundCheckState -> unit
```

### Tasks

| Task | Estimate | AI % |
|------|----------|------|
| Implement debounce timer (500ms) | 2h | 70% |
| Implement cancellation token management | 2h | 60% |
| Implement change queue with deduplication | 2h | 65% |
| Wire background check to IDE update loop | 3h | 45% |
| Handle concurrent checks safely | 3h | 40% |
| Add `IsChecking` state for status bar indicator | 1h | 75% |
| Dispose resources on project close | 1h | 70% |

---

## 6.3 Error List Panel

**Duration**: 2 days | **AI-automatable**: 65%

Enhanced error list with filtering, sorting, and click-to-navigate.

**File**: `src/Fenix.IDE/ErrorList.fs` (modify)

### Current state

`ErrorListState` and `ErrorList.create` exist at `ErrorList.fs:10`. Missing:
- Column-based layout (Icon, Description, File, Line, Column)
- Click to navigate to error location
- Filter by severity (dropdown)
- Sort by file/line/severity
- Group by file

### New types

```fsharp
type ErrorListColumn =
    | SeverityIcon
    | Description
    | File
    | Line
    | Column

type ErrorListSort =
    | BySeverity
    | ByFile
    | ByLine

type ErrorListState = {
    Errors: CompileError list
    Filter: ErrorSeverity option
    Sort: ErrorListSort
    IsVisible: bool
    SelectedIndex: int option
}
```

### Tasks

| Task | Estimate | AI % |
|------|----------|------|
| Refactor `ErrorList.create` to render column-based rows | 4h | 45% |
| Add severity icon column (X, !, i) | 1h | 70% |
| Add file/line/column columns | 2h | 60% |
| Implement click-to-navigate (dispatch `OpenFile` + jump to line) | 3h | 50% |
| Add severity filter dropdown | 2h | 60% |
| Add sort by severity/file/line | 2h | 55% |
| Group errors by file | 2h | 50% |
| Highlight selected error row | 1h | 65% |

---

## 6.4 Inline Error Squiggles

**Duration**: 3 days | **AI-automatable**: 40%

Render error/warning squiggly underlines directly in the code editor.

**File**: `src/Fenix.Controls/CodeEditor.fs` (modify)

### Behavior

- After each background check, update editor with error positions
- Render red squiggly underline for errors
- Render yellow squiggly underline for warnings
- Show tooltip on hover with error message
- Real-time updates as user types

### New fields for `CodeEditorState`

```fsharp
type CodeEditorState = {
    Buffer: TextBuffer
    Cursor: Position
    Selection: Selection option
    ScrollTopLine: int
    UndoStack: string list
    RedoStack: string list
    IsFocused: bool
    TabSize: int
    Diagnostics: CompileError list
    HoveredError: CompileError option
}
```

### Tasks

| Task | Estimate | AI % |
|------|----------|------|
| Add `Diagnostics` field to `CodeEditorState` | 1h | 80% |
| Implement squiggly line rendering in `Paint.render` | 5h | 30% |
| Calculate squiggly positions from `CompileError` line/column | 3h | 45% |
| Implement hover detection for error tooltip | 3h | 35% |
| Render tooltip with error message near squiggly | 3h | 40% |
| Update diagnostics from background check results | 2h | 55% |
| Handle multi-line errors (EndLine > Line) | 2h | 45% |

---

## 6.5 Debugger

**Duration**: 1.5 weeks | **AI-automatable**: 25%

Step-through debugging with breakpoints, call stack, and variable inspection.

**File**: `src/Fenix.IDE/Debugger.fs` (new)

### Types

```fsharp
type Breakpoint = {
    File: string
    Line: int
    Column: int
    Condition: string option
    IsEnabled: bool
    HitCount: int
}

type StackFrame = {
    File: string
    Line: int
    Column: int
    FunctionName: string
    Parameters: Variable list
}

type Variable = {
    Name: string
    Value: string
    Type: string
    IsExpandable: bool
}

type DebugState = {
    IsRunning: bool
    IsPaused: bool
    Breakpoints: Breakpoint list
    CallStack: StackFrame list
    Variables: Variable list
    WatchExpressions: (string * string) list
    ProcessId: int option
    OutputLines: string list
}

type DebugAction =
    | Continue
    | StepInto
    | StepOver
    | StepOut
    | ToggleBreakpoint of string * int
    | EvaluateExpression of string
```

### Key bindings

| Action | Key |
|--------|-----|
| Toggle breakpoint | F9 |
| Continue / Start | F5 |
| Step into | F11 |
| Step over | F10 |
| Step out | Shift+F11 |
| Stop debugging | Shift+F5 |

### Behavior

- Toggle breakpoint on gutter click or F9
- Breakpoints persist across sessions (stored in project)
- Step into: pause at next line in called function
- Step over: pause at next line in current function
- Step out: pause at return point of current function
- Continue: run until next breakpoint
- Call stack panel shows frame hierarchy
- Variables panel shows local variables with expandable types
- Watch panel for user-defined expressions

### Implementation approach

Uses `System.Diagnostics.Process` to launch debuggee and VS Debug Adapter Protocol (DAP) for communication:

```fsharp
module Debugger =
    val start : FenixProject -> Async<DebugState>
    val stop : DebugState -> DebugState
    val toggleBreakpoint : string -> int -> DebugState -> DebugState
    val continue : DebugState -> Async<DebugState>
    val stepInto : DebugState -> Async<DebugState>
    val stepOver : DebugState -> Async<DebugState>
    val stepOut : DebugState -> Async<DebugState>
    val getStackFrames : DebugState -> Async<StackFrame list>
    val getVariables : DebugState -> Async<Variable list>
    val evaluate : string -> DebugState -> Async<string>
```

### Tasks

| Task | Estimate | AI % |
|------|----------|------|
| Create `Debugger.fs` with types | 3h | 65% |
| Implement breakpoint toggle and persistence | 3h | 50% |
| Implement process launch for debugging | 5h | 25% |
| Implement DAP client for debug adapter communication | 8h | 15% |
| Implement step into/over/out commands | 4h | 20% |
| Implement continue and breakpoint hit detection | 3h | 25% |
| Implement call stack retrieval | 3h | 25% |
| Implement variable inspection | 4h | 20% |
| Implement watch expressions | 3h | 25% |
| Build call stack panel UI | 3h | 40% |
| Build variables panel UI | 3h | 40% |
| Build watch panel UI | 2h | 45% |
| Wire debugger to IDE toolbar (F5, F9, etc.) | 3h | 45% |
| Handle debugger output routing to output panel | 2h | 55% |

---

## Exit Criteria

- [ ] In-process F# type checking with `FSharp.Compiler.Service`
- [ ] Background compilation with 500ms debounce
- [ ] Error list panel with columns, filtering, click-to-navigate
- [ ] Inline error squiggles in editor (red for errors, yellow for warnings)
- [ ] Hover tooltips for errors
- [ ] Breakpoints with toggle (F9) and persistence
- [ ] Step through code (F10, F11, Shift+F11)
- [ ] Call stack panel
- [ ] Variables/watch panel
- [ ] All existing tests pass: `dotnet run --project tests/Fenix.Controls.Tests`
