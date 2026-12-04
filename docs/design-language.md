# Fenix design language

> Status: adopted 2026-11-18. Normative for Studio and the stock controls.

Fenix Studio is a full IDE: many capabilities, dense when it needs to be, and
one way to do each thing. The look is quiet so the work stands out; variety
comes from themes, not from each screen inventing its own style.

## Rules

1. **One home per function.** Every capability has exactly one place in the
   UI. The command palette (Ctrl+K), keyboard shortcuts and the machine
   interface invoke the same registered command; they are accelerators, not
   second homes. If a feature seems to need two buttons, one of them is wrong.
2. **The work is the hero.** Code and the design canvas get the space. Panels
   are collapsible and remember their size per project.
3. **One accent with meaning.** The accent marks only the primary action
   (Ejecutar/Run), keyboard focus and the ember dot. Selection, active tabs and
   the active rail item use neutral steps: a raised surface or a primary-text
   underline. Status uses the semantic colors (error, warning, success).
4. **AI work is visible and reversible.** Agent changes appear as tasks with
   live status, highlighted lines, a diff and undo. The agent never edits
   silently.
5. **Settings are not work.** Configuration (providers, keys, themes) lives in
   Settings, never inside a working panel.
6. **Copy.** Spanish (source) and English, with correct accents and voseo in
   Spanish, sentence case, verbs first, no ALL CAPS headers, no exclamation
   marks, no trailing period on labels, buttons or the status message.
7. **Signature.** An ember dot in the status bar appears only while something
   works (build, run or an agent session). It appears nowhere else.

## Where things live

| Area | Contents | Notes |
|---|---|---|
| Menu bar | Archivo, Editar, Ver, Navegar, Código, Proyecto, Compilar, Agente, Ayuda | Complete list of commands; the reference for discoverability |
| Command field (menu bar, right) | Palette: commands, files, symbols | Same command ids as menus |
| Toolbar | Run configuration, Run, Stop, Build, Tests, undo/redo, agent toggle | Run is the only accent button |
| Left rail | Explorador, Buscar, Cambios, NuGet, Agente (sesiones), Ajustes | Icons only, tooltip with name and shortcut |
| Side panel | The rail item's view; Explorador includes Esquema | One view at a time |
| Editor area | Tabs, breadcrumb, Código / Diseño / Split per document | Mode switch belongs to the document, not the window |
| Right panel | Agente; in Diseño also Inspector | Stays visible when the side panel changes |
| Bottom panel | Problemas, Output, Terminal, Buscar | Problemas navigates to source |
| Status bar | Message, project, problem count, position, language, process state | Read-only status; clicking the problem count opens Problemas |

## Themes are recipes

A theme is derived from a small recipe, not hand-written color by color:

- neutral temperature and darkness (light or dark),
- accent color,
- contrast level,
- corner radius scale,
- density (comfortable or compact),
- type scale.

`ThemeRecipe -> Theme` is a pure function. Every recipe is checked by tests for
WCAG contrast of text, accent-on-surface and focus indicators. Stock recipes:
**Ember** (warm dark, default), **Paper** (editorial light) and **Graphite**
(cool dark, compact). Users and apps add their own recipes; the rest of the
toolkit reads only the resulting `Theme`.

## Type scale

One UI family (Inter) and one mono family (JetBrains Mono). Studio sizes come
from `StudioType`, never from literals in views: caption 11, label 12, body 13,
heading 15, title 18. Nothing in the chrome is smaller than 11. Hierarchy comes
from size and color; bold is reserved for panel and section titles.

## Spacing

Everything sits on a 4 px grid: bar heights (menu 32, toolbar 36, panel header
and tab bar 32, status 24), rows and controls 28, icon buttons 28 with 16 px
icons (rail 18). A section title has 24 px above and 8 px below, so groups
read apart. Text padding counts in layout like any other element.

## Languages

Spanish is the source language. Every Studio text goes through `Loc.t`
(or `Loc.fmt` for `sprintf`), and `Loc.fs` holds one table per language. The
language is chosen in Ajustes and saved with the Studio layout. A test scans
the Studio sources and fails when a text has no English entry or its format
specifiers differ. Framework controls keep English defaults and take labels
(`OutputPanel.createWithLabels`, `ToolboxPalette.createInteractiveTranslated`).
Adding a language is adding a table.

## Controls in Studio

Panels are built from `StudioUi` primitives, never from ad hoc styles:
`header`, `section`, `field`, `input`, `segmented`, `tab`/`tabs`, `row`,
`action`, `iconButton`, `note` and `body`. A new panel that needs a primitive
adds it there.

- **Ghost buttons** (`ghost` prop) are the default for chrome: transparent
  until hovered. Filled buttons are reserved for dialog actions; the accent
  for Run.
- **Tooltips** (`tooltip` prop) are required on every icon-only control. The
  text is the action name, two spaces and the shortcut when one exists
  (`Ocultar panel  Ctrl+J`); the shortcut comes from the command registry.
- **Tabs** are text with a 2 px accent underline on the active one.
- **Sizes**: panel header, tab bar, toolbar and status bar heights come from
  `theme.Metrics`; inputs in panels (`StudioUi.input`) are 28 px with 12.5 pt text.
- **Shortcuts** shown on their own are keycaps (`StudioUi.keycap`).

The 2026-11 polish pass followed the unslop method by Damir Sokolovsky
(@heydamir, CC BY 4.0): audit, direction, then passes for spacing, color,
icons, copy, type, layout and details.
