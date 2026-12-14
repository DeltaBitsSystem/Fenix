# Fenix Architecture

> Last updated: 2026-11-05
> Status: WebGPU is the only renderer. UI, 2D and 3D share one device and one frame. Linux desktop is validated; Windows/macOS and mobile remain follow-up work.

Single source of truth for all architectural information. Do not duplicate this content in other files.

---

## Layer Diagram

```
Fenix.Core
├── Fenix.Layout
├── Fenix.Gpu ─── Silk.NET.WebGPU / wgpu-native
├── Fenix.Render ─── Fenix.Render.WebGPU (Fenix.Gpu, FreeType)
└── Fenix.Platform ─── platform backend

Fenix.Presentation (Platform, Render)
└── Fenix.Presentation.WebGPU.Sdl (SDL3 surface + WebGPU)

Fenix.Dsl (Core, Layout, Render, Platform)
├── Fenix.Controls (Core, Layout, Render, Platform)
│   └── Fenix.Elmish (Core, Layout, Render, Platform, Presentation, Dsl, Controls)
└── Fenix.Designer (Core, Layout, Render, Dsl, Controls)
    └── application heads (IDE and samples)

engine/ (separate solution, builds on Fenix)
├── Fenix.Engine.Core (no GPU dependency)
└── Fenix.Engine.Render.WebGPU (Fenix.Gpu + Fenix.Engine.Core)
    └── samples/Sample.Scene3D
```

**Dependency direction**: `Fenix.Core` is the base. Platform and Render are independent sibling abstractions and must not reference each other. Presentation is the only abstraction allowed to compose a platform window with a render canvas. Backend projects implement one abstraction or compose concrete backends without leaking native types upward. DSL, controls, Elmish, designer, and application heads add higher-level references. A lower-level project must never reference a higher-level project.

---

## Layer Descriptions

**Fenix.Core** provides primitive types (`Point`, `Size`, `Rect`, `Color`, `Dim`, `Edges`) and logging infrastructure (`ILogSink` with StdErr/File/Delegate/Composite sinks). It has zero external dependencies and is the foundation for all other layers.

**Fenix.Gpu** owns the WebGPU runtime: instance, optional surface, adapter, device/queue, textures, buffers, samplers, WGSL shader modules, bind groups, pipelines, surface configuration and texture readback/write. It is the only project that references Silk.NET and the only project allowed to expose a native GPU handle. `SceneFrame` and `ISceneRenderer` define the scene submission contract consumed by presenters.

**Fenix.Render** defines renderer-independent drawing resources and `ICanvas`, without window or lifecycle concepts. `Fenix.Render.WebGPU` implements the canvas with WebGPU pipelines, RGBA8 image textures, SDF rounded rectangles, gradients, shadows, clips and transforms. FreeType rasterizes text into a glyph atlas. Native FreeType assets are supplied by `AlvorKit.FreeType.Native`; Inter and JetBrains Mono faces and licenses are embedded. Optional system font discovery does not replace the bundled default. Complex shaping and per-character fallback remain pending.

**Fenix.Platform** defines application lifecycle, windows, logical and pixel metrics, frame scheduling, dispatching, input, text composition, clipboard, cursor, and other operating-system services. It does not reference `Fenix.Render`. Platform backends own native application and window objects but never create an `ICanvas`, graphics context, or swapchain.

**Fenix.Presentation** defines the boundary that binds an `IWindow` to an `ICanvas`. An `IPresenter` owns graphics contexts, render surfaces, resize handling, begin/end frame, presentation, and graphics resource disposal. Presentation backends are the only projects allowed to depend on both concrete platform and concrete renderer backends. `Fenix.Presentation.WebGPU.Sdl` extracts the native SDL3 surface, acquires the swapchain texture, renders an optional engine scene to an offscreen texture, then records the Fenix UI over it in the same encoder and submits once.

**Fenix.Engine.Core** and **Fenix.Engine.Render.WebGPU** live in `engine/` and are a separate solution that references Fenix. Core defines camera, transform, mesh, material, scene and built-in geometry with `System.Numerics` and no GPU dependency. The renderer implements `ISceneRenderer` with WGSL pipelines for sky, procedural grid and shaded meshes, depth testing, a mesh cache and dynamic per-object uniforms. Scenes are pure functions of time, so window frames and headless captures share the same code path.

**Fenix.Layout** implements a flexbox layout engine with a measure-arrange two-pass algorithm, supporting grow/shrink/wrap/justify/align properties. `Engine.compute` currently uses `LayoutManager` for the measure pass and then arranges `LayoutNode` trees created from `Element` trees via `ToLayout.toLayoutNode`.

**Fenix.Dsl** provides the UI DSL with the `Element` record, `Prop` composition (`Element -> Element`), `vstack` and `hstack` builders, paint rendering, and hit testing.

**Fenix.Controls** contains the current widget implementations (`TextInput`, `Slider`, `TabControl`, `DataGrid`, `CodeEditor`, and others) that use the DSL to create interactive UI components. Their unit tests are in `tests/Fenix.Controls.Tests`.

**Fenix.Designer** implements a visual designer prototype with selection, hover, drag-drop, resize, and multi-select capabilities. It uses `DesignerNode` trees and provides property inspection and code generation.

**Fenix.IDE** integrates the current components into a Fenix Studio prototype with workspace modes, a code editor, and basic project operations. It is not production tooling.

---

## Element to LayoutNode Split

The Element→LayoutNode separation is a core architectural decision. `Element` (in `Fenix.Dsl/Types.fs`) is the DSL tree with function-valued fields (`OnClick`, `RenderCallback`) and `NoEquality; NoComparison` attributes. `LayoutNode` (in `Fenix.Layout`) is the layout tree with cache fields (`CachedConstraint`, `CachedMeasure`, `IsMeasureValid`).

`ToLayout.toLayoutNode` converts `Element` trees to `LayoutNode` trees. The two trees are never merged. Any request to add layout-specific fields to `Element` should be rejected.

---

## Platform And Presentation Contracts

The old `IWindowHost`, `ISurface`, and `IRenderBackend` contracts are rejected. They split ownership incorrectly and must be deleted rather than retained through aliases, adapters, obsolete members, or compatibility overloads.

The platform abstraction consists of these independent contracts:

| Contract | Responsibility |
|---|---|
| `IApplicationHost` | Application lifecycle, UI dispatcher, creation of top-level windows, run and shutdown |
| `IWindow` | Window identity, title, current metrics, events, visibility, invalidation, close and disposal |
| `IFrameScheduler` | Coalesced on-demand frame requests and frame timing |
| `IDispatcher` | UI-thread affinity, immediate access check and asynchronous posting |
| `IClipboard` | Asynchronous text query and update |
| `ITextInputService` | Start, update and stop native IME/text composition for a focused client |
| `ICursorService` | Pointer cursor selection |

`IApplicationHost`, `IWindow`, subscriptions, and presenters are disposable. Ownership is strict: the composition root owns the application host; the application host owns windows; each application head owns the presenter bound to its window; a presenter owns its graphics resources but does not own the window.

`WindowMetrics` must contain logical size, framebuffer pixel size, scale factor and logical safe-area insets. Layout and hit testing use logical coordinates exclusively. Presentation uses pixel dimensions exclusively. Platform backends convert native input coordinates to logical coordinates before publishing events.

Frame scheduling is invalidation-driven. `RequestFrame` coalesces repeated requests while a frame is pending. A frame event clears the pending state before invoking consumers so an update during rendering can request the next frame. Resize, scale, expose and surface-restored events request a frame. Idle applications do not render continuously.

Window events and input events are separate discriminated unions. Window events include metrics changes, focus changes, visibility changes, close requests, surface loss and surface restoration. Input uses a unified pointer model with mouse, touch and pen, stable pointer IDs, buttons, pressure, wheel deltas and modifiers. Keyboard events represent physical keys and modifiers. Committed text and in-progress IME composition are distinct events. Clipboard shortcuts are policy in Controls or Elmish, never synthesized by a platform backend.

The presentation abstraction consists of:

| Contract | Responsibility |
|---|---|
| `IPresenter` | Current canvas, graphics resize, frame begin, frame end/present and disposal |
| `FrameInfo` | Monotonic timestamp, elapsed duration and window metrics snapshot |

`BeginFrame` may return no canvas while a native surface is unavailable or has zero pixel area. A successful begin must be paired exactly once with `EndFrame`, including when painting fails. Graphics exceptions terminate the frame cleanly and remain observable; they are not swallowed inside a backend.

The Elmish runtime receives an `IWindow`, platform services and an `IPresenter` separately. It subscribes once, disposes subscriptions deterministically, requests a frame after initialization and after any state or visual invalidation, and executes all model/view/render work on the UI dispatcher. It contains no concrete platform or GPU backend types.

## Backend Strategy

The supported platform set is Windows, Linux, macOS, Android and iOS. Support means architectural support and a buildable application head, not identical IDE capabilities on restricted mobile systems.

Desktop uses SDL3 for lifecycle, windows and input, and WebGPU through wgpu-native for presentation. Surface extraction (currently Wayland, Xlib and Win32) stays in Presentation. macOS surface integration remains pending. Native asset availability does not establish runtime validation on Windows/macOS.

Planned Android and iOS heads use official .NET workloads and native lifecycle with WebGPU presentation, not desktop-window emulation. Feasibility and AOT/native asset validation must precede implementation. Repository source remains F#; native SDKs may be consumed as libraries.

Mobile application heads must account for suspend/resume, surface loss/restoration, safe areas, density changes, orientation, touch and native text composition. iOS code must be trimming and Native AOT compatible: no runtime code generation, assembly scanning as required behavior, dynamic plugin loading or unbounded reflection. IDE features requiring process creation or arbitrary compilation are desktop capabilities and must not contaminate the shared runtime.

Silk.NET.WebGPU is a backend detail of `Fenix.Gpu`, not an application-facing API. No Silk type, WebGPU handle, or Skia type may appear above the backend project that owns it. The old `IWindowHost` facade, `ISurface`, `IRenderBackend`, `SkiaBridge` and compatibility namespaces remain rejected.

## Backend Abstraction

All backends implement interfaces from their abstraction layer:

| Interface | Location | Purpose | Current Implementation |
|---|---|---|---|
| `ICanvas` | `Fenix.Render/ICanvas.fs` | Renderer-neutral drawing operations | `WebGpuUiRenderer` |
| `IWindow` | `Fenix.Platform` | Native-window-neutral metrics, events and lifecycle | SDL3, Android and iOS backends |
| `IFrameScheduler` | `Fenix.Platform` | Coalesced frame invalidation and timing | Platform-specific schedulers |
| `IPresenter` | `Fenix.Presentation` | Bind a window surface to an `ICanvas` and present frames | WebGPU SDL presenter |
| `ISceneRenderer` | `Fenix.Gpu` | Record an engine scene into an offscreen target of the format it declares, and ask for the next frame while it animates | `WebGpuSceneRenderer` (engine), `StadiumScene` (games/FootballManager) |
| `IApplicationHost` | `Fenix.Platform` | Application loop, dispatcher and window creation | SDL3, Android and iOS hosts |

Headless fakes implement the same contracts for deterministic tests without a native window or GPU.

---

## Strengths

| Strength | Severity | Evidence |
|---|---|---|
| 100% F# purity | High | Zero C#/JS/CSS anywhere in codebase |
| Interface-based backend abstraction | High | `ICanvas`, `ISurface`, `IWindowHost`, `IRenderBackend` — backends are swappable |
| Composable DSL | High | `vstack`/`hstack` with `Prop` and `Element` lists |
| Flexbox layout engine | High | Full measure-arrange two-pass, grow/shrink/wrap/justify/align |
| `Prop = Element -> Element` composition | High | Idiomatic, KISS, no builder-pattern classes, no mutation |
| Elmish purity honored | High | `dispatch`/`view`/`update` side-effect-free except inside `Cmd` |
| Resource caching | Medium | GPU image uploads, font faces and glyph atlas entries reused |
| Custom render escape hatch | Medium | `RenderCallback` on Element for control rendering |
| Theme system | Medium | `ExtendedTheme` with semantic color tokens |
| Layout test suite | Medium | 129 tests covering layout behavior and regressions |
| One device, one frame | High | UI, 2D and 3D share a `GpuContext`, command encoder and submission |
| Headless verification | High | `GpuContext.Create None` + render to texture + `ReadTexture` + PNG |
| Logging infrastructure | Low | `ILogSink` with StdErr/File/Delegate/Composite sinks |

---

## Weaknesses

| Weakness | Severity | Fix Phase | Fix Effort |
|---|---|---|---|
| Mobile heads (Android/iOS) not implemented | High | P6 | High |
| Text wrapping/truncation missing | Critical | Layout follow-up | Medium |
| `Extra: Map<string, obj>` type-unsafe | High | Layout follow-up | High |
| No animation framework | High | Future | High |
| Renderer tests cover basics, not full parity or presentation lifecycle | Medium | P9 | Medium |
| Image cache lifetime and glyph atlas capacity are bounded only by renderer lifetime/capacity | Medium | P9 | Medium |
| Engine is a first slice (no shadows, assets, ECS or editor) | High | Engine roadmap | High |
| Designer and IDE are prototypes | Medium | Designer/IDE | High |
| No database or persistence layer | Medium | Future | High |

---

## Dependency Rules

1. A lower layer must never reference a higher layer.
2. Platform backends and renderer backends are independent; only presentation backends may compose them.
3. The `Element` type uses `obj.ReferenceEquals` for dirty-checking in `Render.fs` — this is intentional due to function-valued fields. Do not add structural equality.
4. `LayoutNode` cache fields (`Cached*`, `IsMeasureValid`, `IsArrangeValid`) are mutable implementation state. `Engine.compute` uses the current `LayoutManager` path; callers use the `LayoutCompute.compute` entry point.
5. Test projects mirror source projects: `src/Fenix.Controls/` → `tests/Fenix.Controls.Tests/`.
6. All test projects are Expecto console apps with `[<EntryPoint>]` — use `dotnet run`, not `dotnet test`.

---

## Key Design Decisions

1. **Element vs LayoutNode separation**: Clean split between DSL tree and layout tree.
2. **100% F#**: No C#, JavaScript, or CSS anywhere in the codebase.
3. **Separated platform and presentation**: Window lifecycle, scheduling and input never depend on rendering; presentation is explicit composition.
4. **Prop composition**: `Element -> Element` functions over builder patterns.
5. **Elmish MVU**: Pure `update`/`view` with side effects only in `Cmd`.
6. **Flexbox layout**: Industry-standard layout algorithm.
7. **Expecto testing**: Console app tests with `dotnet run`, not `dotnet test`.
8. **Invalidation-driven frames**: Idle applications do not render continuously.
9. **Logical coordinate system**: Layout and input use logical units; framebuffer and presentation use pixels.
10. **Hybrid platform implementation**: SDL3 on desktop and official .NET native heads on Android and iOS.
11. **WebGPU as the only renderer**: one `GpuContext`, one encoder and one submission for scene and UI.
12. **Engine above Fenix**: engine core has no GPU dependency; the WebGPU renderer implements `ISceneRenderer`, and scenes are pure functions of time.

---

## Further Reading

- See [decisions/architecture-decisions.md](decisions/architecture-decisions.md) for Architecture Decision Records.
- See [phases/01-layout-engine.md](phases/01-layout-engine.md) for layout engine issues and redesign plans.
- See [testing.md](testing.md) for test coverage analysis and gaps.
- See [layout/engine-v2.md](layout/engine-v2.md) for layout engine v2 technical deep-dive.
