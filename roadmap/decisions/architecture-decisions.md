# Architecture Decision Records

> Format: one entry per decision. Status values: proposed, accepted, superseded.
> Decisions marked proposed are settled by the referenced roadmap task; the
> task must update the entry when it completes.

## ADR-0001 — F#-only first-party source

- Status: accepted; amended by ADR-0021 for bounded internal complements
  (2026-11-16).
- Context: Fenix defines itself as an F# toolkit; backend technologies
  (Skia, SDL, compilers, databases) are not F#.
- Decision: first-party source is F# by default. Third-party .NET dependencies
  are allowed only behind F#-facing abstractions and only in backend projects
  that implement framework interfaces. No XAML, CSS, JavaScript or C# in the
  product surface.
- Consequences: backends stay swappable; dependencies never leak their types
  into `Core`, `Layout`, `Dsl`, `Elmish` or `Controls` APIs. ADR-0021 defines
  the narrow exception for a bounded internal complement when an OS boundary
  requires it.

## ADR-0002 — SDL3 as the desktop platform backend

- Status: accepted (2026-09-13, `roadmap/architecture.md`); binding decision
  finalized 2026-10-17 by P1.T1.
- Context: Silk.NET coupled windowing, rendering and the event model. The
  `SDL3-CS` binding package ships managed assemblies only (no native binaries);
  the backend needs a bounded subset of the SDL3 API.
- Decision: desktop lifecycle, windows and input use SDL3 through a minimal
  hand-written P/Invoke layer (`SdlNative.fs`), owned by `Fenix.Platform.Sdl`.
  The `SDL3-CS` package is removed from the project and
  `Directory.Packages.props`. Event parsing is testable against raw buffers
  (P1.T8), which makes the direct layer verifiable. Silk is deleted, with no
  compatibility layer.
- Consequences: the direct layer must be kept aligned with the pinned SDL3
  version. The per-RID natives come from the `ppy.SDL3-CS` package since
  2026-12-24; its managed assembly is not referenced.

## ADR-0003 — Presentation is the only window-to-canvas bridge

- Status: accepted (`roadmap/architecture.md`).
- Context: the previous `IWindowHost`/`ISurface` design let the platform host
  own graphics contexts and renderer types.
- Decision: `Fenix.Presentation` defines `IPresenter`/`FrameInfo`; only
  presentation backends depend on both a platform backend and a renderer
  backend. Platform never references render; render never references platform.
- Consequences: a new platform or renderer composes through a new presenter
  project only.

## ADR-0004 — Skia presentation technique on SDL

- Status: accepted (2026-10-17, P1.T2).
- Context: Skia pixels must reach the SDL window with correct resize, flush and
  disposal; options are OpenGL-backed Skia contexts, software raster over the
  window surface, or SDL_GPU/Vulkan. The P1.T2 spike (throwaway project outside
  the repo, direct SDL3 P/Invoke, SkiaSharp 4.148.0, system SDL 3.4.16, Wayland
  and XWayland) proved the software raster path end to end at 800x600: 225
  distinct frames per 4.0 s (55.9 fps), byte-exact R/G/B channel order,
  working alpha and gradients (`screenshots/spike-skia-sdl.png`). An OpenGL +
  Skia GL path also ran (59.1 fps) but only when Skia builds its own loader;
  assembling the GL interface from `SDL_GL_GetProcAddress` delegates crashed in
  native Skia, and GL adds context and driver failure modes P1 does not need.
- Decision: the presenter presents with software raster:
  - one persistent native pixel buffer of `width * height * 4` bytes wrapped
    once by `SKSurface.Create(SKImageInfo(w, h, Bgra8888, Premul), buffer,
    w * 4)`; the Skia surface is created on first use and on resize, never per
    frame;
  - per frame: draw, flush, wrap the buffer with `SDL_CreateSurfaceFrom(w, h,
    SDL_PIXELFORMAT_BGRA32, buffer, w * 4)`, `SDL_BlitSurfaceScaled` it into
    the window surface with NULL rectangles, destroy the wrapper, then
    `SDL_UpdateWindowSurface` — exactly one present per frame;
  - on little-endian, `SDL_PIXELFORMAT_BGRA32` is SDL's alias of
    `SDL_PIXELFORMAT_ARGB8888` (memory order B,G,R,A), which matches Skia N32
    `Bgra8888` premultiplied; the legacy `SDL_PIXELFORMAT_BGRA8888` value must
    not be used;
  - resize recreates the buffer and the Skia surface from `SDL_GetWindowSize`;
    the window surface is re-fetched per frame because SDL invalidates it on
    resize/expose; frames are scheduled by invalidation (ADR-0005), not a busy
    loop.
- Fallback plan: if software presentation misses P7 budgets (large windows,
  high DPI), switch the presenter to OpenGL behind the same `IPresenter` seam:
  `SDL_WINDOW_OPENGL` window, `SDL_GL_CreateContext`, Skia's built-in
  `GRGlInterface.Create()`, `SKSurface.Create(GRContext,
  GRBackendRenderTarget, BottomLeft, Rgba8888)` over the default framebuffer,
  `Flush` and `SDL_GL_SwapWindow` per frame. Measured 59.1 fps on the dev
  machine; recorded as the P7 GPU candidate. SDL_GPU/Vulkan stays out of scope
  (manual Vulkan interop).
- Consequences: P1.T3–T6 implement the SDL presenter on this path with the
  buffer/resize ownership above; P1.T8 pins the presentation contracts
  headless; P7 benchmarks per-frame CPU cost and large-window throughput, where
  the GL path competes with software raster on numbers. Screen evidence was
  captured under XWayland because the desktop keeps unfocused Wayland windows
  behind maximized ones; the same binary presented without errors under the
  Wayland driver (55.8 fps).

## ADR-0005 — Invalidation-driven frame scheduling

- Status: accepted (`roadmap/architecture.md`).
- Context: an always-on render loop wastes power and CPU.
- Decision: frames happen only when invalidated. `RequestFrame` coalesces;
  a frame event clears pending state before consumers run, so invalidations
  during a frame schedule exactly one follow-up. Idle applications produce no
  frames. Elmish owns disposal order: subscriptions, presenter, windows, host.
- Consequences: runtime tests in P1.T8 pin this behavior.

## ADR-0006 — Control state ownership

- Status: accepted (2026-10-20, P2.T3).
- Context: controls hold ephemeral state (caret, scroll, dropdown open, drag)
  today through internal maps keyed inconsistently; `TextInput` currently keys
  state with its own text, breaking focus.
- Decision: ephemeral UI state lives in control state keyed stably; application
  data lives in the Elmish model; `Element` does not gain layout fields;
  controlled and uncontrolled use are both possible and documented.
- Consequences: affects every interactive control and the designer.

### State keys (P2.T3)

- A control's state key never contains model data that changes while the user
  interacts with it. In particular `TextInput` no longer derives its key from
  the typed text: an explicit `key` prop wins, otherwise the key derives from a
  stable property (`textInput.<placeholder>`; `textInput` when the placeholder
  is empty). The runtime focus manager compares keys across frames, so a text
  dependent key dropped focus on every keystroke.
- Controls without a built-in stable identity must be given an explicit `key`
  by the view; two controls that share a placeholder are the same focus target
  until one of them is keyed.
- The application owns the text and receives it through the control callback;
  the control owns caret, selection and horizontal scroll, keeps them in its
  render-closure session, and mirrors their initial values in `Extra` for
  tooling and tests. Focus, hover and other ephemeral interaction state are
  never written into the model.


## ADR-0007 — Dual interface: every IDE operation is a command

- Status: superseded by ADR-0026 (2026-12-21). Previously: accepted (2026-10-21, P4.T1).
- Context: the vision requires human/AI parity; today some operations exist
  only in the GUI and some only in scripts. Before P4.T1, export lived in the
  IDE update function, while validate/inspect/apply/export lived in
  `DesignCli` with a separate argument parser. Two code paths meant two
  behaviours to keep in sync.
- Decision: `Fenix.IDE.Commands` owns the only command registry. Every
  operation is a `Command` record with an id, a summary, typed parameter
  metadata, a validator and an executor; the UI and the CLI call
  `Registry.execute`. The initial P4.T1 surface is:

  | Id | Purpose |
  |---|---|
  | `project.open` | Read and normalize a design workspace document. |
  | `project.save` | Write a design workspace document atomically. |
  | `export` | Generate the F# view in memory (used by the IDE export action). |
  | `design.validate` | Validate a design document and report its node count. |
  | `design.inspect` | Return the normalized design document. |
  | `design.apply` | Apply document operations and save the result. |
  | `design.export` | Generate the F# view into a new file. |
  | `search` | Find literal text in a file with zero-based line/column. |

  Contract details:
  - Ids are stable, lower-case `<domain>.<action>` strings. `Registry.all` is
    ordered; `Registry.tryFind` is the lookup; `Registry.execute : string ->
    string -> Result<JsonElement, string>` takes raw JSON and returns raw JSON.
    `Registry.executeDetailed` additionally exposes the error code.
  - Parameters are a single JSON object. Each parameter declares a name, a
    type (`text`, `boolean` or `json`), whether it is required, and a
    description. Validation rejects unknown parameters, missing required
    parameters and wrong types before execution. `Execute` may therefore
    assume validated metadata. A command may add semantic validation (for
    example exactly one of `document`/`design`, or a non-empty query).
  - Results are deterministic: no timestamps, no random values, paths are
    absolute, line and column numbers are zero-based, and object property
    order is fixed by construction (`JsonObject` insertion order). Filesystem
    writes are the only side effects and are named in the command summary.
  - Envelope. Requests are one JSON object. Success is
    `{"ok":true,"command":"<id>","data":{...}}`. Failure is
    `{"ok":false,"command":"<id>","error":{"code":"<code>","message":"..."}}`.
    Error codes are `invalid_json`, `unknown_command`, `invalid_parameters`
    and `execution_failed`. Unhandled exceptions become `execution_failed`.
  - CLI. `Fenix.IDE commands` prints one `<id>\t<summary>` line per command.
    `Fenix.IDE command <id> '<json>'` writes the success envelope to stdout
    with exit code 0; it writes the failure envelope to stderr with exit code
    1. Missing or extra arguments to the command CLI are a usage error with
    exit code 2. `--help` prints the combined usage with exit code 0. The
    legacy `--design ...` entry keeps its existing output and 0/1 exit codes.
  - UI. `Ide.ExportFSharpCode` serializes the current designer root and calls
    `Registry.execute "export"`; the toolbar Export button dispatches that
    message. Menus and commands added later route through the registry rather
    than reaching into `update`; P4.T2 connects the remaining File/Edit/View
    menu placeholders.
  - Agents and the P5 AI layer call commands, never internal IDE functions.
    A user-facing operation without a command is incomplete: it ships with its
    command, its CLI-visible id and tests that exercise the registry. CLI tests
    and UI tests call the same handler.
- Consequences: command ids and the JSON envelope become a public contract;
  renaming requires an ADR or a compatibility alias. Additions are cheap
  because metadata, validation and listing come from one record. The command
  layer is thin: it composes existing designer and project code rather than
  reimplementing it (`DesignCli`, `DesignerSerializer`,
  `DesignerDocument`, `CodeGenerator`, `TextSearch`).
- Limitations at P4.T1: `project.open`/`project.save` operate on the current
  single-document design workspace (`MainForm.fenix.json`); the real project
  system, recent projects and workspace state arrive in P4.T3. `search` is
  literal substring matching within one file; regex and scope options wait for
  P4.T8. `design.apply` writes the document, while `export` is pure and
  `design.export` refuses to overwrite an existing output file.

## ADR-0008 — Compiler integration for Studio

- Status: superseded by ADR-0026 (2026-12-21). Previously: proposed; owned by P4.T5.
- Context: `FSharpCompiler` shells out to `dotnet build` and cannot produce
  located diagnostics; the editor needs completion, go-to-definition and
  fast feedback.
- Decision: TBD. Requirements: structured diagnostics with file/range/code;
  background and cancellable; crash-isolated from the UI; artifacts still
  produced by `dotnet` so builds match the command line.
- Consequences: decides the editor feature roadmap and CI smoke design.

## ADR-0009 — BYOK provider abstraction for the AI layer

- Status: superseded by ADR-0026 (2026-12-21). Previously: accepted (2026-10-17, P5.T1).
- Context: the vision requires any model, user-owned keys, local-first use and
  no resale of subscriptions. Consumers pay per token with their own API keys,
  run local models, or use a subscription only through an official provider
  flow; consumer subscriptions are not API credentials.
- Decision: BYOK only. The AI layer authenticates with user-supplied API keys
  or local endpoints; Fenix never resells, proxies or bundles provider access
  and assumes no subscription entitlement. `Fenix.Ai` defines the only contract
  above providers: provider-neutral system/user/assistant/tool messages,
  streaming events, tool definitions and results, usage, provider info and
  errors, with zero provider-specific types. OpenAI-compatible endpoints and
  Anthropic are the first providers; local servers (Ollama, llama.cpp, vLLM,
  LM Studio) are first-class through the same contract. Keys live in the OS
  keyring and never in project files or logs (P5.T4). No telemetry: data
  leaves the machine only in provider calls the user configured (ADR-0011).
  Subscription usage enters only through official provider flows (ADR-0013).
- Consequences: the agent layer stays provider-independent and providers can
  be added or swapped without contract changes; the evaluation harness
  compares providers on equal terms; plan-funded access remains an alternative
  to keys and local models, never a requirement.

## ADR-0010 — Ecosystem integration and package naming

- Status: accepted; implemented by P6.T8, used by P7.T2/P7.T3.
- Context: templates and samples must consume Fenix from a clean directory
  instead of project references. Published names, the runtime dependency graph
  and the meaning of each package must stay stable across releases.
- Decision:
  - Every first-party library publishes under the `Fenix.*` prefix with the
    same name as its assembly and root namespace. There is no second brand or
    `Fenix.Core.Abstractions` split.
  - The published graph is layered and acyclic:
    | Package | Depends on |
    |---|---|
    | `Fenix.Core` | none |
    | `Fenix.Layout` | Core |
    | `Fenix.Render` | Core |
    | `Fenix.Platform` | Core |
    | `Fenix.Presentation` | Core, Render, Platform |
    | `Fenix.Dsl` | Core, Layout, Render, Platform |
    | `Fenix.Controls` | Core, Layout, Render, Platform, Dsl |
    | `Fenix.Elmish` | Core, Layout, Render, Platform, Presentation, Dsl, Controls |
    | `Fenix.Designer` | Core, Layout, Render, Dsl, Controls |
    | `Fenix.Ai` | none (BCL only; BYOK providers are optional) |
  - Backends publish separately: `Fenix.Render.Skia`,
    `Fenix.Platform.Sdl`, `Fenix.Presentation.Skia.Sdl`. The test fake
    `Fenix.Platform.Headless` is published so downstream apps can test without
    a display.
  - Two convenience packages carry no code:
    `Fenix` references the abstraction stack (Core, Layout, Render, Platform,
    Presentation, Dsl, Controls, Elmish); `Fenix.Desktop` references `Fenix`
    plus the Skia/SDL backends. Apps that need a custom backend reference the
    abstractions, not `Fenix.Desktop`.
  - `Fenix.IDE` is the Studio application, not a library. It ships as a release
    artifact; it is not a NuGet dependency of user apps. Templates ship as
    `Fenix.Templates`. Samples and tests are never published.
  - All Fenix libraries use `net10.0`, MIT, symbols and source-link metadata,
    and lockstep versions during 0.x. Semver applies after 1.0; a breaking
    change to a package contract requires an ADR and a major version.
  - Native assets belong to the backend packages that own the dependency
    (SkiaSharp, SDL3). Fenix packages do not duplicate native binaries, and the
    `Fenix.Desktop` meta-package must not add assets of its own.
  - No core package may reference `Fenix.IDE`, templates, samples, or a
    database/web/serialization framework. Ecosystem integrations live in
    samples or thin optional packages, as recorded in `docs/ecosystem.md`.
- Consequences: templates consume package IDs rather than project paths;
  P7.T3 proves clean-directory restore. The meta-packages are convenience
  only, so backend swaps stay possible. Package naming changes now require an
  ADR amendment.
- Amendment (2026-12-04, local feed): the renderer is WebGPU, so the backend
  packages are `Fenix.Gpu`, `Fenix.Render.WebGPU` and
  `Fenix.Presentation.WebGPU.Sdl`. `Fenix.Terminal` is published because
  `Fenix.Controls` depends on it. `Fenix.Desktop` also carries `Fenix.Designer`
  so design-first apps get the design runtime; the code-free `Fenix` meta
  package is deferred until an app needs the abstractions without backends.
  Packages declare the lowest FSharp.Core of the SDK band (10.1.300). See
  `docs/packages.md`.
- Amendment (2026-12-13, .NET 11): packages and the repo use FSharp.Core
  11.0.102, the version `FSharp.Compiler.Service` 43.14.102 pins exactly, so
  there is one F# runtime across the toolkit, the IDE and the game.

## ADR-0011 — No telemetry by default

- Status: accepted.
- Context: developer tooling increasingly ships silent telemetry.
- Decision: Fenix sends nothing by default. Any future diagnostic reporting is
  explicit, opt-in and inspectable. Local logs are bounded and user-readable.
- Consequences: feedback relies on issues and the dogfooding workflow (P5.T14).

## ADR-0012 — Git baseline reset (2026-10)

- Status: accepted.
- Context: the `.git` directory lost its object database; history before
  2026-10-17 is unrecoverable from this checkout (audit F-05).
- Decision: re-initialize the repository at P0.T1, commit the audited tree as
  the baseline and tag it. Do not fabricate history.
- Consequences: all future work is traceable from the baseline; older material
  exists only as files, not as commits.

## ADR-0013 — ChatGPT plan usage via Sign in with ChatGPT

- Status: superseded by ADR-0026 (2026-12-21). Previously: proposed; owned by P5.T17.
- Context: since 2026-09-29 (DevDay), OpenAI officially supports spending an
  eligible ChatGPT Plus/Pro plan inside third-party apps through Sign in with
  ChatGPT plan usage, scope `chatgpt.tokens.use.direct`. The developer docs
  target open-source and locally hosted apps, which matches Fenix. Consumer
  subscriptions are still not API credentials for generic use.
- Decision: TBD. Constraints: use the official open-source OAuth flow with
  dynamic client registration and PKCE; persist a stable `ext_agent_host_id`;
  tokens in the OS keyring; plan-funded Responses API requests respect the
  documented constraints (`store: false`, `stream: true`, no explicit
  system-role items, no sampling fields, no unsupported tools); handle 429
  limits, 403 ineligibility and disconnects explicitly; revoke on sign-out;
  never enable credit auto-purchase; keep API keys and local models as
  first-class alternatives. Undocumented token reuse (for example reading a
  Codex CLI auth file) is not a supported integration path for Fenix.
- Consequences: P5.T17 delivers subscription usage without hacks; external
  agent adapters (P5.T16) cover subscription CLIs whose auth stays in the CLI.

## ADR-0014 — Native Wayland layer-shell is deferred

- Status: accepted; owned by P8.T6.
- Context: SDL3 already provides Wayland app windows through the same
  `IWindow` contract as X11, so ordinary Fenix apps run on Wayland without a
  Fenix-specific backend. The research note `roadmap/integration/wayland-native.md`
  targets a different product: panels, docks and launchers built on
  `wlr-layer-shell`, with `wl_shm` buffers and damage tracking. Implementing
  that now would add a second windowing backend, a wlroots-specific protocol
  surface, generated bindings and a compositor matrix that CI cannot exercise.
  None of the current roadmap products needs it; the app window path is the
  validated one.
- Decision: defer native Wayland layer-shell. Do not create
  `Fenix.Platform.Wayland` in P8. Keep Wayland as an SDL-selected backend for
  ordinary app windows and mark it experimental until P8.T1/T2-style
  validation is repeated on Wayland. Revisit only when all of these triggers
  hold:
  1. Fenix ships a shell/panel/dock/launcher product that requires
     layer-shell surfaces or exclusive zones.
  2. SDL cannot provide the required layer, anchor, keyboard-interactivity or
     damage behavior for that product.
  3. At least two downstream projects need the same capability.
  4. A maintainer can run a compositor matrix (sway, river, Hyprland or
     equivalent) and document manual validation.
  If triggered, the spike implements the existing `IWindow`/presenter
  contracts over `wayland-client` bindings plus layer-shell and `wl_shm`,
  reuses the Skia surface/damage primitives, and lands with a protocol/test
  note. It does not replace the SDL backend for normal windows.
- Consequences: no native Wayland code or CI work in P8; `docs/platforms.md`
  keeps Wayland experimental and the layer-shell note remains research input.
  The decision is cheap to revisit because the contracts already isolate a
  backend. Native portals (global shortcuts, screencopy) are out of scope until
  a product needs them.

## ADR-0015 — RTL and bidi layout are deferred

- Status: accepted; owned by P7.T6.
- Context: the layout engine exposes physical `Left`/`Right` edges and
  `TextAlign.Left|Center|Right`. Text is measured and wrapped on whitespace;
  shaping is whatever Skia's default font run provides. Correct RTL needs
  logical start/end resolution across layout, painting, hit testing, keyboard
  navigation, scrollbars, icons and text shaping with bidi runs. A partial
  implementation that flips only some edges is worse than no claim.
- Decision: do not claim RTL support in 0.x. Keep user-visible strings
  app-owned and default to English. When adding layout props, prefer names that
  can map to logical start/end later. Revisit when all of these hold:
  1. an application or downstream user needs Arabic, Hebrew, Persian or another
     RTL locale;
  2. a shaping path is selected (Skia text shaping or a HarfBuzz binding) and
     tested with mixed-direction text;
  3. the layout engine can resolve logical start/end per node without breaking
     existing physical props;
  4. keyboard navigation, selection, scrollbars and icon mirroring have a test
     matrix.
- Consequences: no RTL code in P7. `docs/i18n.md` states the limitation. A
  future ADR will define the logical-edge model and the shaping dependency;
  until then, new features must not pretend that `TextAlign.Right` is RTL.

## ADR-0016 — WebGPU is the native rendering backend; FreeType owns text

- Status: accepted; first slice implemented (2026-10-30).
- Context: Fenix started with SkiaSharp as its only rasterizer. Skia owns its
  own GPU context, cannot share a frame with an engine renderer, and hides the
  pipeline state a 3D renderer needs. The product direction requires UI, 2D and
  3D to draw into one device and one command submission, with deterministic
  headless captures and first-party F#/WGSL code.
- Decision: WebGPU (wgpu-native through `Silk.NET.WebGPU`) is the native
  rendering backend. The stack is split into three layers:
  1. `Fenix.Gpu`: instance, optional surface, adapter, device/queue, buffers,
     textures, samplers, WGSL shader modules, bind groups, pipelines, surface
     configuration, `ReadTexture`/`WriteTexture` with 256-byte row alignment.
  2. `Fenix.Render.WebGPU`: the `ICanvas` implementation (SDF rounded
     rectangles, gradients, shadows, scissor clips, 2D transforms) plus
     FreeType glyph rasterization and a glyph atlas. Fonts are discovered
     through fontconfig with explicit fallbacks.
  3. `Fenix.Presentation.WebGPU.Sdl`: SDL3 surface extraction (Wayland, Xlib,
     Win32), swapchain acquisition, resize/surface-loss handling, and a
     presenter that records the scene and the UI into one encoder.
  Skia remains as a reference and test backend during migration, not as a
  runtime dependency of the new stack. It is removed once parity is reached.
- Consequences: `Silk.NET.Core`, `Silk.NET.WebGPU` and
  `Silk.NET.WebGPU.Native.Wgpu` are backend dependencies of `Fenix.Gpu` only;
  no Silk or WebGPU handle crosses above that project. Text is FreeType, not
  Skia. Shaders are WGSL written in F# source. `Render.run` does not change:
  composition happens inside the presenter. Headless tests can create a
  `GpuContext` without a surface, render to a texture and read it back.

## ADR-0017 — The engine is a separate solution that composes through Fenix

- Status: accepted; first slice implemented (2026-10-30).
- Context: the next product milestone is a game engine with unified 2D/3D,
  near-AAA fidelity, scale and tooling as long-term peers, and a UI editor
  built with Fenix itself. Engine code must stay F#-only as well.
- Decision: the engine lives in `engine/` in the same repository and builds on
  Fenix instead of forking it:
  1. `Fenix.Engine.Core` has no GPU dependency. It defines `Camera`,
     `Transform`, `Mesh`, `Material`, `SceneObject`, `Scene`, built-in meshes
     and `System.Numerics`-based math helpers. Gameplay, assets and tools grow
     here without depending on WebGPU.
  2. `Fenix.Engine.Render.WebGPU` implements `ISceneRenderer` with WGSL
     pipelines for the sky, procedural grid and shaded meshes, depth testing,
     a mesh cache and dynamic per-object uniforms.
  3. `engine/samples/Sample.Scene3D` is the first milestone: an animated 3D
     scene with a Fenix UI overlay, available as a window and as an offscreen
     PNG capture.
  A scene is a pure function `TimeSpan -> Scene`. The renderer owns only GPU
  resources; simulation state never leaks into it. The presenter passes a
  `SceneFrame` containing the shared encoder, offscreen target, size, timestamp
  and elapsed time, so the scene and UI use one device and one submission.
  The scene renders to an offscreen texture; `ICanvas.Clear` samples that
  texture as the frame background, which keeps `Render.run` unchanged.
- Consequences: deterministic scenes are reproducible frame by frame and can
  be verified without a window. Later engine layers (ECS, animation, assets,
  physics, editor) build above `Fenix.Engine.Core` without touching the
  renderer. The engine solution and `Fenix.slnx` both build the samples, so
  regressions surface in the normal build.

## ADR-0018 — The semantic tree is the platform-neutral accessibility source

- Status: accepted; semantic tree implemented, platform bridges deferred (2026-11-11).
- Context: P10.G3 adds typed `Semantics` on `Element`. Screen readers on each
  OS expect their own protocol, and AI agents need the same information as a
  deterministic machine interface.
- Decision: `SemanticTree.build` (Element tree plus layout to role, name,
  value, state, bounds and children, with ids reusing control keys or tree
  paths) is the single platform-neutral source. Its JSON form is the agent
  interface. Native bridges are future platform-layer adapters that only
  consume the tree: AT-SPI over D-Bus on Linux, UI Automation on Windows and
  NSAccessibility on macOS. They live beside `Fenix.Platform.*`, never in
  `Fenix.Dsl` or `Fenix.Controls`, and no control may depend on a bridge.
  No bridge is implemented in P10.
- Consequences: controls declare meaning once; adding a platform means writing
  one adapter plus focus and action routing, not touching controls. Tree
  snapshots, the keyboard audit and the contrast audit are tested without any
  OS accessibility stack.

## ADR-0019 — Design documents are rendered by one runtime, including Studio itself

- Status: superseded by ADR-0026 (2026-12-21). Previously: accepted; implemented for `Sample.Counter` and the Studio shell (2026-11-13).
- Context: the designer had its own interpreter while applications were
  hand-written F#. The two views drifted, and static code generation could not
  represent runtime bindings, actions or named slots. A design document that the
  application does not render is a mock, not a source of truth.
- Decision: design-first applications load a `.fenix.json` document and render
  it with `Fenix.Designer.DesignRuntime`. The runtime receives `values`,
  `onAction` and `slots`, and resolves semantic theme tokens (`$background`,
  `$accent`, `$toolbarHeight`, ...). `DesignerCanvas` uses the same runtime and
  only adds selection/hover/drop decoration. `CodeGenerator` stays available for
  static export but rejects designs that depend on runtime behavior instead of
  producing a different UI.
  `src/Fenix.IDE/Studio.fenix.json` defines the Studio shell (menubar, toolbar,
  rail, workspace, status) and the IDE supplies those regions as slots. When the
  IDE project is open, the running shell reads the live designer root so edits
  are visible immediately.
- Consequences: preview and runtime cannot drift for supported properties;
  themes apply to designs through tokens; dynamic panel content stays in F# and
  crosses the boundary through named slots. Design-first apps depend on
  `Fenix.Designer` until the runtime is split into a lighter `Fenix.Design`
  assembly. Arbitrary code-first projects still require an explicit migration;
  reverse-engineering F# is not part of this decision.

## ADR-0020 — Agents edit through typed commands and verify by semantic inspection

- Status: superseded by ADR-0026 (2026-12-21). Previously: proposed; implementation plan P5.T18-P5.T24 (2026-11-15).
- Context: Fenix has deterministic verifiers (FCS, build, tests, design
  transactions, semantic tree, golden frames) but the agent loop does not use
  them as one closed system. Agent file tools can edit `.fenix.json` directly,
  the tool list is written beside `Commands.Registry` instead of derived from it,
  and `capture_ui` only understands Fenix Studio. A generated UI change can
  therefore be reported as complete without the agent ever observing the app.
- Decision:
  1. A Fenix application exposes a standard headless inspection mode
     (`--fenix-inspect <json>`) through `Fenix.Elmish.Render`; the report wraps
     the existing `SemanticTree` with theme, size, measurement kind and optional
     capture/golden status. The semantic tree, not a screenshot, is the primary
     model-visible verification. Captures and goldens are human evidence and
     deterministic regression checks.
  2. The design action space is a typed catalog (`DesignCatalog`) and a JSON
     schema command (`design.schema`). Agent writes to `.fenix.json` are only
     allowed through `design.apply`; generic patch/create tools reject design
     documents in agent mode.
  3. Agent tools are generated from an explicit allowlist over
     `Commands.Registry`; the registry remains the single operation source
     described by ADR-0007. A new capability must not be implemented twice.
  4. Goal Mode completion is evidence-aware: build, tests, design validation and
     UI inspection are required when the corresponding change type applies.
  5. Prompt, model or provider changes are evaluated with a repeatable task
     suite before being treated as improvements.
- Consequences: the loop becomes more constrained and easier to verify; agents
  need a schema and inspection round-trip instead of arbitrary JSON edits;
  screenshots remain review artifacts rather than a vision requirement;
  `inspect_app` executes candidate code in the task worktree with the same user,
  so worktree isolation and human apply remain mandatory. The first
  implementation covers Fenix apps that render through `Fenix.Elmish.Render`;
  other apps need their own inspection adapter.

## ADR-0021 — F# is the product surface; internal complements are allowed

- Status: accepted (2026-11-16).
- Context: ADR-0001 required all first-party source to be F#. The real product
  requirement is narrower and stronger: a Fenix user must only see F#, install
  nothing extra and never manage a second runtime. The team and its agents may
  need another language for a bounded OS boundary where F# is unsafe or
  impractical. PTY allocation is the immediate case.
- Decision: F# remains the default and the only user-facing language. Public
  APIs, the DSL, controls, the IDE, samples, templates, documentation and the
  command surface are F#. A non-F# first-party component is allowed only when
  all of these hold:
  1. it is a bounded OS or toolchain boundary, not product logic;
  2. it has no public API and leaks no native types or handles upward;
  3. it ships with Fenix, so the user installs and configures nothing extra;
  4. it is recorded in an ADR with alternatives, tests, packaging and a
     support matrix;
  5. F# remains usable when the component is unavailable, with an explicit
     error instead of a silent fallback.
  C# and JavaScript are allowed only under the same rule. JavaScript is never
  part of the runtime surface. A complement must not become a second platform
  or a second way to build Fenix applications.
- Consequences: ADR-0001 is amended, not repealed. F# stays the default and a
  non-F# component needs a written justification. The terminal PTY helper is
  the first candidate and is defined by ADR-0022. A component that fails its
  gate is removed or replaced behind the same F# contract.

## ADR-0022 — The embedded terminal is a VT emulator over a native PTY

- Status: superseded by ADR-0026 (2026-12-21). Previously: accepted; implemented base 2026-11-17. Linux is validated end to end;
  Windows and macOS are compile-verified and still need runtime smoke runs.
- Context: Studio needs a terminal for interactive commands. `ProcessRunner`
  redirects pipes, which is correct for build/run logs but cannot provide a
  TTY, line discipline, job control, resize signals or full-screen programs.
  Embedding a browser terminal would add a non-F# runtime to the product
  surface. A native terminal widget per OS would fragment the canvas, theming
  and input model.
- Decision:
  1. The terminal is a bottom-panel surface in Studio with multiple sessions
     and an F# VT emulator. It is not a shell-only log view and it does not
     embed a browser or a native terminal widget.
  2. `Fenix.Terminal` owns the parser, screen buffer, scrollback, colors, key
     encoding and the `ITerminalHost`/`ITerminalSession` contract. It references
     `Fenix.Core` and the input enums in `Fenix.Platform`.
  3. `Fenix.Terminal.Pty` implements the contract by launching a small Zig
     helper, `fenix-pty`, through a versioned stdin/stdout protocol. The helper
     owns POSIX PTYs on Linux/macOS and ConPTY on Windows. It is built with
     Vezel.Zig.Sdk, ships with Fenix and is invisible to the user.
  4. `Fenix.Controls.TerminalView` paints immutable snapshots through the
     existing `RenderCallback`; `Fenix.IDE.TerminalRuntime` owns sessions,
     threading, coalescing and cleanup.
  5. The terminal is human-first. No `terminal.send` command or model-driven
     shell is exposed in the first version. A future `run_in_terminal` tool is
     a separate security decision with an allowlist and human approval.
  6. A bounded native helper is preferable to unsafe `fork()` calls from a
     multi-threaded .NET process. If the Zig SDK integration fails its T0 gate,
     the same contract is implemented with F# P/Invoke; the public design does
     not change.
- Consequences: the product surface stays F#; the helper is one auditable local
  process per session with no network access. Packaging adds a per-RID native
  artifact and a build-time Zig SDK dependency, which P7 must sign and ship.
  Windows and macOS remain unverified until the smoke runs in
  `docs/terminal.md` pass on those systems.

## ADR-0023 — Android head uses .NET Android with Choreographer and WebGPU Vulkan

- Status: accepted (2026-12-08).
- Context: Fenix needs an Android head whose apps feel native, launch fast,
  pace frames at the display refresh rate without polling, handle soft
  keyboards and display cutouts cleanly, and reuse the shared WebGPU renderer
  over Vulkan without leaking Android types into shared layers.
- Decision:
  1. `Fenix.Platform.Android` (`net11.0-android`) implements `IWindow`,
     `IDispatcher`, `IFrameScheduler`, `IClipboard`, `ITextInputService`, and
     `FenixActivity` directly over `Android.App.Activity`, `SurfaceView`,
     `Choreographer.IFrameCallback`, `WindowInsets`, `MotionEvent`, and
     `BaseInputConnection`, referencing only `Fenix.Core` and `Fenix.Platform`.
  2. `Fenix.Elmish.Render` exposes non-blocking `attach` / `attachWithTheme`
     entry points alongside `run` / `runWithTheme`, handles `SurfaceChanged`
     and `ApplicationEvent` lifecycle signals, applies `WindowMetrics.SafeArea`
     insets, and implements touch slop disambiguation, no-sticky-hover touch
     routing, and exponential-decay fling scrolling (`TouchScroll`).
  3. `Fenix.Presentation.WebGPU.Android` bridges `AndroidWindow.NativeSurface`
     to `GpuSurface` via `ANativeWindow_fromSurface` and
     `SurfaceSource.AndroidNativeWindow`, keeping `GpuDevice` alive across
     surface loss/recreation and rendering at 1:1 native pixels (`Supersample = 1f`,
     `PreferSrgb = false`).
  4. Native Android binaries (`libwgpu_native.so`, `libfreetype.so`) are
     bundled per ABI via `<AndroidNativeLibrary>` in
     `Fenix.Presentation.WebGPU.Android` using `scripts/fetch-android-natives.sh`.
  5. Android projects live in `Fenix.Android.slnx` outside `Fenix.slnx` so
     desktop CI/builds remain unaffected when the `.NET` `android` workload is
     not installed.
- Consequences: shared Fenix Elmish apps run on Android with the same DSL,
  layout, controls, and WebGPU renderer. Building or deploying Android binaries
  requires the `.NET 11` `android` workload, an Android SDK (`ANDROID_HOME`),
  and native `.so` libraries populated by `scripts/fetch-android-natives.sh`.

## ADR-0024 — Themes derive from a palette; design-system blocks live in Controls

- Context: FootballEngine, the first large app on Fenix, kept its own colour
  globals, rebuilt a `Theme` 47 times per frame to feed controls that took a
  `theme` argument, re-implemented buttons with string variants, and copied
  cards, stat tiles, banners and headers into every page.
- Decision:
  1. `ThemePalette` holds the base colours and font families;
     `Theme.fromPalette` derives every control style from it. Recipes derive a
     palette (`ThemeRecipe.palette`) and go through the same function, so a
     brand palette and a stock recipe produce equally complete themes.
  2. Semantic colour is a `Tone`; button styles are `theme.Buttons` indexed by
     `ButtonVariant`.
  3. Every control reads the injected theme. No control takes a `theme`
     argument and none pins `Element.Theme`.
  4. Controls never force a `Key` derived from their label: identity follows
     tree position unless the caller passes `key`.
  5. Generic display blocks (`Card`, `Panel`, `Stat`, `Badge`, `Banner`,
     `EmptyState`, `PageHeader`, `SectionHeader`, `KeyValue`, `Divider`,
     `Label`) are part of `Fenix.Controls`. Theme defaults apply only where the
     caller set nothing, so props always win.
- Consequences: apps describe a palette once and compose shared blocks; a
  theme switch reaches every control. Typed reads of `Element.Extra` go through
  `ElementExtra`; replacing the extension bag with typed fields is deferred
  until a concrete bug or measurement justifies the churn.

## ADR-0025 — Engine services proven by FootballEngine move into Fenix

- Context: FootballEngine's 3D viewer is built on `Fenix.Gpu` primitives rather
  than on `SceneRenderer`. It kept generic pieces of its own: frame pacing with
  no GPU timing, WGSL assembled by string concatenation and text substitution,
  a hand-kept uniform offset table checked by parsing WGSL in a test, per-format
  binary readers that throw, and a goal-net cloth solver mixed with goal
  geometry.
- Decision:
  1. `Fenix.Gpu` measures GPU time per pass with timestamp queries
     (`GpuPassTimer`). Readback is asynchronous over a ring of slots and never
     blocks a frame. The tick period is calibrated against the CPU clock,
     because the bundled runtime exposes none. `FrameTiming`,
     `FrameTimingWindow` and `FrameRateMeter` carry the per-frame report; they
     are plain data in `Fenix.Render`, so app state can hold them without a
     GPU dependency.
  2. `ShaderLibrary` composes named WGSL modules with `#import`. It passes
     F# values as typed `const` declarations and maps compiler locations back
     to the module and line. `UniformLayout` computes uniform offsets from
     WGSL's layout rules and generates the WGSL struct from the same
     description.
  3. `Fenix.Engine.Core` reads assets through `AssetFile.readVerified` and
     `ChunkFile`, a versioned, checksummed, 16-byte-aligned chunk container.
     Failures are `AssetError` values.
  4. `Cloth` is a general position-based Verlet solver with swept-sphere and
     upright-cylinder colliders that allocates nothing per step; consumers keep
     only their topology and forces.
- Consequences: renderer budgets can be stated in measured GPU milliseconds.
  Shader and uniform mismatches fail at composition or construction instead of
  rendering garbage. `SceneRenderer` stays the reference renderer for samples;
  a frame graph that allocates transient targets is deferred until GPU timings
  show it is needed.

## ADR-0026 — Fenix is a UI toolkit and an engine, without its own tools

- Status: accepted (2026-12-21).
- Context: Fenix also carried a visual designer, the Studio IDE, an AI layer and
  an embedded terminal. Their source was removed when the repository was focused
  on libraries (`e57fd3a`), but the plans, guides and agent instructions still
  presented them as the product. Existing editors and agents already work on
  Fenix apps, and the capabilities that proved useful came from building
  FootballEngine.
- Decision:
  1. Fenix ships the UI toolkit and the 2D/3D engine. The designer, Studio, the
     AI layer and the terminal are out of scope and are not planned.
  2. ADR-0007, ADR-0008, ADR-0009, ADR-0013, ADR-0019, ADR-0020 and ADR-0022 are
     superseded. Where ADR-0010 and ADR-0021 name the removed packages or the
     terminal helper, that part no longer applies.
  3. Phases P3, P4 and P5 are cancelled and their numbers are not reused.
  4. General controls that Studio used (`CodeEditor`, `DiffViewer`,
     `OutputPanel`, `SearchPanel`, `DocumentTabs`, `TreeView`) stay in
     `Fenix.Controls`. `StudioIcon` and `Theme.Terminal` are deleted;
     `Fenix.Icons` is the icon source.
- Consequences: views are written in F# with no design document or generated
  code. New toolkit work is justified by an app that needs it. The removed plans
  and source remain in the git history.

## ADR-0027 — Audio is a small software mixer behind a platform contract

- Status: accepted (2026-12-22).
- Context: FootballEngine needed match sounds and Fenix had no audio. SDL3, which
  Fenix already ships, opens a device and takes samples, but does not mix.
- Decision:
  1. `Fenix.Platform` owns `AudioClip`, `AudioMixer` and the `IAudioOutput`
     contract. The mixer is F#, plays mono clips with gain, pan, pitch and loop,
     allocates nothing while it renders and limits its output.
  2. `Fenix.Platform.Sdl` owns `SdlAudioOutput`, which feeds the mixer to the
     default device from its own thread. A machine without a device gets an
     `Error` with the reason, never an exception.
  3. File decoding, music streaming and effects wait for an app that needs them.
- Consequences: no new dependency. Mixing is tested without a sound card.

## ADR-0028 — Games read raw devices, and a UI that did not change is not painted again

- Status: accepted (2026-12-24).
- Context: StrikeSharp, a first-person shooter, is the second game on Fenix. UI
  input events have no key release and give absolute pointer positions, every
  scene frame painted the whole UI again, and the surface always waited for the
  display.
- Decision:
  1. `IDeviceInput` is a second, optional contract next to `IWindow`: relative
     unaccelerated motion, key and button releases, and the time of each
     transition, read from a queue. While the pointer is captured the device
     events reach only that queue. `InputEvent` does not change.
  2. The scene is composed straight into the surface and the UI over it. The
     painted UI is kept, and a frame that only the scene asked for
     (`ISceneFrames`) composes it again without running the view, the layout or
     the paint (`IRetainedPresenter`). A UI that blurs or blends with its
     backdrop is still painted with the scene.
  3. `PresentPreference` picks VSync, low latency or immediate presentation with
     a fallback, and a frame limit paces a scene. `App.withPresentation` reads
     both from the model.
- Consequences: a control that animates must request its frames with
  `IWindow.RequestFrame`, as before; frames requested by the scene do not repaint
  it. VSync stays the default.

## ADR-0029 — Fenix owns its WebGPU bindings and ships wgpu-native itself

- Status: accepted (2026-12-25). Replaces the binding and packaging part of the
  WebGPU backend decision, which used `Silk.NET.WebGPU`.
- Context: Silk.NET 2 is in maintenance and pins a wgpu-native release from 2024.
  Its types reached every consumer of `Fenix.Gpu`, so the two games depended on
  it too.
- Decision:
  1. `scripts/generate-webgpu.fsx` generates `WebGpu.fs` from the C headers kept
     in `native/webgpu`. `scripts/update-wgpu.sh` moves the pinned version,
     checksums and headers together.
  2. The build takes the native library from the wgpu-native release, checked
     against its checksum, and `Fenix.Gpu` packs it for each runtime.
  3. Native names stay inside `Fenix.Gpu`. Consumers see Fenix's own enums and
     types.
  4. Shaders are created without wgpu's loop counter and with its bounds checks.
     The counter makes an endless loop end; it cost about 1 ms of GPU time per
     frame in StrikeSharp. Shaders are first-party, so an endless loop is our own
     bug to fix.
- Consequences: an update of wgpu is a script and the errors the compiler lists.
  Fenix must follow header changes itself. Running a shader from somebody else
  would need the counter back.

## ADR-0030 — A frame is data

- Status: accepted (2026-12-25).
- Context: both games kept their own order of passes, render targets, resize
  code, timers and rules about who draws what before whom.
- Decision:
  1. A frame is a list of `FramePass` values that name what they read and write.
     `FrameGraph.Create` is pure and rejects a wrong frame with a typed error.
  2. `FrameRenderer` owns transient textures, shares their memory, decides what
     is stored, and times stages. It describes the frame again only when the key
     the game gives it changes.
  3. How long contents live is part of the texture (`Transient`, `Redrawn`,
     `Kept`, `Output`), because a pass may only skip drawing what survives.
  4. Passes run in the order written. The graph checks the order, it does not
     choose it: the order of a frame should be readable in the source.
- Consequences: shadow and output blocks return passes instead of being called at
  the right moment. There is one description for running, timing and inspecting.

## ADR-0031 — Frames are captured from Fenix's own commands

- Status: accepted (2026-12-25).
- Context: finding a wrong pixel or a slow pass meant running the game up to that
  moment, or an external debugger that knows nothing about Fenix.
- Decision:
  1. `GpuEncoder` keeps its commands as values until submission. A capture writes
     those values, the objects they use and the contents the frame depends on.
  2. The file is a zip of JSON, WGSL text and raw data, so it can be read and
     edited with common tools. F# types are written by their shape, so a new
     field of a spec is captured without more code.
  3. There is a format version and no conversion between versions: a capture is a
     tool for today, not an asset.
- Consequences: replays give the same bytes on the same machine, which tests
  hold. Other GPUs may differ in rounding. Contents of multisampled and stencil
  textures cannot be saved, and the capture says so.

## ADR-0032 — Detail follows the picture

- Status: accepted (2026-12-26).
- Context: FootballEngine drew six million triangles for a view of its stands and
  estimated ambient occlusion for every pixel at full size. On a mid-range card
  (RX 5500) that alone kept it under 80 frames a second at 2560x1440.
- Decision:
  1. Levels of a mesh are index buffers over its own vertices
     (`MeshSimplifier`), each with its error in metres. `DetailLevel` picks one by
     how many pixels that error covers. Distances are not part of the contract:
     they are wrong as soon as the lens or the resolution changes.
  2. `HdrOutputPass` estimates occlusion at half size in passes of its own and
     enlarges it by depth. `Prepare` returns those passes with the bloom's.
- Consequences: levels are built when a mesh loads (a tenth of a second for the
  whole crowd of FootballEngine), not stored in assets. Occlusion finer than two
  pixels is lost.

## ADR-0033 — Documents place their own letters

- Status: accepted (2026-12-27).
- Context: `DrawText` rounds the size of a font to whole pixels and takes hinted
  widths, which is right for interfaces. A word processor on Fenix needs lines
  that break in the same place at every zoom, in a browser and on paper, and
  kerning and ligatures.
- Decision:
  1. `GlyphRun` carries glyph numbers and their places. Canvases implement
     `IGlyphCanvas` and may not adjust them, beyond choosing which pixels to
     light. `DrawText` does not change.
  2. Shaping is managed code in `Fenix.Fonts` instead of HarfBuzz, so it runs in
     a browser without native linking. It covers alphabets whose letters do not
     change with their neighbours: Latin, Greek, Cyrillic, Armenian and Hebrew
     without points. Contextual lookups, Arabic joining and Indic scripts are
     missing.
  3. Only TrueType outlines are used, which every renderer can draw and a PDF can
     embed.
- Consequences: over 84 fonts and ten texts the result was the same as
  HarfBuzz's with `calt` and `mkmk` off, except for how two old fonts split the
  space of a pair. The browser draws outlines itself, without its own hinting.

## ADR-0034 — Direct3D 12 on Windows, and one turn for scene and UI

- Status: accepted (2027-01-01).
- Context: with a limit of 400 frames a second, StrikeSharp showed a 99th percentile between frames of 4 to 9 ms
  while the CPU and the GPU had time to spare. Two causes were measured on an RX 5500 XT:
  1. Under Vulkan the same work took the card 1.0 ms and 3.2 ms in turns, in a smooth wave of about 40 ms. Without
     a limit it stayed at 1.0 ms: the driver lowers the clock of a card that rests between frames. Under Direct3D 12
     the time does not move, with or without a limit.
  2. A UI that changed asked for a frame of its own at once. It came half a millisecond after the last one and the
     next was two late.
- Decision:
  1. On Windows `GpuDevice` asks for Direct3D 12 first and for any other backend when there is none.
     `FENIX_GPU_ADAPTER` still chooses. Each try opens an instance with that backend alone, so the drivers of the
     others are not even loaded: `Fenix.Render.Tests` had died twice inside `amdvlk64.dll` (0xc0000409, at the same
     address), a driver that an instance with every backend loads even to draw with Direct3D 12.
  2. While a scene with a frame limit is waiting for its turn, the UI goes in that same frame
     (`FramePace.remaining`).
- Consequences: the 99th percentile went to 2.51 ms. A change of the UI over a scene with a limit may show up to one
  frame later. The golden images pass on both backends.

## ADR-0035 — Games prepare their content with Fenix

- Status: accepted (2027-01-01).
- Context: each game had its own way to compress textures and to pack what it ships. StrikeSharp had a BC3 and BC5
  encoder of its own, FootballEngine ships images without compressing, and both called `dotnet publish` by hand.
- Decision:
  1. `Fenix.Engine.Content` compresses for the GPU while a game is built, never while it runs: BC7 for colour and
     data, BC5 for normals, BC4 for one channel. A game reads the blocks as they go to the card.
  2. A recipe in the repository names every image, where it comes from and its SHA-256, so anyone can make the same
     files again.
  3. `ChunkFile` packs chunks without loss with Brotli, in blocks of 1 MB that are read in parallel. Each block tries
     its bytes as they are, by columns, and by columns as differences, and keeps the smallest. Brotli comes with
     .NET; there is no Zstandard in the version in use.
  4. `fenix publish` is the only way to package: .NET inside, compiled ahead of time, no symbols, one archive. It
     replaces only folders that it made.
- Consequences: BC formats lose a little by nature. `fenix textures` prints how much for each file, in decibels, and
  what comes after them loses nothing. Cards may read BC4 and BC5 up to 2.3 levels of 255 away from the
  encoder, because they interpolate with fewer bits; BC7 is exact.
