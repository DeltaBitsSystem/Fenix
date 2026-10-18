# Phase 5: Project System & File Management

> Historical: superseded by [ROADMAP.md](../../ROADMAP.md) and [roadmap/plan/](../plan/). Kept for traceability.

> Last updated: 2026-08-10
> Status: planned

Project lifecycle management, file explorer, dialogs, and NuGet integration.

---

## Overview

**Duration**: 1-2 weeks (1 developer) | **AI-automatable**: 60% | **Risk**: Medium

The existing `ProjectSystem.fs` provides basic file I/O and `.fsproj` generation. This phase adds a designer-to-code round-trip parser, file explorer tree view, custom file dialogs, and a NuGet package manager UI.

**Existing foundations** (do not redefine):
- `FenixProject`, `ProjectFile`, `FileKind` — `src/Fenix.IDE/ProjectSystem.fs:7`
- `ProjectSystem` module — `src/Fenix.IDE/ProjectSystem.fs:26`
- `IdeState.Project` usage — `src/Fenix.IDE/Program.fs:25`
- `TreeView` control — `src/Fenix.Controls/TreeView.fs`

---

## 5.1 Project Model Enhancements

**Duration**: 2 days | **AI-automatable**: 75%

Extend `FenixProject` with solution-level metadata and recent projects.

**File**: `src/Fenix.IDE/ProjectSystem.fs` (modify)

### New types

```fsharp
type ProjectMetadata = {
    TargetFramework: string
    OutputType: string
    PackageReferences: PackageReference list
    CustomProperties: Map<string, string>
}

type PackageReference = {
    Name: string
    Version: string
}

type RecentProject = {
    Name: string
    RootPath: string
    LastOpened: DateTime
}
```

### New functions

```fsharp
module ProjectSystem =
    val loadMetadata : FenixProject -> ProjectMetadata
    val saveMetadata : FenixProject -> ProjectMetadata -> Result<unit, string>
    val addPackageReference : string -> string -> FenixProject -> FenixProject
    val removePackageReference : string -> FenixProject -> FenixProject
    val saveRecentProjects : RecentProject list -> Result<unit, string>
    val loadRecentProjects : unit -> RecentProject list
    val newProjectDialog : unit -> Result<FenixProject, string>
```

### Tasks

| Task | Estimate | AI % |
|------|----------|------|
| Add `ProjectMetadata` type and serialization | 3h | 70% |
| Add `PackageReference` type | 1h | 85% |
| Add `RecentProject` type with JSON persistence | 3h | 65% |
| Implement `loadMetadata`/`saveMetadata` | 3h | 70% |
| Implement `addPackageReference`/`removePackageReference` | 2h | 75% |
| Implement recent projects list (save/load from `~/.fenix/recent.json`) | 3h | 60% |
| Update `generateFsproj` to include package references | 2h | 70% |

---

## 5.2 F# Designer Parser

**Duration**: 3 days | **AI-automatable**: 50%

Parse generated F# code back into a `DesignerNode` tree for round-trip support.

**File**: `src/Fenix.Designer/FSharpDesignerParser.fs` (new)

### Types

```fsharp
type ParseResult = {
    Root: DesignerNode option
    Errors: string list
    Warnings: string list
}

type ParseContext = {
    ModuleName: string
    CurrentParent: string option
    NodeMap: Map<string, DesignerNode>
}
```

### Behavior

The `CodeGen.generateFullFSharpModule` produces structured F# code. The parser must:
1. Detect the module declaration
2. Parse `let` bindings for control creation
3. Reconstruct `DesignerNode` tree from property assignments
4. Handle nested `vstack`/`hstack` containers

### Tasks

| Task | Estimate | AI % |
|------|----------|------|
| Create `FSharpDesignerParser.fs` with types | 2h | 70% |
| Implement module declaration parsing | 2h | 65% |
| Parse `let` bindings and detect control constructors | 4h | 40% |
| Parse property assignments (`with Name = ...`) | 4h | 40% |
| Reconstruct `DesignerNode` tree from parsed data | 5h | 30% |
| Handle nested container structures | 4h | 30% |
| Unit tests for round-trip fidelity | 4h | 45% |
| Integration with designer state restoration | 3h | 40% |

---

## 5.3 File Explorer Panel

**Duration**: 2 days | **AI-automatable**: 65%

Tree view showing project file structure with expandable directories.

**File**: `src/Fenix.IDE/FileExplorer.fs` (new)

### Types

```fsharp
type FileTreeNode = {
    Name: string
    RelativePath: string
    IsDirectory: bool
    IsExpanded: bool
    Children: FileTreeNode list
    FileKind: FileKind option
}

type FileExplorerState = {
    Root: FileTreeNode
    SelectedPath: string option
    ExpandedPaths: Set<string>
    ContextMenuTarget: string option
}
```

### Behavior

- Render project files as tree with `TreeView` control
- Directories expandable/collapsible on click
- File type icons (`.fs` = F# icon, `.fsx` = script, `.resx` = resource)
- Single click to select, double click to open
- Right-click context menu: Open, Rename, Delete, New File, New Folder
- Drag-and-drop to reorder files

### Tasks

| Task | Estimate | AI % |
|------|----------|------|
| Create `FileExplorer.fs` with types | 2h | 70% |
| Build tree from `FenixProject.Files` | 3h | 65% |
| Implement expand/collapse with state tracking | 2h | 60% |
| Render file type icons (text-based indicators) | 2h | 55% |
| Wire double-click to `OpenFile` message | 1h | 75% |
| Implement right-click context menu | 4h | 40% |
| Implement New File / New Folder dialogs | 3h | 50% |
| Implement Rename (inline edit) | 3h | 45% |
| Implement Delete with confirmation | 2h | 60% |

---

## 5.4 File Dialogs

**Duration**: 2 days | **AI-automatable**: 60%

Custom file open/save dialogs built with Fenix DSL.

**File**: `src/Fenix.Controls/FileDialog.fs` (new)

### Types

```fsharp
type FileDialogMode =
    | OpenFile
    | SaveFile
    | SelectFolder

type FileDialogState = {
    Mode: FileDialogMode
    CurrentPath: string
    SelectedFile: string option
    FileName: string
    Filter: string
    FilterExtensions: string list
    IsVisible: bool
    Directories: string list
    Files: string list
}
```

### Behavior

- TreeView for directory navigation (left panel)
- File list with name/size/date columns (right panel)
- TextInput for filename at bottom
- ComboBox for file type filter
- Open/Save/Cancel buttons
- Keyboard: Enter to confirm, Escape to cancel, Backspace to go up

### Tasks

| Task | Estimate | AI % |
|------|----------|------|
| Create `FileDialog.fs` with types | 2h | 70% |
| Implement directory listing and navigation | 3h | 60% |
| Implement file listing with extension filter | 2h | 65% |
| Build UI layout with Fenix DSL | 4h | 45% |
| Implement keyboard navigation | 2h | 55% |
| Wire to `IdeMsg` for open/save actions | 2h | 60% |
| Handle path normalization and validation | 1h | 70% |

---

## 5.5 NuGet Package Manager UI

**Duration**: 3 days | **AI-automatable**: 45%

Package search, install, update, and remove through a UI panel.

**File**: `src/Fenix.IDE/PackageManager.fs` (new)

### Types

```fsharp
type PackageInfo = {
    Id: string
    Version: string
    Description: string
    Authors: string
    Downloads: int
    IsInstalled: bool
    InstalledVersion: string option
}

type PackageManagerState = {
    SearchQuery: string
    SearchResults: PackageInfo list
    InstalledPackages: PackageInfo list
    SelectedPackage: PackageInfo option
    IsVisible: bool
    IsLoading: bool
    SelectedTab: PackageTab
}

type PackageTab =
    | Browse
    | Installed
```

### Behavior

- Search bar at top with debounced search (300ms)
- Browse tab: search results from NuGet API
- Installed tab: packages in current project
- Package detail pane: name, version, description, install/update/remove buttons
- Version selector dropdown for installed packages
- Uses `dotnet add package` / `dotnet remove package` CLI commands

### Tasks

| Task | Estimate | AI % |
|------|----------|------|
| Create `PackageManager.fs` with types | 2h | 70% |
| Implement NuGet API search (HTTP client) | 5h | 35% |
| Implement browse tab with search results | 3h | 50% |
| Implement installed tab from project metadata | 2h | 60% |
| Build UI layout with tabs and package list | 4h | 40% |
| Implement install via `dotnet add package` | 3h | 45% |
| Implement remove via `dotnet remove package` | 2h | 55% |
| Implement version selector | 2h | 50% |
| Add package detail pane | 2h | 50% |
| Wire to `IdeMsg` and refresh project metadata | 2h | 55% |

---

## Exit Criteria

- [ ] Project metadata with package references
- [ ] Recent projects list persisted to disk
- [ ] F# designer parser (round-trip: design -> code -> design)
- [ ] File explorer with tree view, expand/collapse
- [ ] File type icons and context menu
- [ ] Custom file open/save dialogs
- [ ] NuGet package manager with search, install, remove
- [ ] All existing tests pass: `dotnet run --project tests/Fenix.Designer.Tests`
