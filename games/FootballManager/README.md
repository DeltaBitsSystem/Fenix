# Football Engine on Fenix

A port of [FootballEngine](https://github.com/football-engine) — a player-by-player
football management game — to the Fenix toolkit and its WebGPU renderer.

> **License.** The game core is GPLv3 (the FootballEngine license, kept in
> `LICENSE`). The Fenix toolkit itself remains MIT; MIT is compatible with
> GPLv3, so the port is distributed as a GPLv3 game that links the MIT toolkit.
> Keep the two licenses with their parts if you redistribute this tree.

The whole simulation is the original F# core, copied unchanged into
`FootballEngine.Core` (83k lines: domain, world generation, transfers, training,
the 40 Hz match engine and the world clock). The desktop client in
`FootballManager.Client` is new: it keeps the original "stadium at night" design
language and Elmish shape but renders through `Fenix.Dsl`, `Fenix.Elmish` and
`Fenix.Desktop` instead of Avalonia/FuncUI.

| Today | Squad |
|---|---|
| ![Today](docs/hoy.png) | ![Squad](docs/plantilla.png) |

| Tactics | Inbox |
|---|---|
| ![Tactics](docs/tactica.png) | ![Inbox](docs/bandeja.png) |

## What works

- A real new career: builtin country packages load, `generateNewGame` creates the
  Argentine leagues, 2,312 players, fixtures, staff and inbox.
- The main shell: club identity, standings line, sections, date header, save
  status and the primary action.
- **Today**: next fixture, rival head coach (archetype, reading, record, planned
  shape), lineup readiness, club pulse, inbox preview and recent results.
- **Squad**: the real squad sorted by line, with age, CA/PA, value, condition,
  morale, status and starters marked.
- **Tactics**: the real lineup drawn on a pitch (formation slots, shirt numbers,
  names) plus philosophy, readiness and the seven instruction dials.
- **Inbox**: list/detail with read state and pending-action counters.
- **Calendar**: the next ten fixtures from the competition data.
- **Playable loop**: `Avanzar al partido` advances the world to the next user
  fixture; `Jugar partido` opens the match in the 3D viewer, and confirming the
  final result commits it to the career and updates the table.
- **3D match viewer**: the original WebGPU stadium renderer (stadium generation,
  crowd, motion-matched players, HDR lighting, shadows, boards, in-scene HUD and
  play reading) runs as a Fenix scene behind the UI. The match page adds camera,
  play-reading and pause controls over it.

## Run

```bash
# Play
dotnet run --project games/FootballManager/FootballManager.Client

# Generate a career, advance to the next fixture and simulate one match
dotnet run --project games/FootballManager/FootballManager.Client -- --smoke

# The same through the live runtime the viewer uses, skipped to the end and committed
dotnet run --project games/FootballManager/FootballManager.Client -- --smoke-live

# Open straight into the first match; capture the window after 30 seconds
FENIX_CAPTURE_AT=30 FENIX_CAPTURE_PATH=/tmp/match.png FENIX_QUIT_AFTER=35 \
  dotnet run --project games/FootballManager/FootballManager.Client -- --play-match

# Render the screens offscreen; writes PNGs and semantic trees
dotnet run --project games/FootballManager/FootballManager.Client -- \
  --fenix-snapshots /tmp/football-manager --fenix-scale 1
```

The client copies `Data/Builtins/*.femod` next to the executable, like the
original. The viewer's runtime assets (about 114 MB of models, textures, motion
and lighting data with their own licences) are not copied into this repository:
the build links them from a FootballEngine checkout next to Fenix, or from
`-p:FootballEngineRoot=/path/to/FootballEngine/`, and fails with that message
when they are missing. `FM_TRACE=1` prints the viewer's diagnostics.

## Fenix changes made for this port

Porting a 60k-line client with real layout needs exposed gaps in the toolkit.
These were fixed in Fenix rather than worked around in the game:

- **Scroll containers keep their content's natural size.** Measure now gives the
  scrolling axis an unbounded constraint and arrange no longer shrinks content
  to the viewport, so a long squad or a tall pitch scrolls instead of collapsing
  its header and rows. `ScrollContainer` also defaults to `Direction.Column`
  (vertical), which is what every list and page uses.
- **`Props.flex`.** `grow` alone measures a child at the parent's full width and
  can push fixed siblings off-screen. `flex weight` is the CSS `flex: 1` shape
  (grow + shrink 1 + basis 0) and is now used by the shell and page headers.
- **Per-side borders.** `borderTop/bottom/left/right` previously wrote the same
  `Border` field, so every side was painted. They now store independent strokes
  and paint only their own edge; the inbox rows use `borderBottom`.
- **Barlow Condensed is bundled.** The display font of the game ships with
  `Fenix.Render.WebGPU` (`SemiBold` and `ExtraBold`, OFL) and resolves through
  the existing family aliases, so no system font is required.
- **Semantic snapshots tolerate non-finite bounds.** A broken layout now writes
  `null` numbers instead of aborting the snapshot run, which keeps the visual
  check usable while debugging layout.

The layout, DSL and controls suites cover the new behavior
(`OverflowTests`, `PropsTests`, `PaintTests`, `ScrollContainerTests`).

## Next

- Setup flow (manager name, countries, club pick) instead of the fixed demo
  career.
- Tactics editing: drag players into slots, change formation/instructions and
  save the lineup.
- Training, transfers, scouting, finances and board screens (their data and
  slices already exist in the core).
- Persistence (`SnapshotRepository`/SQLite) and resume.
- Viewer: match-day panels (substitutions, tactics, intelligence), replays and
  key-moment review. The scene renders on the UI thread; the standalone viewer
  had its own render thread, so heavy frames now delay input.

## Layout

```
games/FootballManager/
├── FootballEngine.Core/       copied from FootballEngine (unchanged)
├── FootballEngine.Viewer/     the original 3D viewer: Match3D, Animation and the
│                              live runtime, hosted by StadiumScene (ISceneRenderer)
├── FootballManager.Client/
│   ├── Theme.fs               "stadium at night" palette and Fenix theme
│   ├── ClubIdentity.fs        kits, crests and the league line
│   ├── Presentation.fs        coach projection, lineup readiness, squad rows
│   ├── Career.fs              data load, worldgen, advance, fast match
│   ├── State.fs               Route / Model / Msg / update
│   ├── Views/                 shell, Today, Squad, Tactics, Inbox, pages
│   └── Program.fs             Fenix Elmish app, scenes and --smoke
├── Data/Builtins/             builtin .femod packages
└── docs/                      snapshots from `--fenix-snapshots`
```
