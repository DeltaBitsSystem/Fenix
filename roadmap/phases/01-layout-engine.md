# Phase 1: Layout Engine v2

> Historical: superseded by [ROADMAP.md](../../ROADMAP.md) and [roadmap/plan/](../plan/). Kept for traceability.

> Last updated: 2026-09-08
> Status: hardening follow-up

The original ground-up redesign is complete. This document now tracks remaining hardening work for the current two-pass measure/arrange implementation.

See [layout/engine-v2.md](../layout/engine-v2.md) for the full technical deep-dive (types, algorithms, edge cases, caching strategy).

---

## Overview

The current layout engine (`Measure.fs` + `Arrange.fs` + `Engine.fs`) already implements two-pass measure/arrange with `LayoutConstraint`, `MeasureResult`, `ArrangeResult`, and cache fields on `LayoutNode`. Phase 1 focuses on hardening: min/max enforcement, margin handling, constraint propagation, dirty tracking, and comprehensive test coverage.

**What exists today**:
- `LayoutConstraint` struct with `Deflate`, `Clamp`, `Infinite`, `Exactly` (`Fenix.Core/Types.fs`)
- `MeasureResult` / `ArrangeResult` types (`Fenix.Core/Types.fs`)
- `Size` module with `infinity`, `zero`, `deflate`, `inflate`, `min`, `max` (`Fenix.Core/Types.fs`)
- `Measure.measure` with cache-aware recursion, fr resolution, grow/shrink (`Fenix.Layout/Measure.fs`)
- `Arrange.arrange` with positioning, alignment, margin, wrap (`Fenix.Layout/Arrange.fs`)
- `Engine.compute` orchestrating reset + invalidate + pass (`Fenix.Layout/Engine.fs`)

**Remaining work**:

---

## 1.1 Core Types Hardening (1 day, AI: 80%)

**Files**: `src/Fenix.Core/Types.fs`

| Step | Description | Detail |
|---|---|---|
| 1.1.1 | Verify `LayoutConstraint.Clamp` uses `min`/`max` correctly | Current impl at `Types.fs:196` — confirm clamping order |
| 1.1.2 | Add `LayoutConstraint.Intersect` | Combine two constraints (tighter wins). Used by measure to merge parent + child constraints |
| 1.1.3 | Add `Size.lerp` | Linear interpolation between two sizes. Used by animation framework later |
| 1.1.4 | Verify `LayoutNode` has all v2 cache fields | `CachedConstraint`, `CachedMeasure`, `CachedArrange`, `IsMeasureValid`, `IsArrangeValid` — all present at `Types.fs:287-291` |

---

## 1.2 Measure Algorithm Fixes (3 days, AI: 40%)

**Files**: `src/Fenix.Layout/Measure.fs`

| Step | Description | Reference |
|---|---|---|
| 1.2.1 | Min/max constraint enforcement | Apply node's MinWidth/MaxWidth/MinHeight/MaxHeight to output. See engine-v2.md section on Min/Max enforcement |
| 1.2.2 | Margin in desired size | `DesiredSize` must include margin: `width + margin.Left + margin.Right`. Currently `Size.inflate` is called but verify correctness |
| 1.2.3 | Grow respects MaxWidth | `applyGrow` must cap at `MaxWidth`/`MaxHeight` per child. See engine-v2.md "Grow Respecting MaxWidth" |
| 1.2.4 | Shrink respects MinWidth | `applyShrink` must floor at `MinWidth`/`MinHeight` per child. See engine-v2.md "Shrink Respecting MinWidth" |
| 1.2.5 | Fr resolution with min/max | `resolveFr` must clamp fr allocation to child's MinWidth/MaxWidth |
| 1.2.6 | Constraint propagation | Children receive constraints derived from parent's content constraint, not full container size. See `childConstraint` function at `Measure.fs:91` — verify correctness |
| 1.2.7 | Dim.Auto handling | `Auto` should map to "size to content" via `MeasureContent` callback, not resolve to `available`. Verify leaf nodes handle `Auto` correctly |

---

## 1.3 Arrange Algorithm Fixes (2 days, AI: 40%)

**Files**: `src/Fenix.Layout/Arrange.fs`

| Step | Description | Reference |
|---|---|---|
| 1.3.1 | Margin in arrange slot | `positionLine` already deducts margin from slot (lines 123-127). Verify correctness |
| 1.3.2 | Cross-axis alignment with margin | Verify `Align.Start`/`Center`/`End` account for margin in cross-axis positioning |
| 1.3.3 | Wrap arrange | Verify multi-line arrange accumulates cross-axis correctly with gap between lines |
| 1.3.4 | Overflow.Hidden clip rect | Arrange should emit clip information for `Overflow.Hidden` nodes. Current impl has no clip tracking — add if needed for correctness |

---

## 1.4 Layout Manager (1 day, AI: 60%)

**Files**: `src/Fenix.Layout/LayoutManager.fs` (current implementation)

| Step | Description | Status |
|---|---|---|
| 1.4.1 | Implement `LayoutQueue<'T>` with dedup (HashSet + Queue) | completed |
| 1.4.2 | Implement `LayoutManager` with `InvalidateMeasure`, `InvalidateArrange`, `ExecutePass` | completed |
| 1.4.3 | Add cycle detection: max 10 passes per node per frame | remaining |
| 1.4.4 | Wire into `Engine.compute` replacing current full-recompute approach | completed |

See engine-v2.md section "Layout Manager & Dirty Tracking" for algorithm details.

---

## 1.5 Integration (1 day, AI: 50%)

**Files**: `src/Fenix.Layout/Engine.fs`, `src/Fenix.Dsl/ToLayout.fs`, `src/Fenix.Elmish/Render.fs`

| Step | Description |
|---|---|
| 1.5.1 | Update `Engine.compute` to use `LayoutManager.ExecutePass` |
| 1.5.2 | Verify `ToLayout.toLayoutNode` sets `Parent` correctly for all nodes |
| 1.5.3 | Verify `Render.fs` rebuilds layout tree only when Element tree changes (not on resize) |
| 1.5.4 | Run `LayoutCompute.compute` backward-compat shim for existing callers |

---

## 1.6 Tests (2 days, AI: 85%)

**Files**: `tests/Fenix.Layout.Tests/*.fs`

The current suite contains 129 passing tests. Five of the eight planned coverage files are present; cache, constraint-propagation, and cycle-detection coverage remain.

| New Test File | Description |
|---|---|
| `MinMaxConstraintTests.fs` | MinWidth/MaxWidth/MinHeight/MaxHeight enforcement |
| `AutoSizeTests.fs` | Content-based sizing with `MeasureContent` callback |
| `MarginLayoutTests.fs` | Margin affecting slot size and position |
| `MeasureArrangeTests.fs` | Verify separate passes produce correct results |
| `LayoutCacheTests.fs` | Dirty tracking, reusability of cached results |
| `FrUnitTests.fs` | Fr with fixed children, Fr with grow, Fr with min/max |
| `ConstraintPropagationTests.fs` | Constraints properly flow down tree |
| `CycleDetectionTests.fs` | Layout manager handles cycles gracefully |

Run with:

```bash
dotnet run --project tests/Fenix.Layout.Tests
```

**Do not use `dotnet test`** — Expecto tests are console apps with `[<EntryPoint>]`.

---

## Exit Criteria

- [x] All 129 current layout tests pass
- [ ] 8 planned coverage files added and passing
- [ ] Min/max constraints enforced on all nodes
- [ ] Margin applied in both measure (desired size) and arrange (slot positioning)
- [ ] Grow/shrink respect min/max bounds
- [ ] LayoutManager adds cycle detection
- [x] Engine.compute uses LayoutManager for incremental layout
- [ ] No regressions in IDE rendering, controls, or samples
