# Phase 4: Code Editor & IntelliSense

> Historical: superseded by [ROADMAP.md](../../ROADMAP.md) and [roadmap/plan/](../plan/). Kept for traceability.

> Last updated: 2026-08-10
> Status: planned

Standalone code editor component with IntelliSense, search/replace, and navigation.

---

## Overview

**Duration**: 2-3 weeks (1 developer) | **AI-automatable**: 40% | **Risk**: High

The existing `CodeEditor.fs` provides basic tokenization, cursor movement, and editing. This phase extends it into a full-featured editor with IntelliSense completions, search/replace, and go-to-definition.

**Existing foundations** (do not redefine):
- `TextBuffer` — `src/Fenix.Controls/Editor/TextBuffer.fs:5`
- `Position`, `Selection` — `src/Fenix.Controls/Editor/Position.fs:3`
- `Cursor` module — `src/Fenix.Controls/Editor/Cursor.fs:3`
- `CodeEditorState` — `src/Fenix.Controls/CodeEditor.fs:96`
- `FSharpTokenizer` — `src/Fenix.Controls/CodeEditor.fs:31`
- `SearchState`, `SearchPanel` — `src/Fenix.Controls/SearchPanel.fs:11`

---

## 4.1 Text Buffer Enhancements

**Duration**: 2 days | **AI-automatable**: 80%

Extend existing `TextBuffer` with undo/redo tracking and clipboard integration.

**File**: `src/Fenix.Controls/Editor/TextBuffer.fs` (modify)

### New functions

```fsharp
module TextBuffer =
    val undoStack : TextBuffer -> string list -> string -> TextBuffer * string list
    val redoStack : TextBuffer -> string list -> string -> TextBuffer * string list
    val getRange : Position -> Position -> TextBuffer -> string
    val replaceRange : Position -> Position -> string -> TextBuffer -> TextBuffer
```

### Tasks

| Task | Estimate | AI % |
|------|----------|------|
| Add `getRange` for extracting text between two positions | 2h | 90% |
| Add `replaceRange` for replacing a range with new text | 3h | 85% |
| Refactor undo/redo out of `CodeEditorState` into `TextBuffer` helpers | 4h | 70% |
| Unit tests for range operations | 3h | 80% |

---

## 4.2 Position & Selection Enhancements

**Duration**: 1 day | **AI-automatable**: 85%

Add word-boundary movement and rectangular selection support.

**File**: `src/Fenix.Controls/Editor/Position.fs` (modify)

### New functions

```fsharp
module Position =
    val moveWordLeft : TextBuffer -> Position -> Position
    val moveWordRight : TextBuffer -> Position -> Position
    val lineStart : Position -> Position
    val lineEnd : TextBuffer -> Position -> Position

module Selection =
    val wordAt : TextBuffer -> Position -> Selection
    val lineAt : int -> Selection
```

### Tasks

| Task | Estimate | AI % |
|------|----------|------|
| Implement word-boundary detection (alphanumeric + underscore) | 3h | 80% |
| Add `moveWordLeft`/`moveWordRight` using word boundaries | 2h | 85% |
| Add `wordAt` to select the word under cursor | 2h | 85% |
| Unit tests | 2h | 90% |

---

## 4.3 Cursor & Editing Operations

**Duration**: 3 days | **AI-automatable**: 50%

Extend cursor module with advanced editing operations.

**File**: `src/Fenix.Controls/Editor/Cursor.fs` (modify)

### New functions

```fsharp
module Cursor =
    val deleteWordLeft : TextBuffer -> Position -> TextBuffer * Position
    val deleteWordRight : TextBuffer -> Position -> TextBuffer * Position
    val duplicateLine : TextBuffer -> Position -> TextBuffer * Position
    val moveLineUp : TextBuffer -> Position -> TextBuffer * Position
    val moveLineDown : TextBuffer -> Position -> TextBuffer * Position
```

### Tasks

| Task | Estimate | AI % |
|------|----------|------|
| Implement `deleteWordLeft` (backspace with Ctrl) | 3h | 60% |
| Implement `deleteWordRight` (delete with Ctrl) | 2h | 60% |
| Implement `duplicateLine` (Ctrl+D already exists, refactor) | 2h | 50% |
| Implement `moveLineUp`/`moveLineDown` (Alt+Arrow) | 4h | 45% |
| Handle multi-line selection for line movement | 3h | 35% |
| Integration tests with `CodeEditorState` | 4h | 40% |

---

## 4.4 Enhanced F# Syntax Highlighting

**Duration**: 2 days | **AI-automatable**: 60%

Extend `FSharpTokenizer` to handle multi-line constructs and additional token types.

**File**: `src/Fenix.Controls/CodeEditor.fs` (modify)

### Current gaps in `FSharpTokenizer.tokenizeLine`

The existing tokenizer at line 44 handles single-line only. Missing:
- Multi-line comments: `(* ... *)` nested
- Multi-line strings: `"""`
- Attributes: `[<...>]`
- Quoted identifiers: ` ``my id`` `

### New token kinds

```fsharp
type FSharpTokenKind =
    | Keyword
    | StringLiteral
    | Comment
    | NumberLiteral
    | TypeName
    | FunctionName
    | Operator
    | Punctuation
    | PlainText
    | Attribute
    | MultiLineComment
    | MultiLineString
    | QuotedIdentifier
```

### Tasks

| Task | Estimate | AI % |
|------|----------|------|
| Add `Attribute` token kind for `[<...>]` | 2h | 70% |
| Add `MultiLineComment` for `(* ... *)` with nesting | 4h | 50% |
| Add `MultiLineString` for `"""..."""` | 2h | 65% |
| Add `QuotedIdentifier` for ` ``...`` ` | 1h | 80% |
| Update `getTokenColor` for new token kinds | 1h | 80% |
| Handle hex literals `0xFF` and suffixes `L`, `f` | 2h | 70% |
| Handle operators `|>`, `>>`, `<<` as single tokens | 2h | 60% |
| Unit tests for multi-line constructs | 3h | 55% |

---

## 4.5 Editor Rendering Enhancements

**Duration**: 2 days | **AI-automatable**: 45%

Improve visual feedback with selection highlighting, caret blinking, and scrollbar.

**File**: `src/Fenix.Controls/CodeEditor.fs` (modify)

### Current state

The `create` function at line 255 renders all lines with basic syntax highlighting. Missing:
- Only render visible lines (virtual scrolling)
- Selection overlay (blue semi-transparent)
- Caret rendering (blinking 2px line)
- Vertical scrollbar

### Tasks

| Task | Estimate | AI % |
|------|----------|------|
| Implement visible-line calculation from `ScrollTopLine` + viewport height | 3h | 50% |
| Render selection overlay (blue `rgba(55, 120, 235, 0.3)`) behind selected text | 4h | 40% |
| Render caret as 2px vertical line with 500ms blink timer | 3h | 35% |
| Add vertical scrollbar element on right edge | 3h | 40% |
| Sync scrollbar thumb with `ScrollTopLine` | 2h | 50% |
| Handle scroll wheel to update `ScrollTopLine` | 2h | 60% |

---

## 4.6 Input Handling

**Duration**: 2 days | **AI-automatable**: 55%

Extend key mapping with clipboard, selection, and navigation shortcuts.

**File**: `src/Fenix.Controls/CodeEditor.fs` (modify)

### Key mapping table

| Action | Key | Status |
|--------|-----|--------|
| Move cursor | Arrow keys | Done |
| Select | Shift + Arrow | Done |
| Home/End | Home/End | Done |
| Select all | Ctrl+A | Done |
| Copy | Ctrl+C | TODO |
| Cut | Ctrl+X | TODO |
| Paste | Ctrl+V | TODO |
| Undo | Ctrl+Z | Done |
| Redo | Ctrl+Y | Done |
| Indent | Tab | Done |
| Unindent | Shift+Tab | TODO |
| New line | Enter | Done |
| Backspace | Backspace | Done |
| Delete | Delete | Done |
| Duplicate line | Ctrl+D | Done |
| Find | Ctrl+F | Done |
| Word select | Double-click | TODO |
| Move line up | Alt+Up | TODO |
| Move line down | Alt+Down | TODO |

### Tasks

| Task | Estimate | AI % |
|------|----------|------|
| Implement Ctrl+C (copy selection to clipboard) | 2h | 70% |
| Implement Ctrl+X (cut selection to clipboard) | 2h | 70% |
| Implement Ctrl+V (paste from clipboard) | 3h | 60% |
| Implement Shift+Tab (unindent) | 2h | 70% |
| Implement double-click word selection | 2h | 55% |
| Implement Alt+Up/Down line movement | 3h | 45% |
| Wire clipboard through platform `IClipboard` interface | 2h | 50% |

---

## 4.7 IntelliSense

**Duration**: 5 days | **AI-automatable**: 30%

F# code completions using `FSharp.Compiler.Service`.

**File**: `src/Fenix.Controls/Editor/IntelliSense.fs` (new)

### Types

```fsharp
type CompletionKind =
    | Function
    | Type
    | Module
    | Namespace
    | Keyword
    | Property
    | Field
    | UnionCase
    | RecordField
    | Method

type CompletionItem = {
    Label: string
    Kind: CompletionKind
    Detail: string option
    InsertText: string
    Documentation: string option
}

type IntelliSenseState = {
    Items: CompletionItem list
    SelectedIndex: int
    IsVisible: bool
    FilterText: string
    TriggerPosition: Position
    FilteredItems: CompletionItem list
}
```

### Behavior

- Trigger on `.` (member access) or after typing 2+ characters
- Filter items as user types (prefix match)
- Arrow keys Up/Down to navigate list
- Enter/Tab to commit selected completion
- Escape to dismiss popup
- Render as floating panel below caret

### FSharp.Compiler.Service integration

```fsharp
module IntelliSense =
    val getCompletions : FSharpCheckFileResults -> Position -> string -> CompletionItem list
    val filterItems : string -> CompletionItem list -> CompletionItem list
    val create : IntelliSenseState
    val handleKeyDown : Key -> IntelliSenseState -> IntelliSenseState * CompletionItem option
```

Uses `FSharpCheckFileResults.GetDeclarationListInfo` at cursor position.

### Tasks

| Task | Estimate | AI % |
|------|----------|------|
| Create `IntelliSense.fs` with types and state | 2h | 70% |
| Implement FSharp.Compiler.Service checker integration | 8h | 20% |
| Implement completion trigger on `.` and typing | 4h | 30% |
| Implement filter logic (prefix match) | 2h | 70% |
| Implement keyboard navigation (arrows, enter, escape) | 3h | 50% |
| Render completion popup as floating panel | 4h | 35% |
| Handle commit (insert selected text) | 2h | 55% |
| Handle dismiss on focus loss | 1h | 60% |
| Integration with `CodeEditorState` | 3h | 40% |

---

## 4.8 Search & Replace

**Duration**: 2 days | **AI-automatable**: 65%

Extend existing `SearchPanel` with full replace functionality.

**File**: `src/Fenix.Controls/SearchPanel.fs` (modify)

### Current state

`SearchState` and `SearchPanel.create` exist at `SearchPanel.fs:11`. Missing:
- Regex support
- Case sensitivity toggle
- Replace all with confirmation
- Match highlighting in editor

### New fields for `SearchState`

```fsharp
type SearchState = {
    Query: string
    Replacement: string
    IsRegex: bool
    CaseSensitive: bool
    Matches: Position list
    CurrentMatchIndex: int
    IsOpen: bool
    ShowReplace: bool
}
```

### Tasks

| Task | Estimate | AI % |
|------|----------|------|
| Add regex compilation and matching | 3h | 60% |
| Add case sensitivity toggle | 1h | 80% |
| Implement `Replace` (replace current match) | 2h | 65% |
| Implement `ReplaceAll` (replace all matches) | 2h | 65% |
| Highlight matches in editor rendering | 3h | 45% |
| Add prev/next navigation with match jumping | 2h | 60% |
| Handle Ctrl+H to toggle replace field visibility | 1h | 70% |

---

## 4.9 Go to Definition

**Duration**: 2 days | **AI-automatable**: 35%

Navigate to symbol definitions using `FSharp.Compiler.Service`.

**File**: `src/Fenix.Controls/Editor/Navigation.fs` (new)

### Types

```fsharp
type NavigationTarget = {
    File: string
    Line: int
    Column: int
}

type NavigationState = {
    LastTarget: NavigationTarget option
    References: NavigationTarget list
    IsLoading: bool
}
```

### Behavior

- F12 to go to definition at cursor position
- Shift+F12 to find all references
- Ctrl+Click on symbol to navigate
- Uses `FSharpCheckFileResults.GetSymbolLocationAtPosition`

### Tasks

| Task | Estimate | AI % |
|------|----------|------|
| Create `Navigation.fs` with types | 1h | 75% |
| Implement go-to-definition using FCS | 5h | 25% |
| Implement find references using FCS | 4h | 25% |
| Wire F12 and Shift+F12 key bindings | 2h | 60% |
| Implement Ctrl+Click detection in editor | 3h | 40% |
| Handle external file navigation (open file + jump) | 2h | 50% |

---

## Exit Criteria

- [ ] Text buffer with `getRange`/`replaceRange` operations
- [ ] Word-boundary cursor movement
- [ ] Ctrl+C/X/V clipboard operations
- [ ] F# syntax highlighting with multi-line comments and strings
- [ ] Selection overlay rendering
- [ ] Blinking caret
- [ ] IntelliSense popup with F# completions
- [ ] Search and replace with regex support
- [ ] Go to definition (F12)
- [ ] Find references (Shift+F12)
- [ ] All existing tests pass: `dotnet run --project tests/Fenix.Controls.Tests`
