# Fenix design language

> Status: adopted 2026-11-18. Normative for the stock controls and samples.

Fenix controls are dense when they need to be and give one way to do each thing.
The look is quiet so the work stands out; variety
comes from themes, not from each screen inventing its own style.

## Rules

1. **One home per function.** Every capability has exactly one place in the
   UI. Keyboard shortcuts are accelerators for it, not
   second homes. If a feature seems to need two buttons, one of them is wrong.
2. **The work is the hero.** Content gets the space; panels are collapsible.
3. **One accent with meaning.** The accent marks only the primary action
   and keyboard focus. Selection and active tabs use neutral steps: a raised surface or a primary-text
   underline. Status uses the semantic colors (error, warning, success).
4. **Settings are not work.** Configuration lives in a settings page, never
   inside a working panel.
5. **Copy.** Sentence case, verbs first, no ALL CAPS headers, no exclamation
   marks, no trailing period on labels, buttons or status messages.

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

One UI family (Inter) and one mono family (JetBrains Mono). Sizes come
from the theme, never from literals in views: caption 11, label 12, body 13,
heading 15, title 18. Nothing in the chrome is smaller than 11. Hierarchy comes
from size and color; bold is reserved for panel and section titles.

## Spacing

Everything sits on a 4 px grid: bar heights (menu 32, toolbar 36, panel header
and tab bar 32, status 24), rows and controls 28, icon buttons 28 with 16 px
icons (rail 18). A section title has 24 px above and 8 px below, so groups
read apart. Text padding counts in layout like any other element.

## Languages

Controls ship English defaults and take labels (`OutputPanel.createWithLabels`,
`SearchPanel.createWithLabels`). The application owns its string tables; see
[i18n.md](i18n.md).

## Controls

- **Ghost buttons** (`ghost` prop) are the default for chrome: transparent
  until hovered. Filled buttons are reserved for dialog actions; the accent
  for the primary one.
- **Tooltips** (`tooltip` prop) are required on every icon-only control. The
  text is the action name, two spaces and the shortcut when one exists
  (`Hide panel  Ctrl+J`).
- **Tabs** are text with a 2 px accent underline on the active one.
- **Sizes**: panel header, tab bar, toolbar and status bar heights come from
  `theme.Metrics`.

The 2026-11 polish pass followed the unslop method by Damir Sokolovsky
(@heydamir, CC BY 4.0): audit, direction, then passes for spacing, color,
icons, copy, type, layout and details.
