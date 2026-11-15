# P3 — Designer

> Status: planned. Depends on: P2.

## Goal

Turn the designer from a document editor with a preview into a real visual
composition tool: drag/drop, move, resize, multi-select, guides, typed
inspector, complete control catalog and complete export coverage — all through
validated document transactions, so every gesture is one undo step and every
action is available headlessly.

## Exit criteria

- [ ] Compose a form by dragging controls from the toolbox and moving existing
      nodes, with insertion preview, in one undo step per gesture.
- [ ] Resize nodes with visible handles, correct cursors and minimum sizes.
- [ ] Ctrl+click extends selection; delete removes the selection in one
      transaction; clipboard copy/cut/paste remaps IDs correctly.
- [ ] Alignment guides and optional grid snapping work while dragging.
- [ ] Every control in the toolbox either exports with a compilation test or is
      visibly marked preview-only. No silent trap remains.
- [ ] The inspector edits every property with a typed editor.
- [ ] `DesignCli` exposes the same operations the UI uses; a headless script can
      reproduce any UI gesture.

## Tasks

| ID | Task | Deliverable and acceptance | Size |
|---|---|---|---|
| [x] P3.T1 | Designer geometry | A module that maps the current document, the preview constraint and the layout result to `nodeId -> Rect` (including nested containers), reusing the existing Element/Layout pipeline. Acceptance: unit tests with a nested document. Done 2026-10-21: `DesignerGeometry.compute`/`computeWithMeasure` render the existing `DesignerCanvas` preview through `ToLayout.toLayoutNode` and `LayoutCompute.compute`; `tryFind`, `nodeAt` and `containerAt` cover lookup, deepest hit testing and drop containers; preview keys centralized in `DesignerCanvas.nodeKey`/`tryNodeId`; 5 new tests cover nested containers, constraint resizing, hit testing, drop containers and determinism. | M |
| [x] P3.T2 | Real drop targets | Rewrite `findDropTarget` against P3.T1 geometry: nearest containing container, insertion index from child rects, no zero-size rects, deterministic result. Acceptance: tests for overlap, nesting and edges. Done 2026-10-21: `DragDrop.find : DesignerNode -> Map<string, Rect> -> Point -> DropTarget option` resolves the deepest container through `DesignerGeometry.containerAt` and derives the insertion index from direct child rects (row axis when children sit side by side, otherwise column; index is the document position of the first child whose midpoint is at or after the pointer, so exact midpoints insert before that child). Zero-size children are skipped for midpoint tests while indices remain document positions; containers with no measurable children accept index 0; pointer outside every container returns `None`. 7 new tests cover nested containers, midpoint overlap/identical rects, borders, outside points, empty containers, zero-size children and repeated-call determinism. | M |
| [x] P3.T3 | Hover | Assign `HoveredId` from pointer-over geometry; paint hover border; clear on leave. Acceptance: tests plus screenshot. Done 2026-10-21: `DesignerHover.hoverAt` resolves the pointer through `DesignerGeometry.nodeAt` with the preview theme and viewport, and `clear`/the canvas leave handler reset `HoveredId`; `GeometryCache` reuses preview geometry keyed by document reference, theme and size and invalidates on any change; `DesignerCanvas.createHover`/`renderDesignerNodeWithHover` wire `onMouseEnter`/`onMouseLeave` without altering selection or drag state; hover paints a 1px `theme.Interactive.HoverBorder` outline, distinct from the 2px `theme.Accent.Primary` selection outline. 8 new tests cover deepest-child hover, leaving all rects, node-to-node moves, document/history immutability, outline distinction, drag/resize suppression, cache reuse/invalidation and enter/leave wiring. Screenshot pending orchestrator capture. | S |
| [x] P3.T4 | Drag from toolbox | Press-drag from palette with in-canvas preview; drop inserts via a single `InsertNode` transaction; keep click-to-insert. Acceptance: gesture test producing one undo entry. Done 2026-10-27: `ToolboxDrag` models idle, armed (4 px threshold) and dragging with the current pointer, drop target and preview rect; `DesignerCanvas.startToolboxDrag` seeds the session while `DesignerDrag.update`/`cancel`/`release` resolve targets through `GeometryCache` and `DragDrop.find`; `release` commits exactly one `InsertNode` transaction, selects the new node and preserves undo/redo; the target container paints a translucent `Accent.Subtle` fill with a 2 px `Accent.Hover` outline and hover is suppressed during the gesture; `ToolboxPalette.createWithDrag` exposes press/move/release hooks without `onClick`, and `DropResult`/`shouldClick` keep click-to-insert single. 11 new tests cover threshold versus drag, target and preview updates, drop parent/index, undo/redo, Escape/leave and outside cancel, invalid targets, hover suppression and toolbox wiring. Studio host call-site wiring remains. | M |
| P3.T5 | Node move and reorder | Drag existing nodes with insertion indicator; `MoveNode` transaction with post-removal index semantics; invalid targets rejected by existing validation. Acceptance: tests | M |
| P3.T6 | Multi-select | Ctrl+click toggles selection; visuals for multi-selection; delete and property edits apply to selection where meaningful; selection survives layout changes. Rubber-band selection is optional for this phase. Acceptance: tests | M |
| P3.T7 | Resize with handles | Paint 8 handles from geometry; drag resizes `Width`/`Height` properties respecting minimums; one transaction per gesture (commit on release); handle cursors through `ICursorService`. Acceptance: tests for each handle direction | L |
| P3.T8 | Alignment guides and grid | Guides against sibling/container edges and centers while dragging; snap threshold; grid rendering with `ShowGrid`/`GridSize` and snap toggle in the toolbar. Acceptance: tests of snap calculations | M |
| P3.T9 | Designer clipboard | Copy/cut/paste using `copyNode` with ID remapping; keyboard shortcuts routed per focus without double-handling; paste targets the selected container; one transaction. Acceptance: tests including ID collision cases | M |
| P3.T10 | Control catalog | One module that is the single source of truth per `ControlKind`: default properties, typed property metadata (name, type, editor, allowed values), toolbox category, preview renderer, export support, serialization support. Toolbox, inspector, preview, validation and export all read it. The toolbox marks non-exportable kinds explicitly and the inspector warns on save/export. Acceptance: tests asserting catalog/palette/export consistency | L |
| P3.T11 | Typed inspector | Editors from catalog metadata: boolean toggle, number field with validation, color picker (swatches plus hex), enum dropdown, text field; grouped sections; values validated by `DesignerDocument.parse`. Acceptance: per-editor tests plus screenshot | M |
| P3.T12 | Export coverage | Generate F# for TabControl, TreeView, ListView, DataGrid, Image, Dialog, TextBlock, MenuBar/MenuItem; static initial content for collections; compilation test per kind (extend the existing IDE integration pattern). Binding model for data-driven controls is deferred to a binding ADR after this task. Acceptance: every catalog kind covered | L |
| P3.T13 | Preview completeness | Render every catalog kind in the canvas preview; remove "not implemented" paths reachable from the palette. Acceptance: snapshot tests | M |
| P3.T14 | Undo/redo correctness | One gesture equals one transaction across toolbox drops, moves, resizes, deletes and pastes; fix double Ctrl+Z/Y routing in Split mode (audit F-15); per-focus routing documented. Acceptance: regression tests | M |
| P3.T15 | Headless parity | Extend `DesignCli`: `export --module <name>`; `apply` accepts every operation used by gestures; add `--design geometry` (prints node rects) so agents can verify visual state. Acceptance: CLI tests mirroring UI gesture tests | M |
| P3.T16 | Canvas chrome | Ruler/zoom optional; at minimum: consistent canvas padding, resize handles above content, selection colors from theme, grid under content. Acceptance: screenshot review | S |

## Notes

- All gestures must reuse the existing validated transaction engine
  (`DesignerDocument`/`DocumentHistory`); never mutate `DesignerNode` directly.
- The designer must not invent geometry: reuse the exact layout pipeline the
  preview uses, or gestures will drift from what users see.
- P5.T19 implements the typed catalog data module needed by the AI design
  schema; the toolbox, inspector and export integration in P3.T10 remain paused
  behind P10 and must consume that module when they resume.
- Keep `DesignerMsg` types only if P3 uses them; delete dead types otherwise.

## Verification

```bash
dotnet build Fenix.slnx -c Debug
dotnet run --project tests/Fenix.Designer.Tests
dotnet run --project tests/Fenix.IDE.Tests
timeout 20s dotnet run --project src/Fenix.IDE
dotnet run --project src/Fenix.IDE -- --design export MainForm.fenix.json /tmp/View.fs
```
