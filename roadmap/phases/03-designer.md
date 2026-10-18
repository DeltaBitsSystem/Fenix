# Phase 3: Visual Designer

> Historical: superseded by [ROADMAP.md](../../ROADMAP.md) and [roadmap/plan/](../plan/). Kept for traceability.

**Duration**: 2 weeks (1 developer) | **AI-automatable**: 55% | **Risk**: Medium

Transform the visual designer from a static canvas into a fully interactive design tool with drag-and-drop, resize, multi-select, copy/paste, undo/redo, and alignment guides.

---

## 3.1 Drag & Drop

**Duration**: 5 days | **AI-automatable**: 50%

Drag controls from the toolbox and drop onto the designer canvas. Reposition existing nodes by dragging.

### Types

Defined in `src/Fenix.Designer/DesignerTypes.fs`:

```fsharp
type DragState = {
    IsDragging: bool
    SourceNodeId: string
    Offset: Point
    CurrentPosition: Point
}

type DropTarget = {
    ParentId: string
    Index: int
}
```

### Behavior

**Files**: `src/Fenix.Designer/DesignerTypes.fs`, `src/Fenix.Designer/DesignerCanvas.fs`

1. `MouseDown` on a node or toolbox item — initiate drag
2. `MouseMove` — update ghost node position (semi-transparent, 50% alpha)
3. `MouseUp` — determine drop target:
   - Over another container node — move as child
   - Between nodes — reorder in children list at index
   - Over root canvas — move to root

**Visual feedback**: dragged node semi-transparent, insertion position indicator (1px blue line), potential parent highlighted with dashed border.

**New messages**:

```fsharp
type DesignerMsg =
    | StartDrag of nodeId: string * mousePos: Point
    | UpdateDrag of mousePos: Point
    | EndDrag of mousePos: Point
    | DropAt of parentId: string * index: int
```

---

## 3.2 Resize Handles

**Duration**: 3 days | **AI-automatable**: 55%

8 resize handles on corners and edges of the selected node.

### Types

**File**: `src/Fenix.Designer/ResizeHandles.fs` (new)

```fsharp
type ResizeHandle =
    | TopLeft
    | Top
    | TopRight
    | Left
    | Right
    | BottomLeft
    | Bottom
    | BottomRight

type ResizeState = {
    IsResizing: bool
    Handle: ResizeHandle
    NodeId: string
    StartRect: Rect
    StartMouse: Point
}
```

### Behavior

- 8x8px squares at corners and edges of selected node
- Cursor changes per handle: `nwse-resize` (corners), `ns-resize` (top/bottom), `ew-resize` (left/right)
- Drag updates `Width`/`Height` properties on the `DesignerNode`
- Optional grid snap (10px increments when `ShowGrid` is true)
- Minimum size: 20x20

**Functions**:

```fsharp
module ResizeHandles =
    val handleSize: float32
    val getHandleRects : Rect -> (ResizeHandle * Rect) list
    val getCursorForHandle : ResizeHandle -> string
```

**Messages**:

```fsharp
type DesignerMsg =
    | StartResize of handle: ResizeHandle * nodeId: string * mousePos: Point
    | UpdateResize of mousePos: Point
    | EndResize of mousePos: Point
```

---

## 3.3 Multi-Select

**Duration**: 2 days | **AI-automatable**: 60%

Select multiple nodes for group operations.

### Types

Defined in `src/Fenix.Designer/DesignerTypes.fs`:

```fsharp
type SelectionState = {
    SelectedId: string option
    MultiSelectedIds: string list
    HoveredId: string option
    DragState: DragState option
    ResizeState: ResizeState option
}
```

### Behavior

**Files**: `src/Fenix.Designer/DesignerTypes.fs`, `src/Fenix.Designer/DesignerCanvas.fs`

- **Click** — select single node (clears others)
- **Ctrl+Click** — add/remove from selection
- **Shift+Click** — range select (select all between last selected and clicked)
- **Click on empty canvas** — deselect all
- **Group bounds** — when multi-selected, show dashed rectangle around bounding box
- Resize handles only on individual nodes, not group bounds

**New messages**:

```fsharp
type DesignerMsg =
    | SelectNode of nodeId: string
    | ToggleMultiSelect of nodeId: string
    | RangeSelect of nodeId: string
    | DeselectAll
```

---

## 3.4 Copy/Paste

**Duration**: 1 day | **AI-automatable**: 70%

Duplicate nodes with Ctrl+C/Ctrl+V/Ctrl+X.

### Types

Defined in `src/Fenix.Designer/DesignerTypes.fs`:

```fsharp
type DesignerClipboard = {
    Nodes: DesignerNode list
    IsCut: bool
}
```

### Behavior

- **Ctrl+C** — copy selected node(s) to clipboard (deep copy with new IDs via `DesignerNode.copyNode`)
- **Ctrl+X** — cut selected node(s) (copy + remove from tree)
- **Ctrl+V** — paste clipboard contents as children of root (or selected container)
- Paste assigns new unique IDs via `NextId` counter
- Clipboard is internal to the designer, not system clipboard

**Messages**:

```fsharp
type DesignerMsg =
    | CopyNode of nodeId: string
    | CutNode of nodeId: string
    | PasteNode
```

---

## 3.5 Undo/Redo

**Duration**: 1 day | **AI-automatable**: 75%

Integrate `UndoRedo<DesignerState>` from Phase 2 for all designer operations.

### Behavior

- Wrap `DesignerState` in `UndoRedo<DesignerState>` within `IdeState`
- Each operation (add, delete, move, resize, property change, copy/paste) calls `UndoRedo.push`
- **Ctrl+Z** — undo last operation
- **Ctrl+Y** / **Ctrl+Shift+Z** — redo
- Undo stack limit: 100 states

**New messages**:

```fsharp
type DesignerMsg =
    | Undo
    | Redo
```

**Files**: `src/Fenix.IDE/Program.fs` — wire `Undo`/`Redo` messages to `IdeState.UndoRedo` field.

---

## 3.6 Alignment Guides

**Duration**: 1 day | **AI-automatable**: 50%

Visual snap lines during drag and resize operations.

### Behavior

- Detect alignment to horizontal/vertical center of parent container
- Detect alignment to left/right/top/bottom edges of sibling nodes
- Snap within 5px tolerance
- Visual: dashed blue lines (`1px`, `Color.rgb 59uy 130uy 246uy`) extending full width/height
- Lines appear only during active drag/resize, disappear on mouse up

**Files**: `src/Fenix.Designer/DesignerCanvas.fs`

**Functions**:

```fsharp
module AlignmentGuides =
    type GuideLine = {
        Start: Point
        End: Point
        IsHorizontal: bool
    }
    val findGuides : DesignerNode list -> Rect -> float32 -> GuideLine list
```

---

## 3.7 Add Splitter to Toolbox

**Duration**: 0.5 days | **AI-automatable**: 90%

Update the toolbox palette to include the new Splitter control from Phase 2.

**File**: `src/Fenix.Designer/ToolboxPalette.fs`

```fsharp
sectionHeader "Contenedores & Layout:"
vstack [ gap 4f ] [
    renderToolItem Box "Contenedor Stack" "V" onAddControl
    renderToolItem ScrollContainer "Scroll Container" "S" onAddControl
    renderToolItem Splitter "Splitter Panel" "%" onAddControl
]
```

Add `Splitter` case to `ControlKind.name` in `src/Fenix.Designer/DesignerTypes.fs`.

---

## Files to Create

```
src/Fenix.Designer/ResizeHandles.fs
tests/Fenix.Designer.Tests/DragDropTests.fs
tests/Fenix.Designer.Tests/ResizeHandlesTests.fs
tests/Fenix.Designer.Tests/MultiSelectTests.fs
tests/Fenix.Designer.Tests/DesignerClipboardTests.fs
tests/Fenix.Designer.Tests/AlignmentGuidesTests.fs
```

## Files to Modify

```
src/Fenix.Designer/DesignerTypes.fs — DragState, ResizeState, SelectionState, DesignerClipboard, DesignerMsg
src/Fenix.Designer/DesignerCanvas.fs — drag-drop rendering, resize handles, alignment guides, multi-select
src/Fenix.Designer/ToolboxPalette.fs — add Splitter to toolbox
src/Fenix.Designer/Fenix.Designer.fsproj — add ResizeHandles.fs
src/Fenix.IDE/Program.fs — Undo/Redo messages, designer state integration
```

## Exit Criteria

- [ ] Drag from toolbox to canvas places new control
- [ ] Resize handles appear on selected node with correct cursors
- [ ] Ctrl+Click adds/removes from multi-selection
- [ ] Ctrl+C/Ctrl+V/Ctrl+X copies/pastes nodes with new IDs
- [ ] Ctrl+Z/Ctrl+Y undo/redo all operations
- [ ] Alignment guides visible during drag/resize with 5px snap
- [ ] Splitter appears in toolbox palette
- [ ] `dotnet build` passes with no warnings
- [ ] All test projects pass with `dotnet run --project`
