# Fenix improvements driven by FootballEngine

Status: sections 1–4 implemented (API hygiene and the paint-order test first, then
layout, drawing and controls, in that order); sections 5–8 (drag-and-drop second
pass, automation, scene integration, packaging) deferred. The signature convention
of 3.2 applies to the new controls and `TextInput.createInContext`; legacy
theme-first signatures remain and are listed with their migration path in
`docs/custom-controls.md`. Source: the port of FootballEngine's client to Fenix
(2026-12), recorded entry by entry in [../dogfooding/footballengine.md](../dogfooding/footballengine.md).
Every item below names the field notes that justify it and what FootballEngine gains.

The rule for this plan: a feature lands in Fenix with its own test and a sample or doc,
then FootballEngine moves its submodule pin and deletes its workaround. A workaround that
survives the move is a sign the feature is wrong.

## Priorities

| # | Area | Why first |
|---|---|---|
| 1 | Layout: placement, fractions, grid | Three pages work around it with measured constants; one is visibly wrong (Tactics keeper) |
| 2 | Drawing: path paint, gradients, clips, strokes | Shirts, crests, charts and borders are hand-built from rectangles |
| 3 | Controls the game keeps rebuilding | Progress bars were drawn by hand on five pages |
| 4 | API hygiene | Cheap, and every new page session trips on the same names |
| 5 | Drag and drop, second pass | The team sheet works but gives no feedback while dragging |
| 6 | Automation and diagnostics | Shots and the probe still poll and lose GPU timings |
| 7 | Scene integration | The 3D match cannot take input or live in part of a page |
| 8 | Packaging | Builds compile Fenix every time; release needs bundled natives |

Items inside an area are ordered by value to FootballEngine.

## 1. Layout

### 1.1 Absolute placement inside an overlay

Notes: "Grow spacers in an overlay lay out taller than the overlay", "Pitch nodes need hit
testing by hand", "A chip in a centred row sits at the top".

Today a pitch node is placed with spacer stacks (`grow y`, node, `grow (1-y)`), which lays
out taller than the overlay, so Tactics uses measured fractions (0.55, 0.72).

Design: add `Position` to `LayoutProps`:

```fsharp
type Offset = Px of float32 | Fraction of float32      // Fraction of the parent's content box
type Placement =
    { Left: Offset option; Top: Offset option; Right: Offset option; Bottom: Offset option
      Anchor: Point }                                   // 0..1 of the child's own size; (0.5, 0.5) centres it
type Position = Flow | Absolute of Placement
```

An `Absolute` child is laid out at its measured size, takes no space from its siblings and
is placed relative to the parent's content box. DSL: `placeAt (Fraction x) (Fraction y)`,
`anchor 0.5f 0f`. Hit testing already follows arranged rects, so drag targets keep working.

Accept: a test lays out a 400x500 overlay with children at (0.5, 0.9) anchored top centre
and checks the rect; a child whose bottom would pass the parent stays where asked (no
clamping), and a `clampInside` flag keeps it inside. Fix the spacer bug itself in the same
change, with a regression test: `vstack [heightFill] [grow y; node; grow (1-y)]` in an
overlay must end at the overlay's bottom.

FootballEngine: Tactics places shirts at the formation's true coordinates and drops both
measured constants; the match report's shot map and heat maps place markers the same way.

### 1.2 Fraction sizes and aspect ratio

Notes: "No progress bar, and no fraction-of-parent width", "A full-width scroll page is
wider than the original's column", "Text does not shrink to its parent without a width".

Design: `Size` gains `Fraction of float32` beside `Px`, `Fill` and `Auto` (`widthPct 0.6f`).
Add `AspectRatio: float32 option` (the pitch is 0.8, cards keep a ratio). Text measures
against the width it is given when its parent has one, so a label in a fixed-width column
wraps without its own `width`.

Accept: layout tests for each; the text case asserts wrapping inside a 200 px column.

FootballEngine: proportional bars without drawing, the pitch keeps the original 400:500
shape at any window size, news and board get a readable column width.

### 1.3 Grid

Notes: "No grid layout, so table columns are fixed widths" (Transfers), the same in Squad,
Finances and the ledger.

Design: `Direction.Grid of GridTemplate` with column tracks `Px | Fr | Auto` and auto rows;
children fill cells in order, with `gridSpan n`. `DataGrid` stays for large virtualised
tables; grid is for layouts with a few dozen rows.

Accept: tracks `[Px 40; Fr 1; Auto; Px 80]` give the right widths; `Auto` takes the widest
cell; a resize keeps `Fr` proportional.

FootballEngine: the transfer list, squad table and ledger align columns without fixed
widths and survive a larger font scale (Settings offers 1.5x).

### 1.4 Stretch inside scroll

Note: "A stretched child inside a scroll column asks for unbounded height" (match view).
A child with `heightFill` inside a vertical scroll measures as unbounded. Rule: inside a
scroll axis, `Fill` resolves to the viewport size, not to infinity. Test plus a debug
warning when it happens.

## 2. Drawing

### 2.1 Paint order regression test

The quad and path ordering fix landed without its own test. Add a `RecordingCanvas`-level
test that a rect drawn after a path is above it, and a GPU smoke capture in the gate that
reads the top pixel. FootballEngine: shirts and number tags stay correct.

### 2.2 Gradients and patterns on paths, and clip to a path

Notes: "Path fill is solid colour only", "Player shirt is not in the kit", "The game kit has
a crest but no kit shirt".

Today Tactics clips each kit band to the shirt by Sutherland-Hodgman by hand.

Design: `FillStyle` becomes `Solid | Linear of LinearGradient | Radial of RadialGradient`
for every primitive, paths included; gradient stops already exist for rects. Add
`PushClipPath: Path -> unit` / `PopClip`, implemented with the stencil buffer in the WebGPU
renderer (the tessellator already produces the mesh). Hard stops give stripes, hoops and
sashes for free.

Accept: a captured frame of a shirt path with a sash gradient matches a reference image
within tolerance; clip nesting with rect clips is tested.

FootballEngine: one `Ui.shirt kit number size` in the game kit, used by Tactics, Squad,
the mod editor and the bench strip; crests with real patterns; the hand clipper is deleted.

### 2.3 Stroke widths and opacity

Notes: "Borders are one pixel wide", "Opacity has no typed prop".

`border` takes a width (`borderWidth 2f`), honoured by rect and rounded-rect quads.
`opacity v` becomes a typed prop that pushes a layer with that alpha for the subtree,
reusing `PushLayer`, and skips the layer at 1.0.

FootballEngine: selected cards get the 2 to 3 px accents the originals had; disabled rows
dim with their whole content.

### 2.4 Glyph fallback for flags and emoji

Note: "Emoji flags draw as empty boxes" (Setup). Design: a font fallback chain in the text
shaper, with a bundled colour emoji subset limited to flags, or a `Flag` image control fed
by ISO codes. Prefer the image control: smaller, predictable, no colour-font pipeline.

## 3. Controls

| Control | Notes behind it | Shape |
|---|---|---|
| `ProgressBar` / `Meter` | five pages drew bars by hand | `value`, `max`, colour ramp, optional segments and a target marker |
| `TextArea` | Settings import, mod editor squad paste | multi-line `TextInput`: wrap, Enter inserts a newline, own height, scroll |
| `NumberInput` | mod editor typed integers | min, max, step, wheel and arrows, invalid state |
| `Expander` | mod editor needed disclosure | header and body, open state held by the runtime (see 3.1) |
| `Choice<'T>` | ComboBox took strings and an index | `(label, value)` pairs, placeholder, ellipsis inside the closed box |
| `Chip` / `Badge` | upper-cased always, too wide, top-aligned | case left to the caller, content width, vertical centring |

### 3.1 UI state without the app model

Note: "a view keeps no UI state". Expanders, hover cards and tab strips forced state into
FootballEngine's model. Design: `Stateful.create key init (fun state set -> element)` keeps
a value per element key in the runtime's session store (the one `DataGrid` and
`ScrollContainer` already use), dropped when the key leaves the tree. Not a second Elmish:
only view-local state that no message needs to see.

### 3.2 One signature convention

Note: "Controls take different argument shapes". Rule: `Control.create (props: Prop list)
children-or-value`, theme read from context, never passed. Keys default to the element's
position path plus the control type, not the label, so nine "Active" toggles never collide.
This breaks callers: do it once, with a migration table in the changelog.

### 3.3 Icons as a package

Note: "No icon set", "Icon-only buttons draw no glyph". FootballEngine generated
`IconData.fs` from Material Design Icons path data. Move that generator into Fenix as
`Fenix.Icons` (Apache 2.0 paths, licence file included) with `Icon.draw kind size colour`,
and make icon-only buttons take an icon plus a required tooltip.

## 4. API hygiene

| Note | Change |
|---|---|
| `Ok`/`Error` shadowed by `Fenix.Core` | rename `OutputKind` cases to `OutputOk`/`OutputError`, or require qualified access |
| `Close` clashes with app messages | `PathCommand.Close` becomes `ClosePath`; mark `PathCommand` `RequireQualifiedAccess` |
| `ScrollContainer` needs `open Fenix.Controls` | re-export common controls from `Fenix.Dsl` or document the opens in one place |
| `for ... ->` breaks sibling children | document the list-expression rule in the DSL guide, with the working pattern |
| `View.withKey` missing | add it, or document `key` as the only way |

All of these break source compatibility and none change behaviour: land them together, so
FootballEngine pays one compile-error pass.

## 5. Drag and drop, second pass

Added during the port: `draggable`, `dragPreview`, `onDrop<'T>`. Missing:

- Drop-target feedback: an interaction state `DragOver` on the target under the pointer
  when it accepts the payload, styled like hover. FootballEngine: the slot lights up.
- `onDragStart` and `onDragEnd` (cancelled or dropped), so the source can dim itself.
- Escape cancels; auto-scroll when dragging near a scroll container's edge (long squad
  lists).
- Touch: long-press starts a drag where scrolling would otherwise win.
- Keyboard alternative: pick with Space, move focus, drop with Space, for accessibility.

Accept: runtime tests for each, using `Automation.Drag` against a headless window.

## 6. Automation and diagnostics

Notes: "Shots only capture the default state", "Verifying tabs the harness does not open",
the runner polling `PixelSize` after `Resize`, and `stats.json` with no adapter.

- `Resize` and `SetFullscreen` return a task that completes on the matching
  `MetricsChanged` frame.
- Element-addressed input: `ClickKey "settings.accent"`, `ScrollTo key`, `DragKey a b`,
  resolved through the semantic tree, so shots open tabs and states without coordinates.
- The presenter publishes the adapter description and optional GPU timestamp queries per
  scene pass; the FootballEngine viewer stats regain adapter and GPU milliseconds.
- Frame pacing report: present intervals with median and p95 from the presenter, since
  pacing, not frame rate, is what made the Avalonia viewer feel stuck.
- `--fenix-check` visual diffs over FootballEngine's shot set in CI, with a tolerance, so a
  layout regression fails a build instead of waiting for a human to notice.

## 7. Scene integration

- Scene input: pointer and wheel events that no UI element handled go to the scene
  (`ISceneInput`). FootballEngine: orbit and zoom the match camera, click a player to
  select him.
- Scene viewports: a `sceneView key` element that renders a scene into its own rect, so
  a page can show a 3D preview (a kit, a set piece) inside a card. Today the scene is the
  whole window's background.
- Several scenes per window, created lazily by key, with `WantsNextFrame` per scene.

## 8. Packaging and build

- Publish `0.1.0-alpha.N` to NuGet from a tagged workflow (see `docs/packages.md`), and
  move FootballEngine from the submodule to package references. Saves compiling Fenix on
  every build, which caused the out-of-memory crash during the port.
- Ship SDL3 natives in `Fenix.Platform.Sdl` under `runtimes/<rid>/native/`, so a
  self-contained FootballEngine release runs on a clean machine (agreed for after the port).
- A lighter consumer build: no analyzers or test-only references in package builds.

## Order of work

1. Section 4 (API hygiene) and 2.1 (paint test): small, unblock everything else.
2. Section 1 (layout): fixes the only visible defect left from the port.
3. Section 2.2 and 2.3, then the `Ui.shirt` kit component in FootballEngine.
4. Section 3 controls, starting with `ProgressBar`, `TextArea`, `Choice`.
5. Section 6, which makes every later change cheaper to verify.
6. Section 5, 7, 8.

Each step ends with FootballEngine moved to the new pin, its workarounds deleted, its
client tests green and its shots reviewed in both languages.

## Not in this plan

Accessibility beyond the keyboard drag path, IME for non-Latin input, and right-to-left
text. They matter for a release, but nothing in the port depended on them yet; they get
their own plan.
