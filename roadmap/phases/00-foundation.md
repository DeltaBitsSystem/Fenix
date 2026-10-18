# Phase 0: Foundation Stabilization

> Historical: superseded by [ROADMAP.md](../../ROADMAP.md) and [roadmap/plan/](../plan/). Kept for traceability.

> Last updated: 2026-09-08
> Status: partially complete

Critical fixes and gaps that must be resolved before building higher-level features.

---

## 0.1 Fix PopClip/PopTransform No-ops (completed)

**Priority**: High
**Duration**: 4 hours (AI-automatable: 60%)
**Dependency**: None
**Files**: `src/Rendering/Fenix.Render.Skia/SkiaCanvas.fs`

`SkiaCanvas` now saves the canvas state before applying a clip or transform and restores it in the matching `PopClip` or `PopTransform`. `ScrollContainer` and `OutputPanel` use these operations.

```fsharp
member _.PopClip() = canvas.Restore()
member _.PopTransform() = canvas.Restore()
```

`PushClip` and `PushTransform` must call `canvas.Save()` before applying clip/transform so the stack depth matches.

---

## 0.2 LayoutManager integration (completed)

**Priority**: High
**Duration**: 30 minutes (AI-automatable: 100%)
**Dependency**: None
**Files**: `src/Fenix.Layout/LayoutManager.fs`

`LayoutManager.fs` is part of the current `Engine.compute` path. It resets and invalidates the root before executing the measure pass; `Measure` uses the cached constraint and measure result when valid. It is not dead code and is retained for the current alpha implementation.

---

## 0.3 Remove Duplicate Types from Render

**Priority**: Medium
**Duration**: 1 hour (AI-automatable: 90%)
**Dependency**: None
**Files**: `src/Rendering/Fenix.Render/Types.fs`

`Fenix.Render/Types.fs` redefines `StrokeStyle`, `FillStyle`, `TextStyle`, and `ImageHandle` — all of which already exist in `Fenix.Core/Types.fs`. This causes ambiguous type resolution when both namespaces are open.

**Fix**: Delete the duplicate definitions from `Types.fs`. Update `Fenix.Render/ICanvas.fs` to use `Fenix.Core` types (it already opens `Fenix.Core`). Verify `SkiaCanvas.fs` compiles — it already imports `Fenix.Core` directly.

After removal, `Types.fs` should contain only:

```fsharp
namespace Fenix.Render
```

(no type definitions — all types come from `Fenix.Core`)

---

## 0.4 Add Text Wrapping to TextBlock

**Priority**: High
**Duration**: 1 day (AI-automatable: 50%)
**Dependency**: None
**Files**: `src/Fenix.Core/Types.fs`, `src/Fenix.Dsl/ToLayout.fs`, `src/Fenix.Dsl/Paint.fs`

`TextBlockData` already has a `Wrap: bool` field (`Types.fs:166`), but no code reads it. When `Wrap = true`, the measure and paint functions must split runs at width boundaries.

**Measure** (`ToLayout.fs` `measureTextBlock`): When `data.Wrap = true`, split each run's text at the constraint's `MaxWidth` boundary. Count additional lines for each break. Return `{ Width = min(maxLineWidth, maxWidth); Height = lineHeight * lineCount }`.

**Paint** (`Paint.fs` `paintTextBlock`): When `data.Wrap = true`, split text runs at word boundaries that fit within `rect.Width`. Render each fragment as a separate line.

---

## 0.5 Add Text Truncation to Text

**Priority**: Medium
**Duration**: 4 hours (AI-automatable: 60%)
**Dependency**: None
**Files**: `src/Fenix.Dsl/Paint.fs`

When a `Text` element's measured width exceeds its container width, show ellipsis ("..."). Requires iterative measurement: shorten text from the end until `measureText(truncated + "...", style).Width <= containerWidth`.

**Where**: `Paint.paint` function, inside the `Some txt` branch (~line 96). After measuring `textSize`, if `textSize.Width > result.Rect.Width`, truncate.

---

## 0.6 Verify and Expand Control Tests

**Priority**: Medium
**Duration**: 1 day (AI-automatable: 85%)
**Dependency**: None
**Files**: `tests/Fenix.Controls.Tests/*.fs`

18 test files already exist covering the current controls, including `SearchPanel`. Follow the pattern in `TextInputTests.fs`: test `create` returns correct `Kind`, stores state in `Extra`, applies props, sets theme/key, and has event handlers.

**Existing coverage** (18 files, all registered in `Program.fs`):

| File | Control |
|---|---|
| `CheckboxTests.fs` | Checkbox |
| `ComboBoxTests.fs` | ComboBox |
| `RadioButtonTests.fs` | RadioButton |
| `SliderTests.fs` | Slider |
| `TextInputTests.fs` | TextInput |
| `TreeViewTests.fs` | TreeView |
| `ListViewTests.fs` | ListView |
| `DataGridTests.fs` | DataGrid |
| `MenuTests.fs` | Menu |
| `TabControlTests.fs` | TabControl |
| `DialogTests.fs` | Dialog |
| `ScrollContainerTests.fs` | ScrollContainer |
| `SplitterTests.fs` | Splitter |
| `DocumentTabsTests.fs` | DocumentTabs |
| `OutputPanelTests.fs` | OutputPanel |
| `ToolBarTests.fs` | ToolBar |
| `CodeEditorTests.fs` | CodeEditor |
| `SearchPanelTests.fs` | SearchPanel |

The controls project currently reports 124 passing tests.

---

## Exit Criteria

- [x] PopClip/PopTransform restore canvas state correctly (ScrollContainer scrolls, OutputPanel clips)
- [x] `LayoutManager.fs` is wired through `Engine.compute`
- [ ] `Fenix.Render/Types.fs` contains no duplicate type definitions
- [ ] TextBlock word-wrap works when `Wrap = true`
- [ ] Text truncation shows ellipsis when text exceeds container width
- [x] All 18 current controls have test files registered in `Program.fs`
