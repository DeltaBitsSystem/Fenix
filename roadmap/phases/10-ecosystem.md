# Phase 10: Ecosystem & Future

> Historical: superseded by [ROADMAP.md](../../ROADMAP.md) and [roadmap/plan/](../plan/). Kept for traceability.

> Last updated: 2026-08-10
> Status: planned

Plugin system, additional platform backends, community ecosystem, and advanced IDE features.

---

## Phase 10: Ecosystem & Future
**Duration**: Ongoing | **AI-automatable**: 30% | **Risk**: High

### 10.1 Plugin/Extension System (2 months)

**Files**: `src/Fenix.Extensions/` (new project)

**Features**:
- Extension API (hooks into menus, toolbars, editor, designer)
- Extension manifest / SDK
- Extension discovery and loading
- Extension sandboxing
- Extension marketplace

### 10.2 Additional Platform Backends (3-6 months)

- Windows native (Direct2D / WinUI 3)
- macOS native (Metal / AppKit)
- Linux native (Wayland / GTK4)
- Mobile experimental (MAUI)
- Web experimental (WASM via SkiaSharp)

### 10.3 Community & Ecosystem (ongoing)

- NuGet package registry for community controls
- VS Code extension (Fenix designer in VS Code)
- Rider plugin (Fenix designer in JetBrains Rider)
- Sample applications gallery
- Documentation website

### 10.4 Advanced IDE Features (post-1.0)

- Profiling (CPU, memory, allocation tracking)
- Code snippets/templates
- Refactoring tools (rename, extract method)
- Package manager (NuGet consumption UI)

---

## Exit Criteria
- Extension system loads third-party plugins
- At least 2 native platform backends
- Community contributes controls
- Documentation site live
