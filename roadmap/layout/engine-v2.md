# Layout Engine v2 — Technical Deep-Dive

> Historical: superseded by [ROADMAP.md](../../ROADMAP.md) and [roadmap/plan/](../plan/). Kept for traceability.

> Last updated: 2026-09-08
> Status: historical design reference

This document records the original v2 design. The current implementation already has separate measure/arrange passes and the `LayoutManager`; remaining hardening work is tracked as P1.T7 in [roadmap/plan/01-platform-runtime.md](../plan/01-platform-runtime.md).

---

## Current State Assessment

The pre-v2 baseline was a single-pass layout algorithm in `LayoutCompute.fs`. It has since been replaced by `Measure.fs`, `Arrange.fs`, and `LayoutManager.fs` while retaining `LayoutCompute.compute` as the public entry point.

The following issues describe that pre-v2 baseline and are retained for design history, not as a current-state report.

### Known Issues

| Issue | Severity | Symptom |
|---|---|---|
| No measure/arrange separation | Critical | Content-based sizing (`Auto`) does not work |
| Min/Max constraints ignored | High | `MinWidth`, `MaxWidth` stored but never read |
| Margin ignored | High | `Margin` field exists but `positionChildren` never applies it |
| `Dim.Auto` resolves to `available` | Medium | Auto should mean "size to content" |
| No dirty tracking | High | Every frame recalculates entire tree |
| Grow/shrink ignores min/max | Medium | Can shrink below MinWidth, grow beyond MaxWidth |
| Wrap cross-axis accumulation | Medium | `accumulatedCross` adds line gaps incorrectly |
| No constraint propagation | High | Children always see container's full size |

### What to Keep

- Flexbox mental model (Direction, Justify, Align, Wrap, Grow, Shrink, Gap)
- Record-based immutable style
- Combinator API (`row`, `col`, `elem`, prop functions)
- Test structure (129 tests across the current layout suite)

---

## New Types

### LayoutConstraint

```fsharp
[<Struct>]
type LayoutConstraint =
    { MinWidth: float32
      MaxWidth: float32
      MinHeight: float32
      MaxHeight: float32 }
    member this.Deflate(edges: Edges) : LayoutConstraint =
        { MinWidth = max 0f (this.MinWidth - edges.Left - edges.Right)
          MaxWidth = max 0f (this.MaxWidth - edges.Left - edges.Right)
          MinHeight = max 0f (this.MinHeight - edges.Top - edges.Bottom)
          MaxHeight = max 0f (this.MaxHeight - edges.Top - edges.Bottom) }
    member this.Clamp(size: Size) : Size =
        { Width = clamp this.MinWidth size.Width this.MaxWidth
          Height = clamp this.MinHeight size.Height this.MaxHeight }
    static member Infinite =
        { MinWidth = 0f; MaxWidth = infinityf; MinHeight = 0f; MaxHeight = infinityf }
    static member Exactly(w, h) =
        { MinWidth = w; MaxWidth = w; MinHeight = h; MaxHeight = h }
```

### MeasureResult and ArrangeResult

```fsharp
type MeasureResult =
    { DesiredSize: Size
      Children: MeasureResult[] }

type ArrangeResult =
    { Rect: Rect
      Children: ArrangeResult[] }
```

### Updated LayoutNode

```fsharp
type LayoutNode =
    { Layout: LayoutProps
      Children: LayoutNode[]
      MeasureContent: (LayoutConstraint -> Size) option
      mutable CachedConstraint: LayoutConstraint option
      mutable CachedMeasure: MeasureResult option
      mutable CachedArrange: ArrangeResult option
      mutable IsMeasureValid: bool
      mutable IsArrangeValid: bool }
```

### Size Helpers

```fsharp
module Size =
    let inline infinity = { Width = infinityf; Height = infinityf }
    let inline zero = { Width = 0f; Height = 0f }
    let inline deflate (e: Edges) (s: Size) =
        { Width = max 0f (s.Width - e.Left - e.Right)
          Height = max 0f (s.Height - e.Top - e.Bottom) }
    let inline inflate (e: Edges) (s: Size) =
        { Width = s.Width + e.Left + e.Right
          Height = s.Height + e.Top + e.Bottom }
    let inline elemWiseMin (a: Size) (b: Size) = { Width = min a.Width b.Width; Height = min a.Height b.Height }
    let inline elemWiseMax (a: Size) (b: Size) = { Width = max a.Width b.Width; Height = max a.Height b.Height }
```

---

## Two-Pass Algorithm

### Top-Level API

```fsharp
module LayoutEngine =
    let measure (constraint: LayoutConstraint) (node: LayoutNode) : MeasureResult
    let arrange (rect: Rect) (node: LayoutNode) : ArrangeResult
    let computeLayout (constraint: LayoutConstraint) (node: LayoutNode) : ArrangeResult
```

### Measure Pass Flow

```
measure(constraint, node)
  |
  +--1. Apply min/max from LayoutProps onto constraint
  |   (tighter of constraint.Min vs node.MinWidth, constraint.Max vs node.MaxWidth)
  |
  +--2. Deflate constraint by Padding
  |   (contentConstraint = constraint.Deflate(node.Padding))
  |
  +--3. If leaf (no children):
  |     desiredSize = measureContent ? measureContent(contentConstraint)
  |                    : defaultLeafSize(contentConstraint)
  |     Clamp to contentConstraint
  |
  +--4. If container (has children):
  |     (a) Resolve Fr units -> child fixed sizes
  |     (b) Measure each child with constraint computed by layout strategy
  |         - For flexbox row: main-axis = unbounded, cross-axis = contentConstraint
  |         - For flexbox column: cross-axis = unbounded, main-axis = contentConstraint
  |     (c) Apply grow/shrink based on desired sizes vs available space
  |     (d) DesiredSize = accumulated children + padding
  |     (e) Clamp to node's own constraint
  |
  +--5. Return MeasureResult { DesiredSize; Children = childResults }
```

**Critical difference**: Each child is measured with a constraint representing what it *could* occupy, not what the parent has. The child responds with what it *wants*. Then the parent negotiates.

### Arrange Pass Flow

```
arrange(finalRect, measureResult)
  |
  +--1. Deduct Padding from finalRect -> contentRect
  |
  +--2. For each child (using measureResult.DesiredSize + child's layout props):
  |     (a) Compute childRect based on:
  |         - Child's desired size (from Measure)
  |         - Available space in contentRect
  |         - Alignment (Stretch -> fill cross-axis, Start/Center/End -> position within)
  |         - Margin (deduct from child's slot)
  |     (b) Recursively arrange child with childRect
  |
  +--3. Return ArrangeResult { Rect = finalRect; Children = arrangedChildren }
```

### How This Fixes Specific Problems

| Problem | Fix |
|---|---|
| Auto sizing | `Dim.Auto` maps to "size to content" via `MeasureContent` callback |
| Content-based sizing | Measure pass collects child desired sizes; parent uses them for grow/shrink |
| Fr units | Resolved during measure, resulting in fixed pixel constraints for children |
| Grow/shrink | Applied during measure *after* children report desired sizes; respects min/max |
| Min/Max constraints | Applied in step 1 of measure, enforce limits on output |
| Margin | Applied during arrange (step 2a), deduct from slot before positioning |
| Cross-axis alignment | Arrange pass handles positioning within allocated slot |

---

## Layout Manager & Dirty Tracking

### LayoutManager

```fsharp
type LayoutManager() =
    let measureQueue = LayoutQueue()
    let arrangeQueue = LayoutQueue()

    member .InvalidateMeasure(node: LayoutNode)
    member .InvalidateArrange(node: LayoutNode)
    member .ExecutePass(root: LayoutNode, rootConstraint: LayoutConstraint) : ArrangeResult
    member .ChildDesiredSizeChanged(parent: LayoutNode)
```

### Deferred Execution Pattern

1. `InvalidateMeasure(node)` -> add to queue, schedule pass
2. Pass begins: drain measure queue, then arrange queue
3. If arranging invalidates a new measure -> go around again
4. Max 10 passes (cycle detection)
5. After convergence -> render

### Dirty Tracking

```fsharp
type LayoutNodeState =
    { mutable IsMeasureValid: bool
      mutable IsArrangeValid: bool
      mutable PreviousConstraint: LayoutConstraint option
      mutable PreviousArrangeRect: Rect option
      mutable InMeasureQueue: bool
      mutable InArrangeQueue: bool }
```

**When does measure become invalid?**
- Width/Height/Min/Max/Grow/Shrink/Wrap/Gap/Padding/Margin changes
- Child added/removed/reordered
- Child desired size changes
- Content changes (text, etc.)

**When does arrange become invalid?**
- Measure becomes invalid (cascading)
- Alignment/Justify changes
- Parent's arranged rect changes

### Cycle Detection

Track how many times a node has been re-enqueued per pass. If > 10, log warning and stop measuring that subtree (keep previous result).

---

## Edge Cases & Correctness

### Min/Max Constraint Enforcement

```fsharp
let effectiveConstraint =
    { MinWidth = max constraint.MinWidth (defaultArg node.MinWidth 0f)
      MaxWidth = min constraint.MaxWidth (defaultArg node.MaxWidth infinityf)
      MinHeight = max constraint.MinHeight (defaultArg node.MinHeight 0f)
      MaxHeight = min constraint.MaxHeight (defaultArg node.MaxHeight infinityf) }

let desiredSize = constraint.Clamp(computedDesiredSize)
```

### Margin Handling

In arrange: margin subtracted from child's allocated slot before calling child.arrange:

```fsharp
let slotRect = computeChildSlot(parentContentRect, child, childDesiredSize)
let margin = child.Layout.Margin
let childRect =
    { X = slotRect.X + margin.Left
      Y = slotRect.Y + margin.Top
      Width = slotRect.Width - margin.Left - margin.Right
      Height = slotRect.Height - margin.Top - margin.Bottom }
```

In measure: DesiredSize includes margin:

```fsharp
{ desiredSize with Width = desiredSize.Width + margin.Left + margin.Right
                   Height = desiredSize.Height + margin.Top + margin.Bottom }
```

### Proper Fr Resolution

```fsharp
let frAllocation (children: LayoutNode[]) (availableMain: float32) =
    let fixedMain = children |> sumBy (fun c -> if isFixed c then resolvedMainSize c else 0f)
    let totalFr = children |> sumBy (fun c -> frValue c)
    let frSpace = max 0f (availableMain - fixedMain)
    let frUnit = if totalFr > 0f then frSpace / totalFr else 0f
    children |> map (fun c -> frValue c * frUnit)
```

### Grow Respecting MaxWidth

```fsharp
let growChild child remaining =
    let desired = child.MeasureResult.DesiredSize
    let maxW = defaultArg child.Layout.MaxWidth infinityf
    let maxH = defaultArg child.Layout.MaxHeight infinityf
    let growAmount = remaining * (child.Layout.Grow / totalGrow)
    { Width = min maxW (desired.Width + growAmount)
      Height = min maxH (desired.Height + growAmount) }
```

### Shrink Respecting MinWidth

```fsharp
let shrinkChild child overflow =
    let desired = child.MeasureResult.DesiredSize
    let minW = defaultArg child.Layout.MinWidth 0f
    let shrinkAmount = overflow * (child.Layout.Shrink / totalShrink)
    let newW = max minW (desired.Width - shrinkAmount)
    { desired with Width = newW }
```

If some children hit their min before others, remaining overflow is redistributed among children that can still shrink.

---

## Performance Strategy

### Caching Strategy

- **Measure result cache**: keyed by `(LayoutNode identity, LayoutConstraint)`. Same constraint = cached result.
- **Arrange result cache**: keyed by `(LayoutNode identity, Rect)`. Same rect = skip.
- **Cache invalidation**: When property changes, invalidated node and all ancestors marked dirty.
- **Sparse re-layout**: Only dirty subtrees re-measured/re-arranged.

### Benchmarks to Add

- `MeasureBench`: Deep tree, wide tree, mixed
- `ArrangeBench`: After measure, positioning cost
- `CacheHitBench`: Re-measuring with same constraints
- `InvalidationBench`: Partial tree updates

### Allocation Budget

- `LayoutConstraint` is a struct — zero allocation
- `MeasureResult` / `ArrangeResult` allocated per-call (output)
- Internal caches use `ConditionalWeakTable` or dictionaries with `LayoutNode` identity
- Fr allocations: avoid temp arrays; use `Array.map` in-place

---

## API & Testing

### Public API

```fsharp
module Fenix.Layout.Engine
    let compute (constraint: LayoutConstraint) (node: LayoutNode) : ArrangeResult

module Fenix.Layout.Combinators
    // Existing API unchanged
```

### Backward Compatibility

Old `LayoutCompute.compute : Size -> LayoutNode -> LayoutResult` deprecated but kept during transition. New code uses `Engine.compute : LayoutConstraint -> LayoutNode -> ArrangeResult`.

### New Tests

| Test | Description |
|---|---|
| MinMaxConstraintTests | MinWidth/MaxWidth/MinHeight/MaxHeight enforcement |
| AutoSizeTests | Content-based sizing with MeasureContent callback |
| MarginLayoutTests | Margin affecting slot size and position |
| MeasureArrangeTests | Verify separate passes produce correct results |
| LayoutCacheTests | Dirty tracking, reusability of cached results |
| FrUnitTests | Fr with fixed children, Fr with grow, Fr with min/max |
| ConstraintPropagationTests | Constraints properly flow down tree |
| CycleDetectionTests | Layout manager handles cycles gracefully |

### Staged Introduction

1. New core types + measure/arrange algorithm
2. Run old and new in parallel, compare outputs
3. Once all tests pass, switch to new engine
4. Remove old `LayoutCompute.fs`
