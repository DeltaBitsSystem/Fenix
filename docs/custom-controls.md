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

`IconButton.create (Some Icons.copy) "Copy" [ ghost ]` makes a button with an
icon and a label (either can be omitted). Text props on the button
(`foreground`, `fontSize`) apply to both.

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
