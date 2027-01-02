# Custom controls

Fenix controls are plain functions that return an `Element`. Anything the
built-in controls do, your own code can do with the same tools.

![Gallery](../screenshots/sample-gallery.png)

Run the catalog with `dotnet run --project samples/Sample.Gallery`; its scenes
render with `--fenix-snapshots DIR` (see [devtools.md](devtools.md)).

## Theme-aware props

Views do not need the theme. Props that depend on it are resolved when the
window (or a snapshot) injects the theme, so they follow live theme switches.

```fsharp
text "Title" [ typography _.Heading ]          // a typography role
text "hint" [ textColor _.Muted; italic ]      // a text color role + a flag
text "let x = 1" [ mono; fontSize 13f ]        // the theme mono family
text "Error" [ foreground (Color.rgb 220uy 60uy 60uy); bold ]

vstack [ themed (fun t -> [ background { Color = t.SurfaceRaised }
                            border { Width = 1f; Color = t.Border.Default }
                            cornerRadius 12f ]) ] [ ... ]
```

Text props are partial: each one changes one field of the current style,
starting from the theme's primary text (or an explicit `textStyle`). They
apply in order, so `[ typography _.Caption; bold ]` is a bold caption.

## Drawing your own element

`Drawing.create props draw` makes a leaf painted by `draw`. The
`DrawContext` gives the canvas, the bounds, the injected theme, the element
and its interaction state (`IsHovered`, `IsPressed`, `IsFocused`, `IsEnabled`).

```fsharp
let dot color =
    Drawing.create [ width 12f; height 12f ] (fun ctx ->
        ctx.Canvas.DrawRoundedRect(ctx.Bounds, 6f, Some { Color = color }, None))
```

`Drawing.withPainter` installs a painter on any element (keep its `OnClick`,
`Key`, semantics). `Drawing.withMeasure` gives it a natural size for the
dimensions you did not set, measured with the real theme and fonts. `Toggle`
uses both: it measures track + label and paints itself.

Remember the basics every control needs:

- `Key` so hover/press state survives re-renders.
- `Accessibility.focusable enabled` for keyboard focus.
- `Semantics.withDefaults` with a role and name, so inspection,
  `--fenix-inspect` and screen readers understand it.

## Icons

`Icons` is a base set of line icons on a 24-unit grid (`Icons.all` lists
them). `Icon.view glyph props` draws one; size it with `width`/`height` and
color it with `foreground` or `textColor`. Icons are vector paths, sharp at
any scale.

Make your own from SVG path data (all commands, arcs included):

```fsharp
let bolt = Icon.ofSvg "bolt" [ "M13 2L4 14h7l-1 8 9-12h-7Z" ]
```

`Button.create ButtonVariant.Ghost (Some Icons.copy) "Copy" []` makes a button
with an icon and a label (either can be omitted). The variant (`Primary`,
`Secondary`, `Ghost`, `Danger`) picks colours from `theme.Buttons`;
`Button.primary label props` and friends are the short forms, and
`Button.toggle active label props` is one option of a filter row. Text props on
the button (`fontSize`, `bold`) apply to both; `disabledBecause reason`
disables it and explains why in the tooltip.

Invalid data fails when the icon is defined, not when it is painted.
`SvgPath.parse` gives you the `Path` directly for custom drawings.

## Testing a control

`Fenix.Render.Testing.RecordingCanvas` records drawing calls without a GPU and
measures text deterministically (`0.6 * size` per character):

```fsharp
let canvas = RecordingCanvas()
let measure t s = RecordingCanvas.MeasureText(t, s)
let element = ElementTree.injectTheme theme myControl
let layout = ToLayout.toLayoutNode measure element |> LayoutCompute.compute size
Paint.paint measure canvas element layout
canvas.Texts, canvas.RoundedRects, canvas.Paths
```

Inject the theme first: that is where theme-aware props are applied. For
pixel-level checks, add a scene and use `--fenix-check`.

## Control signatures: props first, theme from context

New controls take their props and never a theme:

```fsharp
Control.create value props onChanged   // theme read from the injected tree
```

The controls that follow this convention today are the whole newer set:
`ProgressBar`, `Meter`, `TextArea`, `NumberInput`/`createInt`/`createFromText`,
`Expander` (and `Expander.keyed`), `Choice<'T>`, `Chip`, `Badge`, `Flag`,
`LevelMeter` and `Toggle`.

The older controls (`TextInput.create`, `Slider.create`, `TabControl.create`,
`TreeView.create`, `ListView.create`, `RadioButton.create`, `Dialog.create`,
`SearchPanel.create`, `DocumentTabs.create`, `CodeEditor.create`) follow it
too: they take no theme argument, theme-dependent props go through
`Props.themed`, and render callbacks read `element.Theme`. The old
`PropertyInputs.NumberInput.createWith` (theme, text, placeholder, min, max)
is gone: use `NumberInput.createFromText` instead, which also adds the step
and shows invalid state.

Keys follow the same rule: a new control never derives its key from a label
or a fixed string. When you do not pass `key`, identity follows the element's
position in the tree (the runtime assigns `node.<path>` to stateful or
focusable elements), so nine toggles labelled "Active" never collide. Pass
`key` explicitly when a control must keep its state across reorders. A few
legacy controls still default to label/fixed keys (`Checkbox`, `RadioButton`,
`ComboBox`, `Slider`); give those an explicit `key` when more than one sits
in the same view.

## View state without the app model

Some state belongs to the view, not the model — whether a panel is open,
which field you are editing. `Stateful.create initial (fun state set -> …)`
keeps one value per element position in the runtime's store, rebuilds the
view when it changes, and drops it when the element leaves the tree. Use the
Elmish model for anything another part of the app must see.

For a whole view that is reused for different data, key the root so the old
item's view state cannot leak into the next one:

```fsharp
View.withKey ("detail." + string player.Id) (detailView player)
```

`View.withKey` is the same identity as the `key` prop; changing the key
starts the subtree's view state fresh, keeping it restarts nothing.

## Built-in controls worth knowing

- `ProgressBar.create value maximum props` and `Meter.create value maximum
  target props`: continuous fill, optional segments (`ProgressBarStyle`) and
  a target marker. Both clamp out-of-range values and report a range.
- `TextArea.create text placeholder props onChanged`: multi-line field with
  wrapping, Enter for a newline, vertical scrolling and caret movement
  between lines.
- `VirtualList.create count rowHeight props (fun index -> element)`: a scrolling
  list that makes only the rows in sight. Use it when a list grows with the
  user's data; `ScrollContainer` lays out all its children in every view.
- `NumberInput.create value min max step props onChanged` (and `createInt`):
  step buttons, ArrowUp/ArrowDown and the wheel step; invalid or out-of-range
  typing is flagged and never emitted.
- `Expander.create header body props`: disclosure whose open state is view
  state; `Expander.keyed key initiallyOpen …` when it must survive moves,
  `Expander.controlled isOpen onToggle …` when the model owns it.
- `ComboBox.create items selected placeholder props onChanged`: `(label, value)`
  pairs, a placeholder when nothing is selected, and ellipsis truncation of
  the closed box. `ComboBox.indexed labels` pairs labels with their index. The
  list opens over the page, upwards when there is no room below, and scrolls
  when it is longer than the window.
- `Popup.attach popup element`: what a control of your own opens over the page.
  The runtime draws it last and gives it the pointer first, while the control
  has the focus.
- `Chip.create label props` / `Badge.create tone label props`: pills sized to
  their content, casing left to the caller. `Badge.color`, `Badge.solid` and
  `Badge.count` cover arbitrary colours, filled badges and unread counts.
- `Surfaces.fs` holds the screen building blocks: `Card`, `Panel` (titled, or
  `withHeader`), `Stat` (`view`/`tile` of a `StatSpec`), `KeyValue.row`,
  `EmptyState` (and `loading`), `Banner`, `PageHeader`, `SectionHeader`,
  `Divider` and `Label` text roles. Their theme defaults apply only where the
  caller set nothing.
- `Flag.create "es" props`: a bundled ISO flag image (never an emoji glyph),
  aspect-locked; an unknown code draws a labelled placeholder.

## Icons and icon-only buttons

`Icons` in `Fenix.Controls` is a small set of original line icons.
`Fenix.Icons` adds a curated set of Tabler Icons (MIT, licence in
`src/Fenix.Icons/LICENSE-TABLER.txt`). They are 2-unit line glyphs on a 24-unit
grid with round caps, the way `Icon.ofSvg` strokes, plus a few `Filled` cases.
Each `IconKind` case is the Tabler name in PascalCase, so tabler.io finds it.
To add one, list its Tabler name in `scripts/generate-icons.fsx` and run
`dotnet fsi scripts/generate-icons.fsx`.

```fsharp
open Fenix.Icons

Icons.view IconKind.Home [ width 20f ]
Icons.draw canvas bounds color IconKind.CircleCheckFilled
Icons.tryGlyph "circle-check"     // by Tabler name; "-filled" for filled glyphs
```

An icon-only button must say what it does:
`Button.icon "Add item" glyph props` takes the tooltip as a
required argument (blank is rejected) and uses it as the accessible name.

## Opens at the top of a view file

`Fenix.Dsl` auto-opens its builders and leaves (`vstack`, `hstack`,
`overlay`, `grid`, `text`, `button`, …). Everything else is a normal open:

```fsharp
open Fenix.Core            // Point, Size, Rect, Color, Dim
open Fenix.Layout          // layout types used directly
open Fenix.Dsl
open Fenix.Dsl.Props       // width, height, grow, background, onClick, …
open Fenix.Controls        // ScrollContainer, TextInput, ProgressBar, …
```

`ScrollContainer`, the text fields and the other controls live in
`Fenix.Controls`; without that open the compiler reports them as unknown —
that is the whole fix.

## Children in list expressions

Mixing `for … ->` with plain elements in one element list is the one trap:

```fsharp
// FS3221: the arrow form disables the implicit yields of its neighbours.
vstack []
    [ text "Title" []
      for player in players -> playerRow player ]   // error on "Title"!

// Compute the loop separately and join with @ …
let rows = players |> List.map playerRow
vstack [] ([ text "Title" [] ] @ rows)
```

or keep the loop in its own list.

