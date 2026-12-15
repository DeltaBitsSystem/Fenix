# Dogfooding: FootballEngine on Fenix

FootballEngine (an offline football management game in F#) replaces its Avalonia/FuncUI desktop client
with Fenix, consuming it as a git submodule at `external/Fenix`. The client has about 60k lines: app
state, persistence, a WebGPU 3D match viewer, and 19 pages ported from FuncUI. Most of the port is done
by AI coding sessions (one coordinator, several page sessions in parallel), so this log records what an
agent ran into while building a real, large application on Fenix.

Each entry: what happened, why it matters, what changed. Friction that is not fixed yet stays in **Open**.

## Log

### 3D scene composed behind the UI looked dark
The viewer renders a tone-mapped HDR image into an sRGB scene texture. The UI shader decoded every
sampled colour from sRGB to linear, so the scene was decoded twice and looked dark and washed out.
Changed: `ISceneRenderer.TargetFormat` declares the scene format and the UI skips the decode for sRGB
scene textures.

### An animated scene had no frame loop of its own
Samples kept a manual `FrameRequested` subscription to keep animating. Changed: `ISceneRenderer.WantsNextFrame`
lets an animated scene drive the presenter at the display rate and an idle one cost nothing. The user
reported the match viewer felt much smoother on Fenix than on Avalonia, where it stuttered even at 200 fps.

### A host repository's build files leaked into Fenix projects
As a submodule, Fenix projects picked up the host's `Directory.Build.targets` (a second `FSharp.Core`
reference, NU1504 as error). Changed: Fenix ships its own `Directory.Build.targets`, which stops
MSBuild's upward search.

### Screenshots and recordings needed to drive a real window
Snapshots render the UI only, but the game's review workflow captures every page and records match clips
with the 3D scene. Changed: `App.withAutomation` runs a script against the window (dispatch, wait for a
model, await the next frame, capture its pixels), and the presenter exposes `CaptureNextFrame` and
`Presented`.

### Elmish commands were a drop-in swap
The app logic used Elmish 5 `Cmd` helpers. Fenix's `Cmd` has the same shape and the same `OfTask`/`OfAsync`
helpers, so replacing `open Elmish` with `open Fenix.Elmish` was mechanical.

### No icon set
Fenix has `Icon.ofSvg` but no icon pack, and the app used about 100 Material Design Icons. Workaround:
a generated `IconKind` union plus the MDI path data (Apache 2.0) in the app.

### Wheel scrolling moved one pixel per notch
A wheel notch arrived as a delta of one. Changed (by an earlier session): `ScrollContainer.wheelPixels`
scales notches to a page step, and the scrollbar can be dragged and clicked.

### Parallel agent builds ran the machine out of memory
Nine sessions each building Fenix plus the game (F# compiler, MSBuild nodes that stay alive) exhausted
15 GB and the desktop crashed. Workaround: two sessions at a time, `-nodeReuse:false -m:1`,
`DOTNET_CLI_USE_MSBUILD_SERVER=0`, `dotnet build-server shutdown` at the end.

## Open

- An icon pack, or a documented way to generate one from an SVG set.
- Build cost for consumers: a prebuilt package or a lighter build path would help agents that build often.

## Page sessions

Entries appended by the page port sessions follow, one per finding.

### TextInput is single-line only (Settings)
The Settings import box holds pasted JSON, which is multi-line. Fenix's TextInput has no multi-line mode, so line breaks are lost on paste. Workaround: a single-line box, with the limit noted in the port report. Fenix should offer a multi-line TextInput (wrap, Enter inserts a newline, its own height).

### Result cases are shadowed by Fenix.Core names (Settings)
Matching `Ok`/`Error` on a `Result` in a page failed to compile: the names resolved to Fenix.Core's `OutputKind` cases. Workaround: qualify as `Result.Ok` and `Result.Error`. Fenix should avoid exporting bare `Ok`/`Error` names from `Fenix.Core`, or document the shadowing.

### Controls take different argument shapes (Settings)
`Slider`, `ComboBox` and `TextInput` take a theme first, but `Toggle.create` does not, and `Checkbox` takes a label before its props. `ComboBox` takes a string list and an index, so every enum needed a label-and-value table plus an index lookup. Fenix should give one consistent signature, and a generic choice control that takes `(label, value)` pairs.

### Toggle and Checkbox keys come from the label (Settings)
Without an explicit `key`, both derive their key from the label text, and 9 mods all labelled "Active" collided. Workaround: pass `key ("settings." + id)` on every control. Fenix should document that the default key is label-derived, or key on identity by default.

### ComboBox does not clip long labels (Settings)
A label wider than the box ("Key moments (recommended)" in a 200px box) painted over the arrow. Workaround: widen the box to 240px. Fenix should clip or ellipsize selected text inside the closed box.

### Opacity has no typed prop (Settings)
`opacity` is stored as a string-keyed `Extra` entry, which does nothing to layout or hit testing. Disabled rows dim correctly only because the control is also `enabled false`. Fenix should offer a real `opacity` on elements that applies to the whole subtree.

### Ui kit tooltip shows the enum name (Settings)
`Ui.iconOnlyButton` sets `tooltip (string kind)`, so hovering a reset button shows "Refresh" in every language. Workaround: my own `IconButton` with a localised tooltip. The game kit should take a tooltip argument.

### Worked well (Settings)
`Palette.sync` plus `UpdateGlobal` made the accent change show live across the whole page with no extra wiring. Screenshot runs were quick (about 30s each). The Slider, Toggle and ComboBox controls, once keyed, behaved as the original did.

### Icon-only buttons draw no glyph (transfers)
`Ui.iconOnlyButton` (Views/Ui/Components.fs) builds `IconButton.create (Some glyph) ""`, and in the shots the icon never appeared: the pager arrows and the watch stars were blank. The Transfers page builds its own icon button from `hstack` + `UiIcons.draw` + `onClick`, which renders. Fenix should offer an icon-only button with a real glyph and a click handler, or fix `IconButton` for an empty label.

### `Ui.dangerButton` leaves its props unapplied (transfers)
`dangerButton` calls `button "danger" ... ControlState.Default onClick` with no props argument, so it returns `Prop list -> Element`, and a list literal fails to compile with a confusing "Element has type Prop list -> Element". Workaround: pass `[]` explicitly. Fenix or the kit should make the props argument consistent with `primaryButton` and `ghostButton`.

### No grid layout, so table columns are fixed widths (transfers)
A player table needs aligned columns (name, position, CA, value, watch). Each row and the header repeat the same widths and gap by hand, and a change to one column means changing both. A `Grid` or a column-template prop (`columns [Fill; Fixed 54f; ...]`) shared between header and rows would remove the duplication.

### Row click versus nested button click is unverified (transfers)
The market row takes `onClick` to select the player and the star inside it takes its own `onClick`. Nothing in the screenshots shows whether a star click also selects the row. Fenix should document whether clicks bubble to the parent and offer a way to stop propagation.

### Shots only capture the default state (transfers)
`--shots-pages transfers` captures the market tab with the first player selected. The other tabs (watchlist, incoming, outgoing, history) and the negotiation stages can only be seen by driving the app, so they were not checked visually. A shots option for a page tab or a scripted dispatch would let a page session check every state.

### Localization keys in the middle of the union (transfers)
Adding page keys is manual: one union block and one entries block, which the merge must keep at the end. The first insert landed mid-union and had to be moved. Fine as it is, but a per-page key file would avoid merge conflicts between parallel sessions.

### Fresh worktrees miss gitignored assets (transfers)
A new worktree at the snapshot has no `FootballEngine.Client/Assets/MatchViewer/crowd.bin` (gitignored, generated), and the Release build fails with MSB3030. Copying every gitignored file under `FootballEngine.Client/Assets` from the main checkout fixed it. The shared setup in PAGES_PORT.md should include that copy.

### What worked well (transfers)
The shots workflow is quick and reliable once the build exists: one command per language gave a PNG to judge layout against the original. The `Ui.card`, `Ui.emptyState`, `Ui.banner`, `Ui.chip` and `Ui.stat` helpers covered almost every section without any new components.

### `--shots-scroll` is parsed but never applied, and `--shots-size` is clamped (home)
`Shots.fs` reads `--shots-scroll` into `ScrollY`, but nothing reads `ScrollY`, so a scrolled capture is identical to the top one. `--shots-size 1600x2300` also comes back as 1600x1000, which looks like the display height clamp. The workaround was a throwaway edit that rendered the lower sections first, captured them, and was reverted. Fenix should apply the scroll offset to the page's `ScrollContainer` (or expose a render-all mode) so a long page can be reviewed in one capture.

### A view cannot write to the clipboard (home)
The original notification row had a copy button. Fenix's `Clipboard` is a `Cmd`, and a view only gets `dispatch`, so the button could not be ported without a message and an update case in AppState, which this page does not own. It was left out and listed under Limits. Fenix could offer a view-side command, or an `onClick` that returns a `Cmd` without a round trip through `dispatch`.

### `ScrollContainer` needs `open Fenix.Controls` (home)
Without that open, `ScrollContainer.create` resolves to the `ElementKind` union and the error reads "The type 'ElementKind' does not define ... 'create'". The error does not name the missing namespace. Fenix's docs should show the open next to every control, or the DSL could re-export the controls it uses most.

### The palette has no info colour (home)
The original used `Theme.Info` for the market-moves chip. `Palette` has no matching role, so the port uses `accentAlt`. Fenix's theme could expose a fifth semantic colour for info states.

### Ported literals became localization keys (home)
The original page had literal English and Spanish strings in several places: "Played {n}", "{pts} pts · GD", "W/D/L" counts, the "GD" header, and the coach card labels. Each one now has a key in `Localization.fs`. This is not a Fenix issue, but a later page port will hit the same thing, so the page brief should say to look for them.

### What worked well (home)
`Ui.secondaryButtonWithState` with `Ui.ControlState.Disabled` gave the disabled-with-reason behaviour of the original with no new code. `hstack` with `wrap Wrap` and `flex` children reflowed the four stat cards and the chip rows without a separate compact layout. `Ui.panelCard`, `Ui.chip`, `Ui.crest` and `Ui.displayColor` covered the hero, the pulse and the scoreboard headings.

### A sibling takes the space its neighbours leave: chrome needs `shrink 0f` (training)
A column of a fixed strip, a bulk-action row and a `ScrollContainer` with `grow 1f` shares its height. Without `shrink 0f` on the strip and the action row, the list takes the room and both are squeezed: the chips and buttons were clipped under the list header, and nothing in the docs says the default is shrink. The workaround was `shrink 0f` on the fixed parts. Fenix should either default fixed-size children to not shrink, or say so in the layout docs with this exact case.

### No progress bar, and no fraction-of-parent width (training)
The original draws condition, sharpness and potential bars with `ProgressBar`. Fenix has no equivalent in `Fenix.Controls`, so I drew them as a fixed-width track with a child `hstack` whose width is `barWidth * value / 100`. That only works when the bar has a known width, so the detail panel's bars use a constant 340 px. A `ProgressBar` control (value, min, max, colour, height) or a `widthFraction` prop would let bars fill their parent at any width.

### `View.withKey` does not exist in the Fenix DSL (training)
The Avalonia page keyed its root on the selected player and the emphasis so that the view was rebuilt when either changed. The Fenix equivalent is not documented. I dropped the key. I did not test whether a selection or emphasis change rebuilds the view correctly, because the screenshot harness shows only the default state. Worth confirming and documenting, since a view that keeps stale per-row state would be hard to spot.

### `Ui.badge` and `Ui.chip` always upper-case (training)
The original plan chips show "Desarrollo · defensa" in mixed case, and the kit draws them as "DESARROLLAR · DEFENSA". Localized text reads louder in capitals, and some languages suffer more. A `textTransform` (or a `uppercase: bool`) argument would let a page keep the original casing.

### `git show HEAD:` in the guide points at the wrong commit in a detached worktree (training)
The guide says "HEAD means the master commit", but after the setup step `HEAD` is the snapshot commit, so `git show HEAD:<file>` returns the draft and not the Avalonia original. I only noticed because the draft's 163 lines did not match the 1003 in the brief. The guide should say `master:` explicitly.

### What worked well (training)
Once the page was split into private helpers (`emphasisChip`, `playerRow`, `planCard`, `groupChip`, `batteryRow`, `previewStat`, `detailPanel`), each one mapped to one block of the original and the build was clean after one round of compile fixes. `Ui.banner`, `Ui.emptyState`, `Ui.loadingState`, `Ui.secondaryButton` and `Ui.eyebrowColor` covered the rehab banner, the empty detail, loading and the bulk buttons. Every string had a key already in `Localization` (no new keys were needed), so the page is fully localized in both languages.

### Pitch nodes need hit testing by hand, and pointer points are absolute (tactics)
The pitch has eleven clickable player nodes, but the DSL has no absolute positioning, so each node cannot be a child element. The port draws the whole pitch in one `Drawing` and matches a press to the nearest node inside `onPointerDown`. That handler receives absolute window coordinates (the Slider converts the same way), so the draw callback has to store `context.Bounds` in a ref and subtract it. Fenix should either document that `Drawing` pointer points are absolute or offer hit regions that map a rectangle or circle to a callback.

### No drag and drop, so the port is click to pick, click to place (tactics)
Fenix has no drag source or drop target. The original's drag became two clicks that reuse the existing `TacticsState.DraggedPlayer`: a click on a bench or starter row picks the player up, and a click on a pitch node or a slot in the picker places him. A slot already chosen takes the player at once. Fenix could offer `onDragStart` and `onDrop` props on elements, which would cover the squad page as well.

### Familiarity bar drawn by hand; no ProgressBar control (tactics)
The original used `ProgressBar`. The port uses a fixed-width `hstack` whose inner width is a fraction of 160 px. A `Fenix.Controls` progress bar with a value and colour would remove that workaround.

### Chip rows wrapped by hand (tactics)
Formation, philosophy, marking and movement chips are laid out as rows of two with `List.chunkBySize`. The home session's note on `wrap Wrap` would have done this with one prop, and I found it only after the first build. A short section in the DSL docs that lists the layout props together would have saved the search.

### What worked well (tactics)
`Ui.stars`, `Ui.positionBadge`, `Ui.countBadge` and `Ui.secondaryButtonWithState` with `Ui.ControlState.Disabled ""` covered the star ratings, the position badges, the substitute count and the disabled Undo button without new code. `Drawing` with `DrawRoundedRect`, `DrawPath`, `DrawText` and `MeasureText` drew the pitch, the shirts and the name pills. One F# trap: a record literal `{ X = ...; Y = ... }` infers the last record in scope with those labels (here `LineupSlot`), so the port annotates `: Point` on every literal.

### Client build needs crowd.bin in fresh worktrees (tactics)
The first build of a fresh worktree failed with MSB3030 on `Assets/MatchViewer/crowd.bin`, a gitignored file that exists only in the main checkout. Copying it from there fixed it. This is the same gap as the transfers entry above, and the error names only the file, not where it comes from. Fenix's worktree setup could copy or generate it.

### Real drag and drop and a flex-spacer layout for pitch nodes (tactics)
`draggable`, `dragPreview` and `onDrop<PlayerId>` worked as written: a bench or starter row drags a shirt preview onto a pitch node. The pitch nodes cannot be placed by coordinates, so each node sits in a column of `hstack [ grow y ] []` and `hstack [ grow x ] []` spacers, where `grow` shares the free space in proportion. That places the nodes by fraction and stays responsive. Fenix should say so in the DSL docs, because `grow` with an empty element is not an obvious way to position. The node is about `y * (H - h)` from the top, not `y * H - h / 2`, so the centre is a few pixels off the original.

### Shirts need `shrink 0f` or the drawing squashes (tactics)
A `Drawing` sized with `width` and `height` in a `vstack` was shrunk by the default `shrink 1`, and the name label landed on top of the shirt. `shrink 0f` on the drawing and a fixed `height` on the node fixed it. Fenix could default leaf drawings to `shrink 0`, or document it next to `Drawing.create`.

### Path fill is solid colour only (tactics)
`DrawPath` takes one `FillStyle` (a colour), but the original shirts used gradients for stripes, hoops, sash, band and halves. The port draws those as bands clipped to the torso rectangle, so the sleeves stay solid. A gradient fill for paths would match the original.

### `Close` clashes with a match message case (tactics)
In a file that opens the match message types, `PathCommand.Close` resolves to `LiveMsg.Close`, and the compiler reports a list of mixed types. Qualifying it as `PathCommand.Close` fixed it. Fenix could avoid a bare `Close` union case, or the docs could say to qualify it.

### Squad numbers on the shirts do not show (tactics, open)
In the screenshots only one shirt shows its number, the 8 in the midfield. The white tag, the dark text and the keeper's yellow shirt show no number either. The first version drew the numbers in one pitch-wide drawing and they showed. The shirts now draw in their own small drawings, which is the only change that could matter. The cause is not confirmed. A text inside a per-element `Drawing` may be clipped or measured wrongly. This is the first thing to check next time.

### Implicit yields break when a list mixes `for ... ->` with plain elements (Inbox, Squad, Scouting)
Inside one list literal, a `for x in xs -> element` next to plain elements makes the plain ones count as discarded statements: the compiler reports FS3221 ("returns a value of type 'Element' but is implicitly discarded") at each plain element, not at the loop. The fix was to compute the loop as a separate value and join it with `@`, or to put the loop in its own list. Fenix should say which element is discarded, or its docs should show this shape. Workaround used: sub-lists computed outside the literal.

### `%` in `$"..."` strings needs `%%` (Scouting, Squad)
Fenix pages compile `$"..{x}%"` with error FS3376 "Missing format specifier". The string must be `%%`. Not a Fenix bug, but a trap every page port meets. A helper such as `Ui.percent` would remove the trap.

### Text does not shrink to its parent without a width (Inbox)
A `label` or `Ui.body` with `textMaxLines 1` drew past the edge of its card when the parent had no fixed width. Adding `widthFill` to the label was not enough on the first try: the parent column needed a width (`width 292f`) before the ellipsis appeared. Fenix should clip or ellipsize text to its layout box by default, or document that a text in a flex child needs an explicit width.

### No progress bar or proportional bar (Squad, Scouting)
The Avalonia pages used `ProgressBar` for condition, stats and report confidence. Fenix has no bar control, so I drew one with two `hstack`s weighted by `flex`. It works, but every page will need the same thing. A `Ui.meter fraction color` in the kit would save each page the same code.

### Borders are one pixel wide (Squad)
`borderBottom (stroke colour)` only takes a 1px stroke (`Palette.stroke` fixes the width). The Avalonia detail header used a 2px accent rule under the player, which I could only draw at 1px. Fenix should accept a width on `stroke` or on the side borders.

### Tooltips on kit buttons (Inbox)
`Ui.primaryButton` has no tooltip argument, so the "mark reviewed" hint is attached to a wrapping `hstack` with `tooltip`. Works. Fenix or the kit could take a tooltip on the button itself.

### Player shirt is not in the kit (Squad)
The Avalonia player detail drew a club shirt (`UI.shirt`). Fenix has only the crest (`Ui.crest`), so the detail shows the crest. A shirt drawing belongs in the kit, next to the crest.

### Worked well
`Ui.card`, `Ui.pageHeader`, `Ui.emptyState` and `TextInput.create (Palette.uiTheme ())` made the three pages short to write. Screenshots of both languages took under a minute each, and the layout checked out on the first render, except for the text clipping noted above.

### No disclosure or expander, and a view keeps no UI state (modeditor)
The original collapses "Opciones avanzadas" and "Pegar un plantel desde una planilla" behind an Expander. Fenix has no expander or disclosure control, and a view cannot toggle its own open flag: `StateCell` is bound to controls with keys, and any change needs a message the page does not own. Workaround: both sections are always open, which is a visible change from the original. Fenix should offer a disclosure control whose open state lives inside the element (keyed like `ScrollContainer`), so a page can keep it without a message.

### TextInput is single-line, so a squad paste loses its lines (modeditor)
The original pastes a whole squad, one player per line. `ImportSquad` splits the stored text on newlines only (`UpdateModEditor.parseSquad`), and a single-line TextInput cannot hold a newline, so a paste imports one player. The description and the name pools also lose their line breaks. Workaround: commas separate names and dependencies (the parsers already accept commas), and the squad box takes one player. Fenix needs a multi-line TextInput (wrap, Enter inserts a newline, its own height). Fenix's `onPaste` is not enough, because the paste text still reaches a single-line control.

### ComboBox has no placeholder, and a chosen label is not reset (modeditor)
The import control shows "+ Bring in an installed country" as an action, not a value. Workaround: the placeholder is item 0 and a pick of any other item imports. After a pick the box keeps showing the picked label, because the box keeps its own display index while the page passes index 0 again. The label also runs under the arrow ("+ Bring in an installed country" clips), as the Settings note already says. Fenix should offer a `placeholder` on ComboBox, reset the display to the passed index, and clip the selected text.

### No number input, so integers are typed into a TextInput (modeditor)
The original used NumericUpDown with a spinner (and a compact form without one). Fenix has neither. Workaround: a TextInput that applies the value only when it parses and lies in range, so a half-typed number does not overwrite the field. Clamping on each keystroke would jump the caret. Fenix should offer a numeric input with min, max, step and an optional spinner.

### The game kit has a crest but no kit shirt (modeditor)
The original draws each club's shirt (pattern included) in the kit editor, the club card and the pattern picker. `Ui.crest` is a badge shape, so the port shows crests there and labels the pattern picker with them. The pattern is visible, but the shirt silhouette is not. Fenix or the kit should offer a shirt drawing with a pattern argument (it is also used by the club list in the original).

### `Ui.chip` is too wide for a short label in a narrow box (modeditor)
The squad line badges ("MED", "DEL") sit in a 40 px cell. `Ui.chip` pads 11 px on each side and the label clipped to "..." in the first shot. Workaround: a plain box with a centred label. Fenix or the kit should give `chip` a padding argument, or let a label shrink before it clips.

### Hex colour field clipped by its swatch row (modeditor)
Twelve 22 px swatches plus a 110 px hex field do not fit a half-width column, and the hex text was cut. Workaround: the row wraps (`wrap Wrap.Wrap` on the hstack). Good to know that `wrap` works on an hstack with `widthFill`.

### Verifying tabs the harness does not open (modeditor)
`--shots-pages modeditor` captures only the library, because the harness cannot load a document. The tabs were checked with a temporary demo document in the view, built and captured in both languages, and then reverted. A `--shots-state` option, or a way to set the page state from the command line, would let each tab be captured without touching page code.

### What worked well (modeditor)
`ScrollContainer` inside `vstack [heightFill; flex 1f]` gave every tab its own scroll with no extra wiring. `Ui.banner`, `Ui.emptyState`, `Ui.primaryButtonWithState` and `Ui.secondaryButtonWithState` (with `Ui.ControlState.Disabled ""`) covered the publish gating and the error banners. `tooltip` on an hstack gave the icon-only buttons their tooltips. A `flexCell`/`fixedCell` pair stood in for the original's column spec strings and kept the player table and league table aligned with one helper.

### Paths drawn after quads in one batch render underneath them (tactics)
Fenix's WebGPU renderer (`UiRenderer.fs`, `flushBatches`) draws every quad of a batch before the paths of that batch, whatever the call order. A shirt built with `DrawPath` covered the kit bands and number tag drawn after it. Workaround: draw the shirt from `DrawRoundedRect` boxes only. Fenix should either keep call order across quads and paths, or document that paths always sit below quads in one batch.

### Grow spacers around a fixed-height node leave it outside the parent (tactics)
A column of `hstack [grow y]`, a fixed 118 px node, and `hstack [grow (1-y)]` places the node lower than `y` of the free space. The bottom node (y = 0.9) overflows the pitch. The layout seems to share the full height between the spacers and ignore the fixed child. Workaround not found yet. Fenix should document how grow shares space with fixed siblings, or offer an anchor/offset prop for overlays.

### Emoji flags draw as empty boxes (setup)
Country flags come from the data as emoji (regional indicator pairs such as the Argentine flag). The default Fenix font has no emoji or flag glyphs, so every flag draws as a box. "✕" falls back to a box too, while "✓" and "→" draw. The Avalonia page used the system emoji font, so this is a visible regression. Workaround: none yet; the port shows the flag as text and the Remove label drops the glyph. Fenix should add a colour-emoji fallback to the text shaper, or an image path for flags.

### No native progress bar (board)
The Board gauges need a bar filled to a value out of 100. Fenix has no ProgressBar, so the port draws it with `Drawing.create` and two `DrawRoundedRect` calls, using the bounds for the fill width. It works and is short, but a `progressBar value max` control would save every page that shows a percentage.

### `for ... ->` is an explicit yield and breaks sibling children (finances)
Inside an element list, `for posting in postings -> hstack ...` next to an ordinary child gave FS3221: the element was implicitly discarded. The arrow form counts as an explicit `yield`, which turns off the implicit yields of the other children. Workaround: `for posting in postings do` with the element as the body. The DSL docs should say which list forms are safe to mix, or the DSL could accept both.

### A chip in a centred row sits at the top (board)
`Ui.chip` sets `alignSelf Start`, so a chip beside a large number sits above the number's centre. Workaround: wrap it in an `hstack [ alignSelf Align.Center ]`. Components that set an alignment for their own default should accept an override prop, or the default should be the parent's.

### A full-width scroll page is wider than the original's column (news, board, calendar)
The Avalonia pages capped their content at 1100 px and centred it. `Ui.scrollPage` has no width cap, so on a 1600 px window the news cards and calendar rows run edge to edge. Fenix's `ScrollContainer` could take a content max width, or the kit should expose one.

### What worked well (news, board, calendar, finances, jobs)
`ComboBox.create` with an index mapping and `Toggle.create` covered the team, competition and obligations controls in a few lines, and `Drawing.create` drew the crests and the gauge bars from the same kit the rest of the app uses. The `--shots` pages and `--shots-days` made the world pages show real stories without extra code.

### A stretched child inside a scroll column asks for unbounded height (match view)
`heightFill` on a child of a row that sits inside `Ui.scrollPage` has no finite height to fill. The match report's three digest cards put a 3 px accent bar with `heightFill` in a row, and the scroll content grew to many screens tall: the causes panel landed far below the visible area and the scrollbar thumb shrank to a sliver. The fix was `align Align.Stretch` on the row and no height on the bar. Fenix should say in the `heightFill` docs that it needs a bounded parent, or the scroll container should measure children with a finite height and report the overflow.

### Screenshots of match routes need a fixture id and a runner change (match view)
`Shots/ShotsRunner.fs` skips every `Route.Match` page ("driven by the match runtime") and `Shots.parsePage` hardcodes `MatchId 1`, which is not a fixture in the demo career, so the pre-match page shows "no scheduled fixture". To capture the three pages I temporarily patched the runner to skip nothing and to use `GameState.getUserNextFixture` for the id, then reverted it. Shots should take the fixture from the demo state, and the post-match result is only prepared when the post-match page is the sole requested page, so it cannot be captured together with the others.

### Live chrome drawn over a 3D viewer needs no canvas, but the chance curve needs the raw canvas (match view)
The live HUD sits over the scene with the pitch area transparent: the side panel, dock and toast are ordinary elements. The cumulative xG chart had no element for it, so it uses `Drawing.create` with `canvas.DrawLine`, `DrawPath (Path.Circle ...)` and `DrawText`. It works, but every chart on every page will repeat that pattern. A small `Chart.line`/`Chart.points` kit in Fenix would save each game the same 40 lines of coordinate mapping.

### Name clashes between match phases and live statuses (match view)
`MatchPhase.Live` (routing) and `LiveMatchStatus.Live _` (live match) share a case name, so opening both modules silently picks the wrong one and the compiler reports an incomplete match. Qualifying the status name fixed it. This is a game naming issue more than a Fenix one, but a Fenix `Wrap` union case also reads oddly next to the `wrap` prop (`wrap Wrap.Wrap`).

### What worked well (match view)
`ComboBox.create` with an index mapping covered the highlight and camera selectors, `ScrollContainer.create` with `Palette.uiTheme ()` gave the side panel its scrolling, and `Drawing.create` with `DrawRect`/`DrawLine` covered the stat bars and the xG chart. The `tooltip` and `enabled` props made the disabled-but-visible states one line each.

### Match view: evidence inspector and replay bar (2026-12-14)

- `NumberInput.create` formats a float32 maximum: `Int32.MaxValue` prints as `2.1474836E+09`. Use `NumberInput.createWith` with the value as a string so large integers keep their digits.
- `Result` cases `Ok` and `Error` are shadowed by Fenix's `OutputKind` once the Fenix namespaces are open. Qualify them as `Result.Ok` and `Result.Error` in view code, or the build fails with misleading "not a function" errors.
- `Drawing.create` with `onPointerDown` gets a point local to the element (Slider uses the same pattern). The drawing's width is known only at draw time, so store it in a `ref` cell inside the draw callback and read it in the handler.
- Fenix has no `Expander`. The evidence records render as cards with the full cause chain always visible; this is a visible difference from the Avalonia inspector that the page does not hide.
- `Border` takes one stroke for all sides, so a left-only divider from the Avalonia panel cannot be expressed; the inspector uses a full border.
- The shots tool cannot reach a recorded replay for a demo career (no recorded executions), so replay controls need a playthrough or a fixture with a stored execution to screenshot.

### Quads and paths lost paint order (coordinator, Tactics)
The WebGPU renderer queued quads and paths of a layer in two lists and drew all quads, then all paths. A shirt path drawn before its number tag covered the tag, so the Tactics session drew shirts as rectangles. Fixed in `UiRenderer.fs`: the batch flushes whenever the item kind switches, so paint order is kept. Needs a regression test that paints rect, path, rect and checks the top pixel.

### Grow spacers in an overlay lay out taller than the overlay (coordinator, Tactics)
Placing a node at a fraction of an overlay with `vstack [ heightFill ] [ spacer grow y; node; spacer grow (1-y) ]` put the node as if the layer were about a third taller than the visible overlay: a node at 0.9 fell off the bottom. The pitch uses measured fractions as a workaround. Fenix should either fix this or offer absolute placement in an overlay (`left`/`top` as a fraction or pixels), which is what a pitch, a chart or a map needs.

### Drag and drop added (coordinator, Tactics)
Fenix had no drag and drop, so the team sheet could not move players. Added `draggable payload`, `dragPreview element` and `onDrop<'T>` with a 4 px start threshold, the preview painted at the pointer, and a runtime test. Missing: hover feedback on the target while dragging, and touch drags.

### Automation grew input, resize and density (coordinator, tools)
The screenshot runner and the stadium probe needed what a user does to a window: scroll a page, drag, resize, go fullscreen, and capture at twice the density for README stills. Added `Automation.Input/Scroll/Click/Drag` (injected into the same input stream as the platform's), `Automation.Resize/SetFullscreen/LogicalSize` backed by `IWindow.Resize/SetFullscreen`, and `FENIX_SCALE` to fix the pixel density whatever the display reports. Still missing: a completion signal for `Resize` (the runner polls the size), and the presenter does not publish the GPU adapter, so the viewer's stats show no adapter or GPU timings.
