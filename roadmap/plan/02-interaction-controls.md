# P2 — Interaction and Controls

> Status: in-progress. Depends on: P1.

## Goal

Make the framework feel like a real UI toolkit: complete input routing, a focus
model, text editing with caret/selection/clipboard, text wrapping, and every
control in the catalog actually interactive.

## Exit criteria

- [ ] Wheel scrolls scrollable content under the pointer; hover, copy/cut/paste,
      value/checked changes and IME composition reach the focused element.
- [ ] Tab/Shift+Tab and click focus move through focusable elements; focus ring
      is visible; focus survives typing and model updates.
- [ ] `TextInput` supports caret positioning, selection, clipboard, Home/End,
      word navigation and horizontal scroll; `CodeEditor` paints caret and
      selection and scrolls.
- [ ] Long text wraps inside its container; truncation with ellipsis is
      available; multi-line text measures and paints correctly.
- [ ] Slider drags, ComboBox opens/selects/dismisses, Splitter drags with
      minimum sizes, TabControl switches pages, TreeView expands/collapses,
      ListView selects, DocumentTabs close and add, Dialog does not close on
      inner clicks, OutputPanel clears only via its button.
- [ ] All interaction behavior is covered by tests that drive synthetic input
      through the headless runtime.

## Input and focus

| ID | Task | Deliverable and acceptance | Size |
|---|---|---|---|
| [x] P2.T1 | Input routing completeness | Dispatch `OnScroll` (wheel, hit-tested under pointer), `OnMouseEnter`/`OnMouseLeave` (enter/leave diff on move), primary vs secondary button semantics, `OnCopy`/`OnCut`/`OnPaste` (Ctrl/Cmd shortcuts routed above Platform), `OnValueChanged`/`OnCheckedChanged`, `CompositionChanged`/`CompositionEnded` to the focused element. Acceptance: runtime tests per event. Done 2026-10-19: wheel scroll goes to the nearest `OnScroll` in the hit chain, hover diffs fire enter/leave, secondary press focuses without clicking, Ctrl/Cmd C/X/V reach the focused element's clipboard handlers and are consumed, composition update/end reach the focused element; `Element` gains `OnCompositionChanged`/`OnCompositionEnded` plus props; `HitTest.findChain`. `OnValueChanged`/`OnCheckedChanged` stay control-owned (Checkbox/RadioButton invoke them from their click handlers, drag is P2.T10) and keep their Controls tests. 7 new runtime tests and 2 hit-chain tests. | M |
| [x] P2.T2 | Focus model | A focus manager owns the focused key: tab order from visual order, Shift+Tab, click-to-focus on focusable elements, focus ring rendering, `OnFocus`/`OnBlur` exact-once, focus preserved across frames and model updates. Acceptance: focus traversal and click tests. Done 2026-10-19: `Focus` module owns the focused key and emits blur/enter actions in order; the runtime delegates click, Tab/Shift+Tab and clear-focus to it, requests a frame only when the key changes and paints a 2px accent ring for the marked element; 7 pure focus tests, 1 runtime stability test and 1 paint-ring test. | M |
| [x] P2.T3 | State key stability | Fix the `TextInput` state key that includes typed text (breaks focus per keystroke); define how control state keys derive from user `Key` or stable node path. Record decision in ADR-0006 together with state ownership. Acceptance: focus survives typing test. Done 2026-10-20: an explicit `key` prop wins, otherwise the default derives from the placeholder (`textInput.<placeholder>`) and never from typed text; ADR-0006 records the state-key contract; 3 key-stability tests green. | S |
| [x] P2.T4 | Keyboard navigation hardening | Replace the O(n²) list append in `KeyboardNavigation`; cover skip-disabled and wrap behavior. Acceptance: unit tests. Done 2026-10-19: `collectFocusable` accumulates in a `ResizeArray`, skips `controls.isEnabled = false` elements, and 5 new tests cover disabled skipping plus forward/backward/single-element wrap. | S |

## Text

| ID | Task | Deliverable and acceptance | Size |
|---|---|---|---|
| [x] P2.T5 | Editing core | Shared text editing model in `Fenix.Controls/Editor`: caret, selection anchor, insert/delete ranges, word/line movement, Home/End, select-all, clipboard payloads, coalesced undo groups per typing burst. Both `TextInput` and `CodeEditor` consume it. Acceptance: unit tests of the model only. Done 2026-10-19: `Editor.Editing` model with burst-coalesced undo, word/document movement and clipboard payloads wired into both controls; 23 model tests green. | M |
| [x] P2.T6 | TextInput completion | Caret painting with blink, selection painting, click-to-caret using measured offsets, horizontal scroll for overflow, placeholder color from theme, clipboard shortcuts. Acceptance: interaction tests plus screenshot. Done 2026-10-20: selection and steady caret painting, click/drag caret placement from measured offsets, horizontal scrolling, secondary-color placeholder and clipboard routing through `OnCopy`/`OnCut`/`OnPaste`; caret blink deferred because it needs a control timer or a new platform contract; 11 interaction tests green. Screenshot: `screenshots/ide-textinput-selection.png` shows the focused property field with a painted selection. Internal caret/selection changes now repaint because the runtime requests a frame after delivered input events. | M |
| [x] P2.T7 | CodeEditor completion | Paint caret and selection; use `ScrollTopLine`; vertical scrollbar; click positioning; double-click word selection; keep the current one-line tokenizer behavior until P2.T8. Acceptance: tests plus screenshot of the IDE editor. Done 2026-10-20: `CodeEditor` paints the caret, selection, line numbers and scrollbar through its render callback, renders only `visibleWindow` lines from `ScrollTopLine`, maps clicks with measured character width and line height, extends selections on captured drag and selects the word on double-click; 14 new tests (39 in the CodeEditor list, 230 in the suite). Screenshots: `screenshots/ide-codeview-caret.png` and `screenshots/ide-codeview-selection.png` show the focused editor with caret and a multi-line drag selection. | M |
| [x] P2.T8 | Multi-line F# tokenizer | Block comments `(* *)`, nested where F# allows, triple-quoted strings, backtick identifiers, attributes `[<...>]`, char literals; keep it linear-time. Acceptance: tokenizer tests over a fixture file. Done 2026-10-19: `FSharpTokenizer.tokenizeDocument` carries nested block-comment, triple-string and attribute state across lines, tokenizes backtick identifiers and char literals, and `CodeEditor` paints from per-line token arrays; 10 tokenizer tests green. | M |
| [x] P2.T9 | Text layout | Wrapping against the measure constraint, line breaking, ellipsis/truncation modes, multi-line paint with alignment and line height. Touches `Fenix.Core TextMetrics`, `Fenix.Layout Measure`, `Fenix.Dsl ToLayout/Paint`. Acceptance: measure/paint golden tests; `text` without explicit style still measures with the theme style. Done 2026-10-20: `Fenix.Layout.TextLayout` breaks explicit newlines, wraps on word boundaries and character-breaks overlong words; `textWrap`/`textMaxLines` props drive measure through `MeasureContent` against the parent constraint and paint renders aligned multi-line text with last-line ellipsis; layout now receives the themed tree so text without `textStyle` measures with the theme font; 8 layout tests, 2 measure and 2 paint tests. | L |

## Controls

| ID | Task | Deliverable and acceptance | Size |
|---|---|---|---|
| [x] P2.T10 | Slider | Drag with pointer capture (updates travel only to the grabbed control), `onChanged` on drag, keyboard arrows/Home/End, focus ring. Acceptance: synthetic drag test. Done 2026-10-20: pointer down/move/up map pointer x through pure `valueAtX`/`xAtValue` helpers with clamping, emit `onChanged` and `OnValueChanged` only on real changes, arrow keys move by 1% of the range and Home/End jump to the bounds, disabled (`controls.isEnabled`) state blocks input, and the stable `slider` key keeps pointer capture and focus alive across model updates; 18 new tests cover helpers, drag, keyboard, disabled and key stability. | M |
| [x] P2.T11 | ComboBox | Open/close on click, item hover and selection, `onChanged`, click-outside dismissal, keyboard navigation and typing selection. Acceptance: tests. Done 2026-10-20: press opens/closes the dropdown, item hit testing uses the rendered bounds, hover tracks the pointer and feeds Enter commit, selection fires `onChanged` only for a changed index, Up/Down/Home/End/Enter/Space/Escape drive the dropdown through a pure `keyboardAction` helper, blur dismisses it, disabled state blocks input, and rendering shows the selected label plus hover/selected items; 21 new tests cover helpers, pointer, keyboard, dismissal, disabled and rendering. | M |
| [x] P2.T12 | Splitter | Real drag with minimum pane sizes, ratio reported through a callback prop, resize cursor via `ICursorService`, double-click reset optional. Acceptance: drag test. Done 2026-10-20: the divider drags through runtime pointer capture and reports the clamped ratio through `onValueChanged`; pane minimums come from each pane's `MinWidth`/`MinHeight`; the divider key derives from the container key (`<key>.divider`) so capture survives re-renders; a new `cursor` prop plus runtime cursor routing drives `ICursorService`; 6 new splitter tests and 1 runtime cursor test. Double-click reset was not implemented. | M |
| [x] P2.T13 | TabControl and DocumentTabs | TabControl: per-tab hit test, `onTabChanged`, only the active page laid out and painted. DocumentTabs: per-tab hit test (remove cyclic click), close-button hit area, `onCloseTab`/`onNewTab`. Acceptance: tests. Done 2026-10-21: TabControl maps header clicks to indexes through pure `tabAt`/`tabHeaderRect`, emits `onTabChanged` only on a real change, reserves the header row through container padding, keeps only the active page as a laid-out/painted child, and derives page keys from the control key plus tab index. DocumentTabs lays tabs out with measured widths, hit-tests each tab plus a 24px close area and the add button, and dispatches `onTabClick`/`onCloseTab`/`onNewTab` from the pressed location instead of cycling. 17 TabControl and 20 DocumentTabs tests green. | M |
| [x] P2.T14 | TreeView and ListView | TreeView: expand/collapse with `onToggle`, selection, indentation guides. ListView: selection with `onSelected`, scroll support, virtualization above a threshold with tests. Acceptance: tests. Done 2026-10-21: `TreeView` flattens visible nodes from the expanded set, toggles parents from the indentation hit region, paints selection and depth guides, and reports selection through the new `TreeView.onSelect` prop; `ListView` selects through pointer and keyboard with `onSelected`, keeps a keyed scroll offset across frames with wheel scrolling and a scrollbar, and only paints the visible window above 50 rows. `TreeView.create` and `ListView.create` signatures are unchanged; 22 TreeView and 24 ListView tests green. | M |
| [x] P2.T15 | DataGrid | Row/column selection, column resize, header click sort hook; virtualization for large row counts. Editing stays out of scope. Acceptance: tests. Done 2026-10-21: `DataGrid` selects rows and columns through pointer and keyboard with `onRowSelected`/`onColumnSelected`, resizes columns by dragging header boundaries with a 40px minimum and `onColumnResized`, toggles Ascending/Descending from header clicks through `onSort`, and only paints the visible row window above 50 rows; callbacks and seeded selection use `DataGrid` prop helpers so `DataGrid.create` keeps its signature, editing remains out of scope. 27 DataGrid tests green. | M |
| [x] P2.T16 | Dialog | Modal semantics: only explicit buttons close, Enter/Escape mapping, focus trapped inside while open, no fixed 400x300; overlay sized from window metrics. Acceptance: tests. Done 2026-10-21: the dialog builds a surface capped at 720x560 with a 48px window margin, header/body layout and a real close button; when closed it renders zero-size. `Dialog.ModalKey` marks the modal root so the runtime restricts Tab/Shift+Tab to its `OnFocus` subtree, focuses the first focusable element when it opens and routes Escape to the modal root's `OnKeyDown`; the root itself has no click-to-close handler. 11 Dialog tests plus 2 runtime modal tests green. | M |
| [x] P2.T17 | ScrollContainer and OutputPanel | Scroll wheel drives a persistent offset (state no longer discarded); scrollbar visuals; clip respected. OutputPanel: clear only via button hit area; tail-follow behavior; scroll preserved. Acceptance: tests. Done 2026-10-21: ScrollContainer keeps its offset in a module-level `ConcurrentDictionary` keyed by the explicit `key` prop (default `scrollContainer`), clamps to content minus viewport on wheel and render, clips and translates children, and paints a track plus proportional thumb with a 24px minimum; OutputPanel keeps offset and a tail-follow flag in the same kind of store keyed by `outputPanel`, preserves the offset when output arrives while detached, re-follows only after scrolling back to the bottom, and clears only from the clear-button rect. 20 ScrollContainer and 17 OutputPanel tests. | M |
| [x] P2.T18 | Interaction states | Hover/pressed/disabled visuals and cursor changes for Button, TextInput, Checkbox, RadioButton, Slider, ComboBox; theme tokens for those states in `ExtendedTheme`. Acceptance: screenshots plus prop tests. Done 2026-10-21: `ExtendedTheme.Interactive` holds hover/pressed background and border plus disabled background/foreground colors; buttons tint fill and border and mute text when disabled, TextInput/ComboBox use `Cursor.Text` with hover/pressed borders, Checkbox/RadioButton/Slider use `Cursor.Hand` with stateful marks, track and thumb, and all six controls consume `ElementKeys.IsHovered`/`IsPressed` when the runtime injects them. 26 new tests: Checkbox 11, RadioButton 10, Slider 28, ComboBox 32 and TextInput 29 green; Dsl 31 green. Screenshots: `screenshots/tasktracker-hover.png`, `screenshots/tasktracker-pressed.png` and `screenshots/tasktracker-textinput-hover.png`; the runtime injects the flags by layout path, so controls without a key also get hover/pressed visuals. | M |

## Hardening

| ID | Task | Deliverable and acceptance | Size |
|---|---|---|---|
| [x] P2.T19 | Hot-path cleanup | Skip measure logging formatting when disabled; replace `Array.IndexOf` structural comparison in `Measure.fs:228` with reference-based lookup; remove remaining dead runtime state. Acceptance: benchmarks unchanged or better; tests green. Done 2026-10-20: `Logger.debugLazy` formats only when Debug logging for the area is enabled, and `redistributeSpace` sorts through a reference-keyed index dictionary instead of `Array.IndexOf` over a freshly remapped array; runtime state left after P1 is all read. Layout 145 and Elmish 58 green; the benchmark run is deferred to post-integration because Controls was mid-edit. | S |
| [x] P2.T20 | Interaction test suite | Synthetic-input tests through the headless runtime for every control above plus cross-cutting cases (focus while typing, clipboard routing, wheel-to-scroll). Acceptance: suite green; counts recorded in `roadmap/testing.md`. Done 2026-10-21: new `InteractionTests.fs` drives the headless runtime with synthetic pointer, key and text events for TextInput focus/typing across model updates, Slider drag, Checkbox, RadioButton, Button, ComboBox keyboard selection, TabControl headers, DocumentTabs close, TreeView toggle and selection, ListView rows, DataGrid rows, Splitter drag and CodeEditor typing; `RuntimeTests.fs` adds the modal focus trap/Escape cases and hover/pressed marker injection. Wheel-to-scroll and clipboard routing already had runtime tests. Elmish 78 tests green. | L |
| P2.T21 | Sample refresh | Update `Sample.TaskTracker` into the interactive controls showcase (slider, combo, tabs, list); update `Sample.TodoApp` for caret/selection; document commands. Acceptance: samples build and smoke-run | S |

## Notes

- ADR-0006 (state ownership) must land before P2.T3 and shape T10–T18:
  ephemeral UI state (caret, scroll offset, dropdown open) lives in control
  state keyed stably; application data lives in the Elmish model.
- Pointer capture is required by drag interactions (slider, splitter, resize in
  P3): add it to the runtime as part of P2.T10's infrastructure if missing.
- Keep `Element` layout-free; new interaction state must not become fields on
  `Element` unless the state model says so.

## Verification

```bash
dotnet build Fenix.slnx -c Debug
for p in Core Layout Dsl Controls Elmish Designer IDE; do dotnet run --project tests/Fenix.$p.Tests; done
timeout 20s dotnet run --project samples/Sample.TaskTracker
timeout 20s dotnet run --project src/Fenix.IDE
```
