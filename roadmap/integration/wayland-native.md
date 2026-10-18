# Wayland Native Support

> Last updated: 2026-08-05
> Status: planned

Generic architecture for rendering Fenix DSL UI to Wayland compositors via layer-shell surfaces. Supports any Wayland compositor (sway, river, Wayfire, Hyprland, etc.), not specific to any single desktop environment.

---

## Architecture Overview

```
+--------------------------------------------------------------+
|                    Wayland Compositor                          |
|              (wlroots 0.20+, xdg-shell, layer-shell)          |
+--------------------------+-----------------------------------+
                           | Wayland protocols
+--------------------------v-----------------------------------+
|                    Fenix Wayland Host                          |
|  +------------+  +------------+  +-------------------------+ |
|  | Surface    |  | Input      |  | Protocol handlers       | |
|  | Manager    |  | Mapper     |  | (layer-shell, shm, etc) | |
|  +------------+  +------------+  +-------------------------+ |
+--------------------------+-----------------------------------+
                           |
+--------------------------v-----------------------------------+
|                    Fenix Shell Renderer                        |
|  +------------+  +------------+  +-------------------------+ |
|  | ShellModel |  | Fenix DSL  |  | HeadlessSurface         | |
|  | (MVU)      |  | Element    |  | (SKBitmap -> wl_buf)    | |
|  +------------+  +------------+  +-------------------------+ |
|  +------------+  +------------+  +-------------------------+ |
|  | Panel      |  | Dock       |  | App Launcher            | |
|  | Component  |  | Component  |  | Component               | |
|  +------------+  +------------+  +-------------------------+ |
+--------------------------------------------------------------+
```

---

## HeadlessSurface Design

**File**: `src/Fenix.Render.Skia/HeadlessSurface.fs`

```fsharp
type HeadlessSurface(width: int, height: int) =
    let mutable info = new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul)
    let mutable bitmap = new SKBitmap(info)
    let mutable surface = SKSurface.Create(info)
    let mutable canvas = SkiaCanvas(surface.Canvas) :> ICanvas

    member _.Bitmap = bitmap

    interface ISurface with
        member _.Canvas = canvas
        member _.Flush() = surface.Canvas.Flush()
        member _.Resize(w, h) =
            surface.Dispose()
            bitmap.Dispose()
            info <- new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul)
            bitmap <- new SKBitmap(info)
            surface <- SKSurface.Create(info)
            canvas <- SkiaCanvas(surface.Canvas) :> ICanvas

    interface IDisposable with
        member _.Dispose() =
            surface.Dispose()
            bitmap.Dispose()
```

BGRA8888 format matches Wayland `wl_shm` ARGB8888. `CopyPixelsTo` for zero-copy transfer to native buffer.

---

## Buffer Management

### Buffer Pool

```fsharp
type WlBufferPool =
    { Buffers: SKBitmap[]
      mutable NextIndex: int
      Width: int
      Height: int }

    static member Create(count: int, width: int, height: int) = ...
    member this.Acquire() = ...
    member this.Resize(width, height) = ...
```

### Double Buffering with Damage Tracking

```fsharp
type DamageTracker() =
    let mutable dirtyRects: Rect list = []

    member _.MarkDirty(rect: Rect) = dirtyRects <- rect :: dirtyRects
    member _.GetAndClear() = ...
    member _.IsDirty = not (List.isEmpty dirtyRects)
```

### Buffer Submission

SKBitmap -> memfd_create -> mmap -> wl_buffer. Double buffering: two buffers, alternate each frame. Damage tracking: only damage changed regions. Frame callback: request next frame from compositor.

---

## Layer-Shell Integration

### Surface Configurations

| Component | Layer | Anchor | Size | Exclusive Zone | Keyboard |
|---|---|---|---|---|---|
| Panel | Bottom | Left + Right | Full width x 48px | 48 | None |
| Dock | Bottom | Left + Right | Full width x 64px | 64 (when visible) | None |
| Notification | Top-Right | Top + Right | 360 x auto | 0 | On-demand |
| Launcher | Center | None | 640 x 480 | 0 | Exclusive |
| Desktop | Bottom | All | Full screen | 0 | None |

### Surface Creation

```fsharp
type ShellSurfaceConfig = {
    Id: string
    Layer: int
    Anchor: int
    Width: int
    Height: int
    ExclusiveZone: int
    KeyboardInteractivity: int
    X: int
    Y: int
}
```

---

## Wayland Protocol Priorities

| Protocol | Use Case | Phase |
|---|---|---|
| `zwlr-layer-shell-v1` | Panel, dock, notifications | 1 |
| `xdg-shell` | Application windows | 1 |
| `ext-foreign-toplevel-list-v1` | Window list for taskbar | 1 |
| `wl_shm` | Buffer sharing | 1 |
| `wp-presentation-time` | Frame timing | 2 |
| `xdg-decoration-manager-v1` | Server-side decorations | 2 |
| `ext-session-lock-v1` | Screen locking | 4 |
| `ext-image-copy-capture-v1` | Screenshots | 4 |
| `wlr-data-control-unstable-v1` | Clipboard | 4 |
| `wp-color-manager-v1` | HDR/color | 5 |
| `wp_fractional_scale_manager_v1` | DPI scaling | 5 |

---

## Generic Component Specs

### Panel Component

```fsharp
module ShellComponents.Panel

type PanelMsg =
    | Tick
    | WindowMapped of uint64 * string
    | WindowUnmapped of uint64
    | ToggleStartMenu
    | HoverElement of string option

type PanelModel = {
    Time: string
    Windows: (uint64 * string) list
    StartMenuOpen: bool
    HoveredElement: string option
}

let view (model: PanelModel) (dispatch: PanelMsg -> unit) =
    hstack [
        Props.height 48f
        Props.widthFill
        Props.background { Color = theme.Surface }
    ] [
        startButton model dispatch
        windowList model.ActiveWindows dispatch
        systemTray model dispatch
        clock model.CurrentTime
    ]
```

### Dock Component

App icon grid at bottom of screen. Hover effects, click to launch/switch, running indicator dot, slide-up animation on hover.

### Notification Component

Top-right overlay, auto-dismiss after 5 seconds, stack multiple notifications, progress bar for ongoing, click to dismiss/activate.

### App Launcher

Centered overlay (Spotlight/KRunner style), search input with fuzzy matching, category grid, keyboard navigation, `.desktop` file parsing.

---

## Risk Assessment

| Risk | Probability | Impact | Mitigation |
|---|---|---|---|
| Fenix `Render.run` requires `IWindowHost` | High | Blocks integration | Create `Render.runHeadless` with render callback |
| Native AOT compatibility | Medium | Shell may not compile | HeadlessSurface + SkiaCanvas uses only SkiaSharp (AOT-compatible) |
| Thread safety (mutable LayoutNode cache) | Medium | Race conditions | Lock or channel between event processing and render loop |
| Font rendering availability | Medium | Text may not render | Bundle font (Inter, JetBrains Mono), use fallback chain |
| Damage tracking complexity | Medium | Full re-render every frame | Start with full-surface re-render, add incrementally |
| IPC latency for pixel data | Low | Frame timing at 4K | Use shared memory (mmap) instead of socket |

---

## Phased Migration

| Phase | Duration | Deliverable |
|---|---|---|
| Phase 1: Panel with clock | 2-3 weeks | Panel renders via Fenix DSL, clock updates |
| Phase 2: Task list in panel | 2-3 weeks | Running apps appear in taskbar |
| Phase 3: System tray | 3-4 weeks | StatusNotifierItem icons via D-Bus |
| Phase 4: App launcher | 3-4 weeks | KRunner-style search launcher |
| Phase 5: Notifications | 2-3 weeks | Pop-up notification stack |
| Phase 6: Settings app | 4-6 weeks | Theme picker, keybinding editor |

---

## Project Structure

```
src/Fenix.Render.Skia/HeadlessSurface.fs    -- SKBitmap-backed ISurface
src/Fenix.Wayland/                            -- NEW project
    HeadlessSurface.fs
    WaylandRenderer.fs
    ShellModel.fs
    ShellMsg.fs
    ShellUpdate.fs
    ShellView.fs
    ShellComponents/
        Panel.fs
        Dock.fs
        Notification.fs
        Launcher.fs
        Settings.fs
```

---

## Target Frame Timings

| Component | Budget | Strategy |
|---|---|---|
| Shell Elmish update | <1ms | Pure function, no IO |
| Layout compute | <2ms | Cached, skip if unchanged |
| Paint (Skia) | <5ms | Only dirty regions |
| Buffer copy | <1ms | memcpy to wl_shm |
| **Total** | **<16ms** | **60fps target** |
