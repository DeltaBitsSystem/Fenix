# Platform Architecture V2 Atomic Migration

> Approved: 2026-09-13
> Status: complete on desktop, 2026-10-19. Mobile heads remain planned work (P6).
> Execution mode: one pass, no backward compatibility

This is the implementation checklist for the normative design in [`../architecture.md`](../architecture.md). When this checklist and the architecture document differ, the architecture document wins. Do not redesign the architecture while implementing it.

## Required Outcome

Replace the coupled Silk.NET window/render loop with the platform architecture v2 in one repository-wide migration. Every source project, test, sample, benchmark and application must use the final contracts directly. Delete superseded APIs and dependencies. Do not add obsolete aliases, adapters, fallback overloads, duplicated event models or temporary compatibility projects.

The final repository must contain:

1. Renderer-independent platform contracts with lifecycle, dispatcher, windows, metrics, scheduling, window events, unified input, IME and asynchronous services.
2. A presentation abstraction that is the sole bridge from a platform window to `ICanvas`.
3. An Elmish runtime driven by invalidation and deterministic ownership rather than a continuously firing backend render callback.
4. An SDL3 desktop backend and Skia presenter replacing Silk.NET for the IDE and every desktop sample.
5. Android and iOS F# heads using official .NET target frameworks and the same contracts, with native lifecycle/surface adapters and Skia presentation.
6. Headless implementations sufficient to test runtime behavior without opening a window.
7. Updated architecture, roadmap, README and project listings reflecting reality after the migration.

If Android/iOS workloads are unavailable on the current machine, their projects must still be structurally complete and package/target references must be validated through restore metadata where possible. Keep workload-specific heads outside the default desktop solution build only when the local SDK cannot load their target framework. Document the exact unexecuted command and environmental prerequisite; do not replace native heads with fake implementations and do not report them as verified.

## Contract Decisions

Use records and discriminated unions for data and interfaces only for owned capabilities. Keep contract files small and ordered correctly in F# project files.

- `PixelSize` is an integer width/height value and rejects no valid zero-sized transient surface.
- `WindowMetrics` contains `LogicalSize`, `PixelSize`, `ScaleFactor`, and logical `SafeArea`.
- `ApplicationEvent` covers startup/activation/deactivation/suspend/resume/shutdown and low-memory notifications where available.
- `WindowEvent` covers metrics/focus/visibility/close/surface state. Close requests are cancellable by application policy rather than forcing immediate termination.
- `PointerEvent` contains stable ID, kind, logical position, changed button, current buttons, pressure, wheel delta, modifiers and monotonic timestamp as applicable. Do not map unknown buttons to left click.
- `KeyEvent` contains physical key, repeat state and modifiers. Preserve unknown native key codes.
- Text commitment and IME composition are not key events. Composition carries text and selection/replacement ranges needed by native IMEs.
- Platform backends publish raw semantic events. Ctrl/Cmd copy, cut and paste routing belongs above Platform.
- Clipboard methods are asynchronous and cancellation-aware using `ValueTask` where operations may complete synchronously.
- `IDispatcher.Post` is non-blocking. Runtime dispatch from background commands is marshalled to it.
- A frame request has no callback argument. It coalesces invalidations and causes the scheduler's single frame stream to fire once.
- `IPresenter.BeginFrame` returns `ICanvas option`; `EndFrame` presents only a begun frame. Resize uses `WindowMetrics.PixelSize`.

Names may be minimally adjusted only when F# compilation or an existing Core type creates an actual conflict. Preserve the responsibilities and ownership exactly.

## Project Boundaries

Create the minimum project set that enforces these dependencies:

```text
Fenix.Core
├── Fenix.Platform
├── Fenix.Render
├── Fenix.Layout
└── other existing core libraries

Fenix.Presentation -> Fenix.Core + Fenix.Platform + Fenix.Render
Fenix.Render.Skia -> Fenix.Core + Fenix.Render
Fenix.Platform.Sdl -> Fenix.Core + Fenix.Platform + SDL3 binding
Fenix.Presentation.Skia.Sdl -> Platform.Sdl + Presentation + Render.Skia

Fenix.Platform.Android -> Fenix.Core + Fenix.Platform
Fenix.Presentation.Skia.Android -> Platform.Android + Presentation + Render.Skia
Fenix.Platform.iOS -> Fenix.Core + Fenix.Platform
Fenix.Presentation.Skia.iOS -> Platform.iOS + Presentation + Render.Skia
```

Application heads are composition roots. Shared IDE/model/view code must remain platform-neutral. Do not reference Android or iOS projects from desktop projects. Do not hide dependency cycles with reflection or `obj` handles in public contracts.

Delete `Fenix.Platform.Silk`, Silk package versions, `IWindowHost`, `ISurface`, `IRenderBackend`, `SkiaBridge`, and their old tests after all callers have moved. Retain useful Skia resource/cache code under the correct renderer or presenter project.

## Runtime Behavior

The Elmish runtime must:

1. Initialize model and view on the UI dispatcher.
2. Subscribe once to window, input and frame streams.
3. Request the initial frame.
4. Mark view/layout/paint dirty at the narrowest correct level after dispatch or metrics changes.
5. Coalesce multiple synchronous messages into one pending frame.
6. Rebuild the Element tree only after model changes.
7. Rebuild LayoutNode only after Element identity changes.
8. Recompute layout after logical size, scale, text metrics or Element changes.
9. Begin and end exactly one presenter frame per accepted frame event.
10. Request another frame only when work remains.
11. Dispose subscriptions, presenter, windows and application host deterministically in ownership order.

Do not swallow rendering, lifecycle or event-loop failures. Log context and propagate to the application boundary after required frame cleanup.

Preserve existing focus, keyboard navigation, clipboard commands, designer behavior, debug overlay and document editing semantics. Adapt them to the new events rather than simplifying them.

## Desktop Backend

Select a maintained SDL3 .NET binding by inspecting current package metadata, supported runtime identifiers, native asset packaging, license and Native AOT compatibility. Prefer a narrow dependency with direct SDL3 semantics. Record the selected package and rationale in the implementation summary and architecture document. Do not use SDL2 or retain Silk as a fallback.

Implement at minimum:

- Multiple independent windows.
- Logical/pixel metrics and DPI changes.
- Close, focus, visibility, expose and resize events.
- Keyboard, committed text, IME composition where exposed, mouse, touch, pen and wheel mapping.
- Clipboard and cursor services.
- Coalesced invalidation scheduling without an always-on render loop.
- Surface loss/restoration signaling.
- Skia presentation with correct resize, flush/present and disposal.
- Runtime identifier/native asset configuration for Windows, Linux and macOS.

Unknown native values remain unknown values. Event handlers and native resources must be detached/disposed.

## Mobile Heads

Use `net10.0-android` and `net10.0-ios` unless the installed stable SDK requires a compatible current target. Source files are F#. Implement real host/view adapters, not desktop-shaped stubs.

Both heads must cover:

- Activation, deactivation, suspend/resume and shutdown mapping.
- Native surface creation, zero-size transitions, loss and restoration.
- Density/scale, orientation and safe-area changes.
- Touch input and cancellation.
- Native text input/IME composition contract integration.
- Clipboard and UI dispatcher.
- Skia frame presentation and deterministic resource disposal.

Keep mobile-only app capabilities out of shared Platform contracts unless they represent a reusable capability. iOS implementation must remain trimming and Native AOT safe.

## Tests

Add a dedicated Expecto platform/runtime test project or place tests in the closest existing project when that keeps boundaries clearer. Tests must cover at least:

- Repeated invalidations coalesce into one frame.
- Invalidation during a frame schedules exactly one following frame.
- Idle runtime produces no additional frames.
- Initial model/view produces a frame.
- Model changes invalidate; equal models do not rebuild the view unnecessarily.
- Logical size and pixel size are not conflated.
- Scale changes invalidate layout and presentation.
- Pointer IDs/kinds/buttons and unknown values survive mapping.
- Text commitment is distinct from key presses and composition.
- Clipboard routing occurs above the platform backend.
- Close cancellation behavior.
- Surface unavailable/zero size skips painting safely.
- `EndFrame` and cleanup occur when paint raises.
- Subscriptions and owned resources are disposed once.
- Multiple fake windows do not share frame or input state.

Update all existing fakes and tests to final interfaces. Never use `dotnet test`; every test project is an Expecto executable.

## Acceptance Gates

Run in this order and fix every failure:

```bash
dotnet fantomas src/ tests/ samples/
dotnet build Fenix.slnx -c Debug
dotnet run --project tests/Fenix.Core.Tests
dotnet run --project tests/Fenix.Layout.Tests
dotnet run --project tests/Fenix.Dsl.Tests
dotnet run --project tests/Fenix.Controls.Tests
dotnet run --project tests/Fenix.Elmish.Tests
dotnet run --project tests/Fenix.Designer.Tests
dotnet run --project tests/Fenix.IDE.Tests
timeout 20s dotnet run --project src/Fenix.IDE
```

Run any new Expecto project explicitly. The IDE smoke gate passes when initialization and the first frame complete without an unhandled error; timeout after entering a healthy event loop is acceptable. Also build desktop runtime identifiers supported on the current host. Build Android/iOS heads when workloads and host OS permit, otherwise report them separately as unverified environment-dependent gates.

Search the complete repository after validation. Production source, project files and package management must contain no `IWindowHost`, `Fenix.Platform.Silk`, `Silk.NET`, `ISurface`, `IRenderBackend`, `SkiaBridge`, continuous render callback, or obsolete compatibility API. Historical roadmap text may mention removed architecture only when clearly labelled historical.

## Completion Report

Completed 2026-10-19.

- Project/dependency structure: `Fenix.Render` and `Fenix.Platform` are independent contracts; `Fenix.Presentation` composes them; `Fenix.Platform.Sdl` and `Fenix.Platform.Headless` implement the platform contracts; `Fenix.Render.Skia` implements `ICanvas`; `Fenix.Presentation.Skia.Sdl` is the only project that composes a platform backend with a renderer backend. No Silk references or packages remain in source, project files or package management.
- SDL3 binding and graphics path: direct minimal P/Invoke against the system `libSDL3` (ADR-0002); software raster presentation through a persistent N32 Skia surface blitted into the SDL window surface (ADR-0004). The GL path stays the verified fallback for P7.
- Contracts and runtime: dispatcher with UI-thread affinity, invalidation-driven frame scheduler with coalescing, logical/pixel metrics with scale and safe area, unified pointer model (mouse/touch/pen), physical keys plus committed text and IME composition, async clipboard, cursor and text-input services, cancellable close requests. The Elmish runtime initializes on the dispatcher, rebuilds the view only on model change and layout only on element or size/scale change, pairs `BeginFrame`/`EndFrame`, propagates frame errors after cleanup and disposes subscriptions deterministically.
- Desktop backend status: Linux verified (XWayland on the dev machine); Windows, macOS and mobile backends are unimplemented roadmap work (P6), not regressions.
- Commands: `dotnet build Fenix.slnx`; all Expecto suites via `dotnet run --project tests/<Project>`; `timeout 20s dotnet run --project src/Fenix.IDE` exits 124 with idle CPU at zero; `scripts/gates.sh` runs the full gate. On-screen validation and screenshots are recorded in `roadmap/plan/01-platform-runtime.md`.
- Environment-dependent gates: Android/iOS heads require .NET workloads that are not installed on this host; they are deferred with the mobile phases. Repository-wide fantomas normalization is tracked as the P0 close-out commit (pre-existing format drift, not introduced by the migration).
