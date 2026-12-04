# Design-first Studio

## Problem

The visual designer and a running application rendered two different things:
the designer painted its own approximation of a `.fenix.json` document, while
the application was hand-written F#. `Sample.Counter` demonstrated the drift: a
static mock in the designer and a separate gradient implementation in
`Program.fs`. Any change had to be made twice.

The designer cannot reverse-engineer arbitrary F# into a design document, and a
static code generator cannot represent runtime bindings or named slots. Both
approaches fail the single-source-of-truth requirement.

## Decision

A design document is the source of truth for a design-first application.
`DesignRuntime` turns that document into the same `Element` tree that is
painted in the running application and in the designer preview.

```
MainForm.fenix.json
        |
        v
DesignRuntime.render(theme, document, values, onAction, slots)
        |
        +--> application Element tree
        +--> designer preview Element tree
```

The designer preview no longer has a private interpreter. `DesignerCanvas`
calls `DesignRuntime` and only adds editing decoration (selection, hover and
drop outlines). Therefore width, direction, typography, colors, radius,
borders, gradients, shadows and theme tokens cannot drift between preview and
runtime.

### Runtime inputs

- `values: Map<string, string>` resolves `Bind` properties. A text or input
  node can bind to a named value without changing its layout.
- `onAction: string -> unit` receives button `Action` ids and control payloads.
- `slots: Map<string, Element>` supplies application content for
  `Custom(slot:*)` nodes. A missing slot keeps a visible placeholder in the
  designer and in development builds.

### Theme tokens

Colors and dimensions may use semantic tokens instead of literals:

| Token | Theme value |
|---|---|
| `$background`, `$surface`, `$surfaceRaised` | theme surfaces |
| `$accent`, `$accentHover`, `$accentSubtle` | accent colors |
| `$textPrimary`, `$textSecondary`, `$textMuted`, `$onAccent` | typography |
| `$border`, `$danger`, `$success`, `$warning`, `$info` | semantic colors |
| `$canvas`, `$chromeMenu`, `$chromeToolbar`, `$chromeSidebar`, `$chromeStatus` | IDE chrome |
| `$menuBarHeight`, `$toolbarHeight`, `$statusBarHeight`, `$railWidth`, `$gap`, `$cornerRadius` | metrics |

Tokens mean the same document renders correctly in light and dark themes. The
running Studio uses the same tokens in `Studio.fenix.json`.

### Supported document properties

Layout: `Direction`, `Width`, `Height`, `MinWidth`, `MinHeight`, `Gap`,
`Padding`, `Grow`, `Shrink`, `WidthFill`, `HeightFill`, `Justify`, `Align`.

Visual: `BgColor`, `GradientFrom`, `GradientTo`, `Radius`, `BorderColor`,
`BorderWidth`, `ShadowColor`, `ShadowBlur`, `ShadowOffsetX`, `ShadowOffsetY`.

Text: `Text`, `FontSize`, `Color`, `Bold`, `TextAlign`, `Wrap`.

Behavior: `Bind`, `Action`, `Slot`, `Placeholder`, `Checked`, `Selected`,
`Value`, `Min`, `Max`, `Items`.

## Sample.Counter

`Sample.Counter` now owns `MainForm.fenix.json`:

- `count` text node binds to the `count` value;
- the `increment`, `decrement` and `toggle-theme` actions dispatch messages;
- colors are theme tokens, so `ToggleTheme` changes the same document.

`Program.fs` loads the document, supplies values and actions, and renders it
with `DesignRuntime`. The I-beam is the only remaining hand-written fallback
for a missing or invalid document. There is no second view implementation.

Verify the runtime view without a window:

```bash
dotnet run --project samples/Sample.Counter -- --fenix-snapshots /tmp/opencode/counter
```

## Studio self-hosting

`src/Fenix.IDE/Studio.fenix.json` is the shell document. It defines:

```
Column
├── slot:menubar
├── slot:toolbar
├── Row (grow 1)
│   ├── slot:rail
│   └── slot:workspace
└── slot:status
```

`IdeView` supplies the real menu bar, toolbar, rail, workspace and status bar
as slots. The shell is therefore the same document in the running IDE and in
the designer. When the IDE project is open, `IdeView` uses
`state.Designer.RootNode`, so editing the shell document updates the running
IDE immediately.

To dogfood:

1. Open `src/Fenix.IDE/Fenix.IDE.fsproj` in Studio, or use
   **Ayuda → Abrir UI de Studio en Diseño**.
2. Switch to **Diseño**.
3. The canvas shows the shell with live preview slots: menu, toolbar, rail,
   explorer, editor, inspector and status.
4. Edit the shell (properties, sizes, colors, slots) in the inspector or drag
   nodes; the surrounding IDE changes with it.
5. **Guardar todo** writes `Studio.fenix.json`. The next launch and the
   embedded fallback read the same file.

The document is embedded and copied to the output directory, so a packaged IDE
still has a shell if the source file is unavailable. `FENIX_STUDIO_DESIGN` can
point at an alternative document for experiments.

`StudioAi.files` and `TaskWorkspace` expose `.fenix.json` files to AI tasks while
continuing to exclude arbitrary JSON. An agent can therefore read, patch and
validate the shell document like any other project file; the designer and the
running IDE consume the result on the next render or launch.

### Why not every panel is a design node

The shell owns the stable, shared layout. Dynamic regions stay slots because
their content is produced by F# state: editor buffer, project tree, diagnostics,
task queue, assistant transcript. Pushing those into JSON would either freeze
them or require a general-purpose scripting language. The boundary is explicit:
the shell is design-first, panel content is slot content.

## Static export

`CodeGenerator` remains for projects that deliberately export a static F# view.
It rejects designs that need the runtime (`Bind`, `Action` or `Custom` nodes)
with an explicit error instead of silently producing a different UI. Design-first
projects do not need or include `MainFormView.Generated.fs`.

## Migration

For an existing code-first project:

1. Create `MainForm.fenix.json` from the project structure or from the Studio
   prompt.
2. Replace the hand-written `view` with
   `DesignRuntime.render theme document values onAction slots`.
3. Move dynamic regions into named slots.
4. Keep application logic in `update`; the document only describes layout,
   style and action ids.
5. Remove the old view path. A design that is not rendered by the application
   is a mock, not documentation.

Code-first import remains out of scope: the designer edits documents, not
arbitrary F#.

## Verification

- `dotnet run --project tests/Fenix.Designer.Tests` covers direction, bindings,
  actions, slots, tokens and preview/runtime parity.
- `dotnet run --project tests/Fenix.IDE.Tests` covers loading the Studio
  document and confirms that editing it changes the running shell.
- `dotnet run --project src/Fenix.IDE -- --capture-studio out.ppm src/Fenix.IDE design`
  captures the self-hosted designer.
