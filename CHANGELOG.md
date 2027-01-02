# Changelog

All notable changes to Fenix are documented in this file.

The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/).
Versioning follows the policy in [docs/release-checklist.md](docs/release-checklist.md#versioning).

Fenix is alpha software. No version has been released yet, and public APIs may
change. The repository tag `baseline-2026-10` marks the git baseline reset
(ADR-0012).

## [Unreleased]

Entries summarize the git history by area. Short commit IDs are in parentheses.

### Scope

- Fenix is a UI toolkit and an engine. The visual designer, Studio, the AI layer
  and the embedded terminal are gone, together with their plans and guides
  (ADR-0026). Entries below that mention them describe removed code.
- Removed `StudioIcon` with its bitmaps (use `Fenix.Icons`) and `Theme.Terminal`.

### Content of games

- `fenix`, a command (`tools/Fenix.Tool`): `textures` compresses the images of a recipe for the GPU, `inspect` says what
  a texture file holds, and `publish` leaves a game ready for its players. See [docs/content.md](docs/content.md)
  (ADR-0035).
- `Fenix.Engine.Content`: BC7, BC5 and BC4 encoders, mips in linear light and recipes of textures.
- `fenix publish --pack '*.bin'` packs files of data without loss, and `AssetFile.read` finds them under the name they
  always had. `ChunkFile.load` is now `AssetFile.readChunks`.
- `Flag` can be asked for images from several threads at once.
- `relief`, a kind of texture with a normal and its roughness: from afar a bumpy surface stays dull instead of shining.
- `TextureFile` and `TextureData` in `Fenix.Engine.Core`, and `GpuTextures` in `Fenix.Engine.Render.WebGPU`: textures
  that go from the file to the card without decoding them.
- `ChunkFile.writePacked` compresses each chunk without loss, in blocks that are read in parallel. `ChunkFile.read`
  reads both forms; files written before still open.

### Text of documents

- `GlyphRun` and `CanvasGlyphs.draw`: letters already in their places, drawn the same by the GPU
  renderer, the browser and PDF, at any zoom (ADR-0033). `ICanvas.DrawText` stays for interfaces.
- `Shaper` in `Fenix.Fonts`: kerning, ligatures, marks and the optional features of OpenType fonts, in F#.
- `FontLibrary` in `Fenix.Fonts`: the families of Fenix, of the system and of a document, and which one has a
  character another lacks. `TrueTypeFont` reads outlines and collections.

- `Jpeg` decodes baseline and progressive photos, turned the way the camera says, and `ImageFile.decode` reads a PNG or
  a JPEG by how it starts; `ImageFile.size` says how big it is without reading its pixels.
- 24 icons for writing: lists, indents, superscript, page break, quote and others.
- `IClipboard.GetData`/`SetData`, and `Clipboard.copyData`/`readData`: one thing in several forms at once, HTML, text,
  images or the application's own. Windows goes through its own formats, which SDL does not give. Implementations of
  `IClipboard` need the two new members.
- `caretPlace` tells input methods where an element that draws itself has its caret (`ITextInputService.Place`).

### Long lists

- `VirtualList.create count rowHeight props row` makes only the rows in sight, of any elements. A list that grows
  with the user's data costs the same with ten rows and with a hundred thousand.
- Fixed: a change of `Stateful` state did not make the view again until something else did. The runtime never
  listened to `ControlStateStore.Changed`.
- Fixed: scenes, snapshots and inspection painted parts built late, such as the body of an `Expander`, without the
  theme. `ElementTree.prepare` does it in the order of the window.
- `KeyChord.text` keeps the names of keys: a toolbar with twenty shortcuts spent 8 ms of each view in reflection.

### Web and documents

- `Fenix.Platform.Web` runs programs in a browser, over WebAssembly and the page's
  canvas: keyboard, composed text, pointer, touch, clipboard, file dialogs, dropped
  files and folders that last between visits ([docs/web.md](docs/web.md)).
- `Fenix.Render.Pdf` writes what a program draws as a PDF: a `PdfPage` has a size and
  a function over `ICanvas`. Text stays text, with only the glyphs it uses.
- `IconKind.Printer`.
- Fixed: a transform pushed inside a scale or a turn applied outside of it in the WebGPU canvas.
- `Fenix.Fonts` holds the bundled fonts, which `Fenix.Render.WebGPU` had, and
  `TrueTypeFont`, which measures text and makes subsets without native code.

### Desktop applications

- System file dialogs: `IWindow.FileDialogs` and the `FileDialog` commands open,
  save and choose folders, over SDL3 on the desktop and scripted in headless tests.
- `App.withWindowTitle` reads the title from the model, `App.withCloseRequest`
  lets a program ask before it closes, and `App.withDroppedFile` receives files
  dropped on the window.
- `App.withTray` shows an icon with a menu in the system's notification area, read from the model.
  `App.withVisible` hides the window behind it, and `App.withTrayRefused` tells the program when the
  system has no place for the icon. A program's `Init` runs once: the window used to run it again.
- `App.withResized` tells the program the size of its window, for views that change
  with the width; scenes get the size they are drawn at. `App.withCaptureKey false`
  frees F12 in applications that ship.
- `onWheel` gives an element the whole wheel event, with both axes and modifiers.
- `PageUp` and `PageDown` keys. The keypad's Enter is `Enter` on the desktop too,
  as it already was on Android. The punctuation keys (`Equals`, `Minus`, `Comma`,
  `Period`, `Slash`, brackets and so on) exist too, for shortcuts such as `Ctrl+=`.
- File dialogs on Android: opening copies the chosen file into the application's
  documents, and saving gives a free name there. Not tried on a device yet.
- `drawsOwnFocus` leaves out the focus ring of an element that shows its own focus.
- `Dialog.createFitted` makes a dialog as tall as its content. Its close button is
  a quiet icon.
- The mark of a `Checkbox` is a drawn check instead of the letter x, and an empty
  one has a visible border.
- `Fenix.Icons` has 66 more icons, for documents and tables.

### Fixed

- Two nested clips that do not touch drew without any clip; now they draw nothing.
- `scripts/pack-local.sh` packed `Fenix.Gpu` without wgpu-native: a project cannot
  reassign a property given with `-p:`. The script now checks the package.
- `scripts/fetch-android-natives.sh` kept a wgpu-native of an older release; it now
  fetches the pinned one again when the version changes.

### Engine

- Windows draws with Direct3D 12 when there is one, and only the drivers of the
  backend in use are loaded. A UI that changes over a scene with a frame limit
  goes in the next frame of the scene instead of asking for its own (ADR-0034).
- `RenderPass.SetBlendConstant`, and `SceneTargets.beginVeil` for smoke and fog
  that cover the ambient occlusion behind them.
- `TextureSpec.asVolume` and `BindGroupLayouts.volume`: textures in three dimensions. Frame captures are version 2.
- `FENIX_CAPTURE_AT` takes several moments of one run, separated by commas.
- `Fenix.Gpu` calls wgpu-native 29 through bindings generated from its C headers.
  Silk.NET is gone, and the native library ships inside the package (ADR-0029).
- A frame is data: `FrameGraph` checks passes that say what they read and write,
  and `FrameRenderer` makes the textures, runs and times them. It replaces
  `FramePlan` and `RenderTargets`; `DirectionalShadowPass` and `HdrOutputPass`
  now return passes (ADR-0030, [docs/frames.md](docs/frames.md)).
- `FrameCapture` saves a frame to a file and `FrameReplay` and
  `tools/Fenix.Replay` draw it again without the game, up to any step, with GPU
  times and editable shaders (ADR-0031). `--with <folder>` replaces files of a
  capture, to time a changed shader without the game.
- The passes of a frame and their GPU times leave no garbage. `GpuPassTimer.Latest`,
  `LatestTotal` and `FrameRenderer.GpuMs` answer a value option, which `DynamicResolution.step` takes.
- `MeshSimplifier` makes coarser levels of a mesh over its own vertices, and
  `DetailLevel` picks one by its size in the picture (ADR-0032).
- `HdrOutputPass` estimates ambient occlusion at half size, in passes of its own;
  `Prepare(scene, depth)` replaces `Bloom(scene)` (ADR-0032).
- `PointLightBuffer` and `PointLightShader` light a scene with the point lights
  of one frame; `SoftShadowShader` and `DepthFadeShader` are WGSL for soft
  shadow edges and soft particles.
- `HdrOutputPass.Effects` adds glare, a covering flash, a vignette per border
  and blur for a single frame, and pixels with an alpha above 2 glow below the
  bloom threshold.
  and blur for a single frame; `HdrOutputSettings.Sharpen` sharpens detail, and
  pixels with an alpha above 2 glow below the bloom threshold.
- `AmbientOcclusionSettings.Nearest` keeps first-person arms and tools from
  shading the walls behind them.
- `GpuPassTimer` measures GPU time per pass with timestamp queries and
  asynchronous readback; `FrameTiming`, `FrameTimingWindow` and
  `FrameRateMeter` (in `Fenix.Render`) report frames (ADR-0025).
- `ShaderLibrary` composes WGSL modules with `#import`, typed constants and
  source-mapped compiler errors; `UniformLayout` derives uniform offsets and
  the WGSL struct from one description.
- `AssetFile.readVerified` and the `ChunkFile` container read assets with
  `AssetError` results.
- `Cloth`: allocation-free Verlet cloth with swept-sphere and cylinder
  colliders.
- `Sample.Scene3D` writes captures through `Fenix.Render.Png`.

### Elmish runtime

- A change of the model allocates about a third less: passes over the tree
  (state keys, theme, hover, drag and focus marks) return the tree they were
  given when nothing changes, arranged nodes are kept, and log messages are
  built only when somebody listens.
- `View.memo` builds a subtree again only when its input changes and keeps its
  theme and layout. In the 73-element HUD of `AllocationTests`, one changed
  number went from 555 KB to 65 KB.
- `DrawRect` turns with a rotated transform instead of filling its bounds.
- Lines and turned rectangles no longer allocate per call.
- A node with a declared size measures its children in that size. A growing
  child used to take the space of its siblings when the parent was wider.

### Design system

- Themes derive from a `ThemePalette` through `Theme.fromPalette`; recipes go
  through the same path. `Tone` names semantic colours and `theme.Buttons`
  styles the `Primary`, `Secondary`, `Ghost` and `Danger` button variants
  (ADR-0024).
- No control takes a `theme` argument or forces a `Key` from its label; all
  read the injected theme.
- `ComboBox` opens its list over the page, upwards when there is no room below,
  and keeps it open while the page is built again. Before, a page that changed
  several times a second closed it, a list under the edge of the window could
  not be reached, and one inside a scrolled page chose the wrong item.
- `Popup` lets any control open something over the page.
- A wheel that turns fast scrolls as far as it says: several notches in one
  event counted as that many pixels. `OnScroll` always takes pixels, and
  `ScrollContainer.wheelPixels` is gone.
- `Button` replaces `IconButton`; `Choice` is merged into `ComboBox`;
  `ExtendedTheme` is gone.
- New blocks in `Surfaces.fs`: `Card`, `Panel`, `Stat`, `KeyValue`,
  `EmptyState`, `Banner`, `PageHeader`, `SectionHeader`, `Divider`, `Label`.
  `Badge` takes a tone.

### Icons

- `Fenix.Icons` is generated from Tabler Icons 3.60.0 (MIT) by
  `scripts/generate-icons.fsx` instead of Material Design Icons. The glyphs are
  line icons drawn the way `Icon.ofSvg` strokes; `IconKind` cases are the Tabler
  names in PascalCase, and `tryGlyph` takes Tabler names.

### Platform

- `AudioMixer` filters each voice in real time, places voices around a
  listener (distance, pan, delay between the ears and head shadow), mixes
  through four buses with their own gain and filter, and can be deafened for a
  while. `PlayOptions` gained `Filter`, `Bus` and `Place`.
- `Scancode` names every key and `Scancode.displayName` shows it;
  `DeviceBinding` stores, names and captures a key, button or wheel notch.
- Added the v2 platform and presentation projects to the solutions (`6d7815e`).
- Chose direct P/Invoke for SDL3 interop (`ce81aad`).
- Completed the SDL host and window lifecycle (`f618729`).
- Mapped SDL3 input to platform events (`94679dc`).
- Implemented clipboard, cursor and text input services (`1435dd7`).
- Covered the runtime behavior list with headless tests (`ccefa17`).
- Completed input routing (`8502a16`), focus manager and focus ring (`fbffb1b`),
  keyboard navigation hardening (`16d6dfc`) and pointer drag events with capture (`15c2f1f`).
- Requested a repaint after delivered input events (`0151ac6`).
- Closed the platform v2 migration and validated samples and the IDE on screen (`3014758`, `404d127`).
- Documented the platform support matrix (`50b6157`) and deferred native Wayland
  layer-shell support (`1a95510`).

### Terminal helper

- Fixed a deadlock when pasting large input into a program that echoes it: the
  Unix helper now uses a non-blocking master with a bounded input queue.
- Restored default `SIGPIPE`/`SIGCHLD` dispositions and the signal mask in the
  shell; `yes | head` no longer reports broken pipes.
- Reported shell exit through `SIGCHLD` even when background processes keep
  the pseudo terminal open.
- Coalesced terminal output into fewer, larger `Data` frames written with one
  system call each (27x fewer frames for bulk output).
- Windows: replaced the 10 ms stdin polling loop with blocking threads,
  removed the 2 s delay on every shell exit, fixed the pseudoconsole attribute
  value and a dangling stack pointer in `Ready`/`Exit`, created the child
  suspended before assigning the job, resolved bare program names on `PATH`
  and guarded console handles against use after close.

### Packaging

- Added local NuGet packaging: `scripts/pack-local.sh [--verify]` packs every
  library into `~/.fenix/packages` with a unique dev version and builds a clean
  consumer; `Fenix.Desktop` is the meta-package for apps (`docs/packages.md`).
- Studio's new desktop projects consume `Fenix.Desktop` from the local feed
  instead of referencing the checkout.
- Packages declare FSharp.Core 10.1.300 so new apps restore without downgrade
  errors; `Fenix.Terminal` is published because `Fenix.Controls` uses it.

### Developer tools

- `scripts/sync.fsx` takes the commits of Fenix to every game beside it, one at a time, and commits the new pin only
  where the game's own check passes.

- Added `Clipboard.copy`/`copyThen`/`read` commands (the runtime attaches the
  window clipboard) and `Shell.openTarget`/`openFolder`/`open'` in
  `Fenix.Desktop` for URLs, files and folders.
- Studio forces NuGet re-evaluation when the local feed has a pack newer than
  the project's last restore; `pack-local.sh` prints the manual command.

- Added Elmish-compatible `Cmd.ofEffect`, `Cmd.map`, `Cmd.OfAsync` and
  `Cmd.OfTask`, so Elmish update functions port by changing one `open`.

- Updated Fantomas to 7.0.3 so F# 8 shorthand lambdas (`_.Heading`) format.

- `Fenix.Desktop.App.run` replaces the window/presenter boilerplate and adds
  scenes: `--fenix-snapshots DIR` renders every scene offscreen to PNG at 2x
  with its semantic tree, `--fenix-check` compares against stored PNGs and
  writes diff images, F12 captures the live window (`docs/devtools.md`).
- Elmish subscriptions (`Program.withSubscription`, `Sub.every`, `Sub.ofAsync`)
  and thread-safe dispatch; `Cmd.perform` needs no dispatcher.
- Frame profiler: `FENIX_PROFILE=trace.json` writes a Perfetto trace and prints
  p50/p95/max per phase and the slowest messages; `FENIX_QUIT_AFTER` and
  `FENIX_LOG` control scripted runs and logging.
- PNG encoding in `Fenix.Render.Png.encode`; captures write PNG unless the path
  ends in `.ppm`.
- Studio's desktop template uses `App.run` and the project name as title.

### Renderer

- Added the WebGPU UI stack and the first engine slice (`70d4d10`).
- Rendered all surfaces through WebGPU after removing Skia (`4abc29e`).
- Checkpointed renderer P10 work (`2323df7`).
- Earlier Skia-over-SDL presentation work (`aedd092`, `7ed9e93`, `19a4bbf`) was superseded by the WebGPU path.

- Added `SvgPath.parse` (full SVG path syntax, arcs as cubics) and `SvgPath.fit`.
- Added `Fenix.Render.Testing.RecordingCanvas` for GPU-free painter tests.

- UI windows and offscreen snapshots now blend alpha in sRGB space, like CSS,
  Skia and design tools. Translucent colors used to come out brighter (danger
  at 16% over a dark card: R=108 instead of 56). Windows that composite a 3D
  scene keep the linear pipeline (`GpuSurface.PreferSrgb`).
- Added `Color.Over` to flatten a translucent color onto a background.
- Added path gradients (`IGradientPathCanvas`, `PathGradient.shade`): hard stops
  paint stripes, hoops and sashes on any path, shaded per triangle on the CPU.
- Added clip-to-path (`IPathClipCanvas.PushClipPath`, `CanvasPaths.pushClipPath`):
  the WebGPU renderer clips with the stencil buffer, nesting with rect clips;
  `PopClip` closes either kind. A `RecordingCanvas` test pins op order.
- Regression-tested paint order: quads flush when the item kind changes, so a rect
  over a path (and vice versa) keeps painter's order on the GPU.

### Layout

- Fixed layout invalidation and cache semantics (`dd80b4e`).
- Cleaned measure hot paths (`b4d8f27`).
- Added text wrapping and multi-line paint (`2fdb73d`) and a wrapped text alignment regression test (`b79d628`).
- Fixed cross-axis measurement: auto-sized children now measure within the
  available width, so wrapped text and wrap rows no longer overflow.
- Capped grow children by the space left after fixed siblings, so a fixed-basis
  pane measures its content at the basis width.
- Text padding now adds to the measured size and offsets the painted text.
- Added absolute placement (`Placement`/`Position.Absolute`, `placeAt`, `anchor`)
  inside overlay-style parents: measured size, no flow space, optional clamping.
- Added `Dim.Percent` with `widthPercent`/`heightPercent` and `AspectRatio`
  (`aspectRatio` prop), so sizes can follow the parent and keep their proportion.
- Added `Direction.Grid` with `Px`/`Fr`/`Percent`/`Auto` column tracks, auto rows,
  `gridSpan` and a `grid` builder; text now wraps against a constrained width.
- Fixed stretched children inside a scroll axis resolving `Fill` to the viewport.

### Controls

- Added the shared text editing core (`f7b3485`), TextInput caret, selection, scrolling
  and clipboard (`06e4050`), and a stable TextInput state key (`b85839a`).
- Added interaction states and markers (`ab39140`, `8d9777a`) and a headless interaction suite (`99412f2`).
- Added a multi-line F# tokenizer (`e6e6db2`) and CodeEditor interaction (`6a62824`).
- Added Slider drag (`a686b6c`), ComboBox interaction (`28093da`) and Splitter drag (`e14e5ca`).
- Added ScrollContainer and OutputPanel (`af3850a`), TreeView, ListView and DataGrid (`3c6578d`),
  TabControl and DocumentTabs (`0c8df8a`) and modal Dialog (`f474f62`).
- Added English default labels with `createWithLabels` for built-in controls (`aa6bff1`).
- Refreshed the interactive samples and completed roadmap phase P2 (`72dca89`).
- Fixed IDE search after the shared editing core change (`4aa983c`).
- Fixed an infinite loop in `Paint.paint` when an element had more children than layout results.
- Fixed the saved theme being overwritten when a project opened.
- Added theme recipes (Ember, Paper, Graphite) with contrast-checked accents and density metrics.
- Added the `ghost` button variant and the `tooltip` prop; tooltips appear after
  450 ms of hover and close on key, click or wheel.
- Added docked Splitter panes sized in pixels (`Splitter.docked`).
- Added `OutputPanel.createWithLabels`; the panel uses the theme mono family.
- The toolbox palette uses English default labels and accepts a translation function.
- Fixed `CodeEditor` click tracking under concurrent use.
- Added `Toggle` (switch with label, checkbox semantics), `LevelMeter`
  (segmented, theme status colors, peak marker, `fromDecibels`) and `Icon` with
  a base set of 30 original vector line icons (`Icons.all`).
- Added `Drawing.create`/`withPainter`/`withMeasure` for custom controls with a
  `DrawContext` and intrinsic size (docs/custom-controls.md).
- Added theme-aware props resolved at theme injection: `typography`,
  `textColor`, `foreground`, `fontSize`, `fontFamily`, `bold`, `italic`, `mono`
  and the general `themed`.
- Added `Sample.Gallery`, a control catalog with dark and light scenes.
- Fixed clicks on overlays: hit testing now picks the topmost sibling, so a
  toast over content receives its own clicks.
- Added `IconButton.create` (icon and/or label; children follow the button's
  text props and theme foreground).
- Buttons use the theme button radius unless `cornerRadius` is set.
- Added props-first controls (theme from context, never passed): `ProgressBar`
  and `Meter`, multi-line `TextArea`, `NumberInput` (float, int and text forms;
  step buttons, arrows, wheel, invalid state), `Expander` on view state,
  generic `Choice<'T>` with placeholder and ellipsis, `Chip`/`Badge`, and
  `Flag` (bundled ISO images; unknown codes draw a labelled placeholder).
- Added `Fenix.Icons`: a curated Material Design Icons subset generated by
  `scripts/generate-icons.py` (Apache-2.0, licence included), drawn through
  `Icons.glyph`/`draw`/`view`. `IconButton.createIconOnly` requires a tooltip.
- Added `Stateful.create`/`keyed` and `ViewState<'T>`: view-local state kept by
  the runtime per element key, dropped when the element leaves the tree.
- Added `View.withKey` and the `borderWidth`/`borderColor`/`opacity` props;
  `TextInput.createInContext` is the props-first text field.
- Breaking (API hygiene): `OutputKind` and `PathCommand` are now
  `[<RequireQualifiedAccess>]` (use `OutputKind.Ok`, `PathCommand.ClosePath`);
  the theme-first `PropertyInputs.NumberInput.createWith` was removed in
  favour of `NumberInput.createFromText`.

### Designer

- Added designer geometry (`cf62105`), real drop targets (`bc9ad5c`), designer hover (`7dff1ac`)
  and dragging controls from the toolbox (`ee4dacd`).

### Studio (IDE)

- Added the command registry and CLI (`0e75130`).
- Split the IDE into model update and view (`0d1b6b8`).
- Added a real project system (`e554ac9`) and build and run from the IDE (`b7f03bb`).
- Checkpointed Studio and task runtime work (`2323df7`).
- Reworked the Studio shell after `docs/design-language.md`: menus Archivo,
  Editar, Ver, Navegar, Código, Proyecto, Compilar, Agente and Ayuda; one
  accent button (Run); icon rail with tooltips; side, right and bottom panels
  docked in pixels and remembered per project.
- The agent chat stays visible when switching side panels; in Diseño the right
  panel switches between Agente and Inspector.
- Moved the DeepSeek API key to Ajustes.
- The bottom panel has Problemas, Output, Terminal and Buscar tabs; the status
  bar shows the problem count and opens Problemas.
- Added `StudioUi` primitives (header, section, field, input, segmented, tab, icon
  button) so panels share one look.
- Fixed Spanish accents in Studio, designer and agent tool messages.
- Added English as a Studio language next to Spanish, selected in Ajustes and
  saved with the layout; `Loc.fs` holds the tables and a test checks coverage.
- Polished the Studio chrome: 4 px grid, `StudioType` scale with an 11 pt
  minimum, one icon size, the accent limited to Run, focus and the ember
  working dot, keycaps for shortcuts and a simpler API key section.

### AI

- Added `Fenix.Ai` contracts and ADR-0009 (`44eb91c`).
- Added an OpenAI-compatible chat provider (`10b2109`) and an Anthropic Messages provider (`ca053d5`).
- Added external agent adapters (`043d5cb`), ChatGPT plan sign-in (`dc1124b`),
  the credential policy and model catalog (`3203360`).
- Wired the `Fenix.Ai` suite into CI and the gates script (`5186913`).

### Engine

- Added the first engine slice on WebGPU (`70d4d10`).
- `ISceneRenderer` declares its `TargetFormat`, so a tone-mapped HDR scene can use
  an sRGB texture, and `WantsNextFrame`, so an animated scene drives its own frame
  loop at the display rate and an idle one costs nothing. The engine samples no
  longer keep a manual frame subscription.
- `App.withScene` draws a typed 3D scene behind a `Fenix.Desktop` app and hands it
  each new model on the render thread. `FENIX_CAPTURE_AT` with `FENIX_CAPTURE_PATH`
  takes one unattended window capture, scene included.

### Ecosystem, production and tooling

- Baseline build health: root solution build, gates script and CI building the root solution
  (`980dba0`, `fc0abae`), and a README and CONTRIBUTING truth pass (`c4f04f4`).
- Marked legacy roadmap documents as historical (`bd78927`).
- Published the ecosystem policy (`646d999`) and ADR-0010 on package naming and the dependency graph (`d77e6f7`).
- Added cancellable async commands and an HTTP sample (`32313f2`) and a samples gallery (`5cde0ef`).
- Added community baseline files, including the security policy (`5002f5f`).
- Added a CI matrix (`9ea2db9`) and performance budgets with benchmark CI (`3a39440`).
- Added release, community and dependency documentation: this changelog, the release
  checklist and versioning policy, third-party notices, the dependency policy, contribution
  and security guidance, and issue and pull request templates.
- Normalized repository formatting with Fantomas 6.0.4 (`921fa40`).

### Removed

- Deleted the v1 Silk backend (`f531496`) and the orphan `Fenix.Render` Types stub (`4054ebb`).
- Removed Skia from the rendering path (`4abc29e`).

### Fixed

- Fixed an sRGB scene texture being decoded twice when the UI composed it, which
  made the 3D scene look dark and washed out.

- Fixed layout invalidation and cache semantics (`dd80b4e`).
- Fixed IDE search after the shared editing core change (`4aa983c`).
- Fixed an infinite loop in `Paint.paint` when an element had more children than layout results.
- Fixed the saved theme being overwritten when a project opened.
