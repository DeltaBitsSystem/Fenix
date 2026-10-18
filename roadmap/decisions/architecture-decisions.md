# Architecture Decision Records

> Format: one entry per decision. Status values: proposed, accepted, superseded.
> Decisions marked proposed are settled by the referenced roadmap task; the
> task must update the entry when it completes.

## ADR-0001 — F#-only first-party source

- Status: accepted.
- Context: Fenix defines itself as an F# toolkit; backend technologies
  (Skia, SDL, compilers, databases) are not F#.
- Decision: all first-party source is F#. Third-party .NET dependencies are
  allowed only behind F#-facing abstractions and only in backend projects that
  implement framework interfaces. No XAML, CSS, JavaScript or C# in first-party
  source.
- Consequences: backends stay swappable; dependencies never leak their types
  into `Core`, `Layout`, `Dsl`, `Elmish` or `Controls` APIs.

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
- Consequences: SDL3 natives come from the system on Linux development
  machines (`libSDL3.so`); a clear missing-library error and per-RID native
  packaging are required before shipping (P7); the direct layer must be kept
  aligned with the pinned SDL3 version.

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

- Status: proposed; owned by P1.T2.
- Context: Skia pixels must reach the SDL window with correct resize, flush and
  disposal; options are OpenGL-backed Skia contexts, software raster over the
  window surface, or SDL_GPU/Vulkan.
- Decision: TBD by P1.T2. Requirements: presents to the window, survives resize
  without recreating resources per frame, has a documented fallback that works
  without GPU assumptions.
- Consequences: the chosen technique shapes P7 performance budgets.

## ADR-0005 — Invalidation-driven frame scheduling

- Status: accepted (`roadmap/architecture.md`).
- Context: an always-on render loop wastes power and CPU.
- Decision: frames happen only when invalidated. `RequestFrame` coalesces;
  a frame event clears pending state before consumers run, so invalidations
  during a frame schedule exactly one follow-up. Idle applications produce no
  frames. Elmish owns disposal order: subscriptions, presenter, windows, host.
- Consequences: runtime tests in P1.T8 pin this behavior.

## ADR-0006 — Control state ownership

- Status: proposed; owned by P2.T3 (informed by P2.T5).
- Context: controls hold ephemeral state (caret, scroll, dropdown open, drag)
  today through internal maps keyed inconsistently; `TextInput` currently keys
  state with its own text, breaking focus.
- Decision: TBD. Constraints: ephemeral UI state lives in control state keyed
  stably (user `Key` or stable node path); application data lives in the
  Elmish model; `Element` does not gain layout fields; controlled and
  uncontrolled use are both possible and documented.
- Consequences: affects every interactive control and the designer.

## ADR-0007 — Dual interface: every IDE operation is a command

- Status: proposed; owned by P4.T1.
- Context: the vision requires human/AI parity; today some operations exist
  only in the GUI and some only in scripts.
- Decision: TBD. Constraints: commands have ids, JSON-serializable parameters,
  validation, deterministic results and stable exit codes; the UI and the CLI
  call the same handlers; new features ship with their command.
- Consequences: the AI layer (P5) consumes commands only; testability improves.

## ADR-0008 — Compiler integration for Studio

- Status: proposed; owned by P4.T5.
- Context: `FSharpCompiler` shells out to `dotnet build` and cannot produce
  located diagnostics; the editor needs completion, go-to-definition and
  fast feedback.
- Decision: TBD. Requirements: structured diagnostics with file/range/code;
  background and cancellable; crash-isolated from the UI; artifacts still
  produced by `dotnet` so builds match the command line.
- Consequences: decides the editor feature roadmap and CI smoke design.

## ADR-0009 — BYOK provider abstraction for the AI layer

- Status: proposed; owned by P5.T1.
- Context: the vision requires any model, user-owned keys, local-first use and
  no resale of subscriptions.
- Decision: TBD. Constraints: provider-neutral contracts; OpenAI-compatible
  endpoints and Anthropic as first providers; local servers first class; keys
  in the OS keyring; no telemetry; subscription usage enters only through
  official provider flows (see ADR-0013).
- Consequences: the agent layer stays provider-independent; evaluation harness
  compares providers.

## ADR-0010 — Ecosystem integration and package naming

- Status: proposed; owned by P6.T8.
- Context: Fenix must not reinvent NuGet, builds, web servers, databases or
  serialization, but published package names and the runtime dependency graph
  must be decided once.
- Decision: TBD. Constraints: libraries integrate ecosystem packages behind
  thin F# seams; no new package manager, build system or database; published
  names follow `Fenix.*` with stable meaning per package.
- Consequences: templates and samples depend on this for clean-directory
  consumption (P7.T3).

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

- Status: proposed; owned by P5.T17.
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
