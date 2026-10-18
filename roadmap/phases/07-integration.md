# Phase 7: Developer Tools Integration

> Historical: superseded by [ROADMAP.md](../../ROADMAP.md) and [roadmap/plan/](../plan/). Kept for traceability.

> Last updated: 2026-08-10
> Status: planned

Git integration, integrated terminal, and code snippet support.

---

## Phase 7: Developer Tools Integration
**Duration**: 1-2 weeks (1 developer) | **AI-automatable**: 50% | **Risk**: Low

### 7.1 Git Integration (5 days, AI: 45%)

**Files**: `src/Fenix.IDE/GitIntegration.fs` (new)

**Types**:

```fsharp
type GitStatus =
    { IsRepo: bool
      Branch: string
      Modified: string list
      Staged: string list
      Untracked: string list }

type GitDiff =
    { File: string
      Lines: DiffLine list }

type DiffLine =
    | Added of string
    | Removed of string
    | Context of string
```

**Features**:
- Git status indicators in file explorer (modified=M, staged=S, untracked=U)
- Inline diff viewer (side-by-side)
- Commit UI with message input
- Branch switching dropdown
- Uses `dotnet-gitcommands` library or shell out to git CLI

### 7.2 Integrated Terminal (3 days, AI: 55%)

**Files**: `src/Fenix.Controls/Terminal.fs` (new)

**Types**:

```fsharp
type TerminalState =
    { Lines: string list
      CurrentInput: string
      CursorPos: int
      IsRunning: bool }
```

**Features**:
- Interactive shell (bash/zsh/fish on Linux, cmd/powershell on Windows)
- PTY-backed process I/O
- Ctrl+C support
- Working directory sync with project
- Multiple terminal tabs
- Uses `System.Diagnostics.Process` with redirected I/O

### 7.3 Code Snippets (2 days, AI: 70%)

**Files**: `src/Fenix.Controls/Editor/Snippets.fs` (new)

**Types**:

```fsharp
type Snippet =
    { Prefix: string
      Body: string
      Description: string
      Language: string }
```

**Built-in F# snippets**:
- match, try/with, async, seq, computation expression
- if/else, for, while, using
- Module, type, DU, record
- Tab stops and placeholders

---

## Timeline

| Task | Duration | AI: |
|---|---|---|
| Git integration | 5 days | 45% |
| Integrated terminal | 3 days | 55% |
| Code snippets | 2 days | 70% |

**Total**: 10 days (~2 weeks)

---

## Exit Criteria
- Git status in file explorer
- Diff viewer
- Commit from IDE
- Integrated terminal with shell
- Code snippet insertion
