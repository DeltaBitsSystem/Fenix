# Phase 8: Production Hardening & CI/CD

> Historical: superseded by [ROADMAP.md](../../ROADMAP.md) and [roadmap/plan/](../plan/). Kept for traceability.

> Last updated: 2026-09-08
> Status: partially complete

CI/CD pipeline, comprehensive testing, performance optimization, packaging, and documentation.

---

## Phase 8: Production Hardening & CI/CD
**Duration**: 1-2 weeks (1 developer) | **AI-automatable**: 65% | **Risk**: Low

### 8.1 CI/CD Pipeline (implemented for alpha)

**Files**: `.github/workflows/ci.yml`

The current workflow restores the local tool, restores and builds `Fenix.slnx` with warnings treated as errors, runs Fantomas, and executes all six Expecto projects with `dotnet run --project`.

**NEVER** use `dotnet test`. Expecto tests are console apps; use `dotnet run --project` exclusively.

**Remaining work**:
1. Add a Windows matrix entry for SkiaSharp/Silk.NET native asset validation
2. Add a scheduled benchmark workflow (not per-PR) for performance regression tracking

### 8.2 Test Coverage (3 days, AI: 80%)

- Visual regression tests (SKBitmap hashing)
- Integration tests for IDE
- Performance benchmarks

**Current Coverage**:

| Project | Tests | Quality |
|---|---|---|
| Fenix.Core.Tests | 27 | Good |
| Fenix.Layout.Tests | 129 | Strong |
| Fenix.Dsl.Tests | 19 | Moderate |
| Fenix.Elmish.Tests | 24 | Moderate |
| Fenix.Controls.Tests | 124 | Moderate |
| Fenix.Designer.Tests | 3 | Minimal |

**Critical Gaps**:
- Fenix.Render.Skia: ZERO tests
- Fenix.Platform.Silk: ZERO tests
- Fenix.IDE: ZERO tests

### 8.3 Performance Optimization (3 days, AI: 45%)

- Dirty-rect rendering
- Layout memoization
- Buffer pooling
- Target: <16ms end-to-end (60fps)

**Hot Paths**:

| Path | Current | Target |
|---|---|---|
| Measure.measure | Recursive and cache-aware; invalidated subtrees are recomputed | Skip clean subtrees |
| Arrange.arrange | Second pass over measured results | Cache arrange results when safe |
| Paint.render | Recursive visual tree | Only dirty regions |
| HitTest.hitTest | Recursive point-in-rect | Optimize for common cases |

### 8.4 Packaging & Distribution (2 days, AI: 70%)

- NuGet packages for toolkit layers
- SemVer versioning via `Directory.Build.props`
- IDE distribution: `dotnet publish -r <rid> --self-contained`
- Installer: Velopack for v1

**NuGet Packages**:

| Package | Contents |
|---|---|
| Fenix.Core | Primitive types |
| Fenix.Layout | Flexbox engine |
| Fenix.Dsl | DSL, Element, Props, Paint |
| Fenix.Controls | Widget library |
| Fenix.Elmish | MVU runtime |
| Fenix.Render | ICanvas, ISurface interfaces |
| Fenix.Render.Skia | SkiaSharp implementation |
| Fenix.Platform | IWindowHost, input events |
| Fenix.Platform.Silk | Silk.NET windowing |

### 8.5 Documentation (2 days, AI: 60%)

- API docs via `fsdocs`
- Architecture overview
- DSL tutorial from samples
- Adding a control guide

---

## Timeline

| Task | Duration | AI: |
|---|---|---|
| CI/CD pipeline | 2 days | 80% |
| Test coverage | 3 days | 80% |
| Performance optimization | 3 days | 45% |
| Packaging & distribution | 2 days | 70% |
| Documentation | 2 days | 60% |

**Total**: 12 days (~2 weeks)

---

## Exit Criteria
- CI runs on every PR
- All tests pass in CI
- Fantomas runs in CI
- NuGet packages publishable
- IDE distributable as self-contained
