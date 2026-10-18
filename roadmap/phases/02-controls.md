# Phase 2: Controls & Input

> Historical: superseded by [ROADMAP.md](../../ROADMAP.md) and [roadmap/plan/](../plan/). Kept for traceability.

**Duration**: 1-2 weeks (1 developer) | **AI-automatable**: 70% | **Risk**: Low

Build missing essential controls and input handling for the IDE.

---

## 2.1 Missing Controls

**Duration**: 1 week | **AI-automatable**: 75%

All controls follow the established pattern: `create : ExtendedTheme -> ... -> Prop list -> ... -> Element`. Internal state uses `Extra` map with `Keys.*` constants. Rendering delegates to `ICanvas` via `RenderCallback`.

### Splitter

**File**: `src/Fenix.Controls/Splitter.fs`

Divides space between two children with a draggable divider.

```fsharp
type SplitDirection = Horizontal | Vertical

type SplitterState = {
    Ratio: float32
    IsDragging: bool
    SplitterPosition: float32
}

module Splitter =
    val create :
        theme: ExtendedTheme ->
        direction: SplitDirection ->
        initialRatio: float32 ->
        props: Prop list ->
        first: Element ->
        second: Element ->
        Element
```

**Behavior**: 4px divider bar, cursor change on hover (col-resize for horizontal, row-resize for vertical), snap to 100px minimum panel size, drag updates ratio in `Extra` map.

**Tests**: `tests/Fenix.Controls.Tests/SplitterTests.fs`

### DocumentTabs

**File**: `src/Fenix.Controls/DocumentTabs.fs`

Horizontal tab bar for document switching.

```fsharp
type TabItem = {
    Id: string
    Title: string
    IsDirty: bool
    IsCloseable: bool
}

type DocumentTabsState = {
    Tabs: TabItem list
    ActiveTabId: string
    ScrollOffset: float32
}

module DocumentTabs =
    val create :
        theme: ExtendedTheme ->
        tabs: TabItem list ->
        activeTabId: string ->
        props: Prop list ->
        onTabClick: (string -> unit) ->
        onCloseTab: (string -> unit) ->
        onNewTab: (unit -> unit) ->
        Element
```

**Behavior**: dirty indicator dot per tab, close button per tab (if `IsCloseable`), active tab with blue bottom border, "+" button for new tab, horizontal scroll with arrow buttons for overflow.

**Tests**: `tests/Fenix.Controls.Tests/DocumentTabsTests.fs`

### OutputPanel

**File**: `src/Fenix.Controls/OutputPanel.fs`

Scrollable message list for build output, diagnostics, logs.

```fsharp
type OutputKind =
    | Info
    | Warning
    | Error
    | Build

type OutputMessage = {
    Timestamp: System.DateTime
    Kind: OutputKind
    Text: string
}

module OutputPanel =
    val create :
        theme: ExtendedTheme ->
        messages: OutputMessage list ->
        props: Prop list ->
        onClear: (unit -> unit) ->
        Element
```

**Behavior**: toolbar with filter toggles (Info/Warning/Error/Build) and clear button, scrollable message list, colored by kind (white/blue/yellow/red), terminal-style dark background, auto-scroll to latest message.

**Tests**: `tests/Fenix.Controls.Tests/OutputPanelTests.fs`

### ToolBar

**File**: `src/Fenix.Controls/ToolBar.fs`

Button bar with separators, toggles, and groups.

```fsharp
type ToolBarItemKind =
    | Button
    | Toggle
    | Separator
    | Group of ToolBarItem list

type ToolBarItem = {
    Id: string
    Label: string option
    Icon: string option
    Tooltip: string
    IsEnabled: bool
    IsChecked: bool option
    Kind: ToolBarItemKind
}

module ToolBar =
    val create :
        theme: ExtendedTheme ->
        items: ToolBarItem list ->
        props: Prop list ->
        onAction: (string -> unit) ->
        Element
```

**Behavior**: horizontal layout, separator elements between groups, toggle buttons with checked state visual, disabled items grayed out, tooltip on hover.

**Tests**: `tests/Fenix.Controls.Tests/ToolBarTests.fs`

---

## 2.2 Keyboard Navigation

**Duration**: 3 days | **AI-automatable**: 60%

Extend `Fenix.Elmish/Render.fs` input handler with full keyboard navigation.

**Files**: `src/Fenix.Elmish/Render.fs`

### Tab / Shift+Tab focus traversal

```fsharp
module KeyboardNavigation =
    val collectFocusable : Element -> Element list
    val findNextFocusable : Element list -> string option -> bool -> Element option
```

- Collect all elements with `OnFocus` or `OnClick` set
- Tab cycles forward, Shift+Tab cycles backward
- Wrap around at end/start

### Enter / Space activation

Already partially implemented. Verify Enter and Space trigger `OnClick` on focused element.

### Arrow key navigation

- Up/Down arrows navigate list items in `ListView`, `TreeView`, `DataGrid`
- Left/Right arrows navigate tab headers in `TabControl`, `DocumentTabs`

Add `OnKeyDown` field to `Element` record in `src/Fenix.Dsl/Types.fs`:

```fsharp
OnKeyDown: (Key -> unit) option
```

Wire key events in `src/Fenix.Elmish/Render.fs` `handleEvent` function.

**Tests**: `tests/Fenix.Elmish.Tests/KeyboardNavigationTests.fs`

---

## 2.3 Clipboard Support

**Duration**: 2 days | **AI-automatable**: 50%

### Platform interface

**File**: `src/Platform/Fenix.Platform/IClipboard.fs` (new)

```fsharp
type IClipboard =
    abstract GetText : unit -> string option
    abstract SetText : string -> unit
    abstract ContainsText : unit -> bool
```

### Silk.NET implementation

**File**: `src/Platform/Fenix.Platform.Silk/SilkClipboard.fs` (new)

Implement `IClipboard` using `Silk.NET.Windowing` clipboard API.

### Elmish integration

Add clipboard events to `InputEvent` DU in `src/Platform/Fenix.Platform/InputEvent.fs`:

```fsharp
| Copy
| Cut
| Paste of string
```

Handle in `src/Fenix.Elmish/Render.fs` `handleEvent` to dispatch to focused element's handlers.

**Tests**: `tests/Fenix.Elmish.Tests/ClipboardTests.fs`

---

## 2.4 UndoRedo System

**Duration**: 1 day | **AI-automatable**: 85%

Generic undo/redo stack for any immutable state.

**File**: `src/Fenix.Core/UndoRedo.fs` (new)

```fsharp
type UndoRedo<'a> = {
    Past: 'a list
    Present: 'a
    Future: 'a list
}

module UndoRedo =
    val create : 'a -> UndoRedo<'a>
    val push : 'a -> UndoRedo<'a> -> UndoRedo<'a>
    val undo : UndoRedo<'a> -> UndoRedo<'a> option
    val redo : UndoRedo<'a> -> UndoRedo<'a> option
    val current : UndoRedo<'a> -> 'a
```

- `push` clears `Future` (new branch)
- `undo` moves `Present` to `Past`, pops from `Past`
- `redo` moves `Present` to `Future`, pops from `Future`
- Stack limit: 100 entries (configurable)

**Tests**: `tests/Fenix.Core.Tests/UndoRedoTests.fs`

---

## Files to Create

```
src/Fenix.Controls/Splitter.fs
src/Fenix.Controls/DocumentTabs.fs
src/Fenix.Controls/OutputPanel.fs
src/Fenix.Controls/ToolBar.fs
src/Fenix.Core/UndoRedo.fs
src/Platform/Fenix.Platform/IClipboard.fs
src/Platform/Fenix.Platform.Silk/SilkClipboard.fs
tests/Fenix.Controls.Tests/SplitterTests.fs
tests/Fenix.Controls.Tests/DocumentTabsTests.fs
tests/Fenix.Controls.Tests/OutputPanelTests.fs
tests/Fenix.Controls.Tests/ToolBarTests.fs
tests/Fenix.Core.Tests/UndoRedoTests.fs
tests/Fenix.Elmish.Tests/KeyboardNavigationTests.fs
tests/Fenix.Elmish.Tests/ClipboardTests.fs
```

## Files to Modify

```
src/Fenix.Controls/Fenix.Controls.fsproj — add new control files
src/Fenix.Dsl/Types.fs — add OnKeyDown field to Element record
src/Fenix.Elmish/Render.fs — keyboard nav, clipboard handling
src/Fenix.Platform/Fenix.Platform.fsproj — add IClipboard
src/Fenix.Platform.Silk/Fenix.Platform.Silk.fsproj — add SilkClipboard
```

## Exit Criteria

- [ ] Splitter, DocumentTabs, OutputPanel, ToolBar created with tests
- [ ] Tab navigation works across all controls
- [ ] Arrow key navigation in lists and tabs
- [ ] Clipboard copy/paste works via IClipboard
- [ ] UndoRedo generic type available with tests
- [ ] `dotnet build` passes with no warnings
- [ ] All test projects pass with `dotnet run --project`
