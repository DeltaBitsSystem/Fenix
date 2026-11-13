# Fenix Studio icons

The PNGs in this directory are derived from [Lucide Static](https://lucide.dev)
v1.72.0. Lucide is licensed under the ISC license; see `LICENSE`.

Each `source/<name>.svg` is the upstream icon used to produce `<name>.png`.
The base asset is a 48x48 white RGBA PNG generated from a 96x96
`rsvg-convert` render and downsampled with Lanczos. `StudioIcon` selects a
2x variant for 16, 20 and 32 logical pixels (`<name>.16.png` is 32x32,
`<name>.20.png` is 40x40 and `<name>.32.png` is 64x64) and tints it at
runtime, so the white RGB values are intentional.

Names map to upstream icons as follows:

| Fenix | Lucide |
|---|---|
| files | file-text |
| changes, branch | git-branch |
| packages | package |
| settings | sliders-horizontal |
| assistant | sparkles |
| tasks | list-checks |
| undo | undo-2 |
| redo | redo-2 |
| run | play |
| stop | square |
| test | flask-conical |
| code | code-xml |
| split | columns-2 |
| layout | layout-dashboard |
| command | terminal |
| close | x |
| more | ellipsis |
| trash | trash-2 |
| external | external-link |
| warning | triangle-alert |
| error | circle-x |
| edit | pencil |
| refresh | refresh-cw |
