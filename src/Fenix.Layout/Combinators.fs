module Fenix.Layout.Combinators

open Fenix.Core

// ════════════════════════════════════════════════════════════
// LAYOUT COMBINATORS
// ════════════════════════════════════════════════════════════

let private defaultNode =
    { Layout = LayoutProps.Default
      Children = [||]
      MeasureContent = None
      TextBlockData = None
      Parent = None
      CachedConstraint = None
      CachedMeasure = None
      CachedArrange = None
      IsMeasureValid = true
      IsArrangeValid = true }

/// A plain node. The name only labels the node where it is built; layout ignores it.
let elem (_: string) (children: LayoutNode[]) : LayoutNode =
    { defaultNode with Children = children }

let row (gap: float32) (children: LayoutNode[]) : LayoutNode =
    { defaultNode with
        Layout =
            { LayoutProps.Default with
                Direction = Direction.Row
                Gap = gap }
        Children = children }

let col (gap: float32) (children: LayoutNode[]) : LayoutNode =
    { defaultNode with
        Layout =
            { LayoutProps.Default with
                Direction = Direction.Column
                Gap = gap }
        Children = children }

let overlay (layers: LayoutNode[]) : LayoutNode =
    { defaultNode with
        Layout =
            { LayoutProps.Default with
                Direction = Direction.Overlay }
        Children = layers }

// ════════════════════════════════════════════════════════════
// PROPS - Size
// ════════════════════════════════════════════════════════════

let width (d: Dim) (n: LayoutNode) : LayoutNode =
    { n with
        Layout = { n.Layout with Width = Some d } }

let height (d: Dim) (n: LayoutNode) : LayoutNode =
    { n with
        Layout = { n.Layout with Height = Some d } }

let size (w: Dim) (h: Dim) (n: LayoutNode) : LayoutNode = n |> width w |> height h

let fill (n: LayoutNode) : LayoutNode = n |> width Dim.Fill |> height Dim.Fill

let minWidth (v: float32) (n: LayoutNode) : LayoutNode =
    { n with
        Layout = { n.Layout with MinWidth = Some v } }

let maxWidth (v: float32) (n: LayoutNode) : LayoutNode =
    { n with
        Layout = { n.Layout with MaxWidth = Some v } }

let minHeight (v: float32) (n: LayoutNode) : LayoutNode =
    { n with
        Layout = { n.Layout with MinHeight = Some v } }

let maxHeight (v: float32) (n: LayoutNode) : LayoutNode =
    { n with
        Layout = { n.Layout with MaxHeight = Some v } }

// ════════════════════════════════════════════════════════════
// PROPS - Flex
// ════════════════════════════════════════════════════════════

let grow (n: float32) (node: LayoutNode) : LayoutNode =
    { node with
        Layout = { node.Layout with Grow = n } }

let shrink (n: float32) (node: LayoutNode) : LayoutNode =
    { node with
        Layout = { node.Layout with Shrink = n } }

let noGrow (node: LayoutNode) : LayoutNode = node |> grow 0f

// ════════════════════════════════════════════════════════════
// PROPS - Alignment
// ════════════════════════════════════════════════════════════

let alignStart (n: LayoutNode) : LayoutNode =
    { n with
        Layout =
            { n.Layout with
                AlignSelf = Some Align.Start } }

let alignCenter (n: LayoutNode) : LayoutNode =
    { n with
        Layout =
            { n.Layout with
                AlignSelf = Some Align.Center } }

let alignEnd (n: LayoutNode) : LayoutNode =
    { n with
        Layout =
            { n.Layout with
                AlignSelf = Some Align.End } }

let alignStretch (n: LayoutNode) : LayoutNode =
    { n with
        Layout =
            { n.Layout with
                AlignSelf = Some Align.Stretch } }

let justifyStart (n: LayoutNode) : LayoutNode =
    { n with
        Layout =
            { n.Layout with
                Justify = Justify.Start } }

let justifyCenter (n: LayoutNode) : LayoutNode =
    { n with
        Layout =
            { n.Layout with
                Justify = Justify.Center } }

let justifyEnd (n: LayoutNode) : LayoutNode =
    { n with
        Layout = { n.Layout with Justify = Justify.End } }

let justifyBetween (n: LayoutNode) : LayoutNode =
    { n with
        Layout =
            { n.Layout with
                Justify = Justify.SpaceBetween } }

// ════════════════════════════════════════════════════════════
// PROPS - Spacing
// ════════════════════════════════════════════════════════════

let padding (v: float32) (n: LayoutNode) : LayoutNode =
    { n with
        Layout =
            { n.Layout with
                Padding = Edges.Uniform v } }

let paddingX (v: float32) (n: LayoutNode) : LayoutNode =
    { n with
        Layout =
            { n.Layout with
                Padding =
                    { n.Layout.Padding with
                        Left = v
                        Right = v } } }

let paddingY (v: float32) (n: LayoutNode) : LayoutNode =
    { n with
        Layout =
            { n.Layout with
                Padding =
                    { n.Layout.Padding with
                        Top = v
                        Bottom = v } } }

let margin (v: float32) (n: LayoutNode) : LayoutNode =
    { n with
        Layout =
            { n.Layout with
                Margin = Edges.Uniform v } }

let marginX (v: float32) (n: LayoutNode) : LayoutNode =
    { n with
        Layout =
            { n.Layout with
                Margin =
                    { n.Layout.Margin with
                        Left = v
                        Right = v } } }

let marginY (v: float32) (n: LayoutNode) : LayoutNode =
    { n with
        Layout =
            { n.Layout with
                Margin =
                    { n.Layout.Margin with
                        Top = v
                        Bottom = v } } }

// ════════════════════════════════════════════════════════════
// PROPS - Overflow
// ════════════════════════════════════════════════════════════

let overflow (v: Overflow) (n: LayoutNode) : LayoutNode =
    { n with
        Layout = { n.Layout with Overflow = v } }

let clip (n: LayoutNode) : LayoutNode = n |> overflow Overflow.Hidden

let scrollable (n: LayoutNode) : LayoutNode = n |> overflow Overflow.Scroll

// ════════════════════════════════════════════════════════════
// PROPS - Placement, aspect and grid
// ════════════════════════════════════════════════════════════

let absolute (placement: Placement) (n: LayoutNode) : LayoutNode =
    { n with
        Layout =
            { n.Layout with
                Position = Absolute placement } }

let aspectRatio (ratio: float32) (n: LayoutNode) : LayoutNode =
    { n with
        Layout =
            { n.Layout with
                AspectRatio = Some ratio } }

let grid (columns: Dim list) (gap: float32) (children: LayoutNode[]) : LayoutNode =
    { defaultNode with
        Layout =
            { LayoutProps.Default with
                Direction =
                    Direction.Grid
                        { Columns = columns
                          RowGap = None
                          MinColumn = None }
                Gap = gap }
        Children = children }

let autoGrid (minColumn: float32) (gap: float32) (children: LayoutNode[]) : LayoutNode =
    { defaultNode with
        Layout =
            { LayoutProps.Default with
                Direction =
                    Direction.Grid
                        { Columns = [ Fr 1f ]
                          RowGap = None
                          MinColumn = Some minColumn }
                Gap = gap }
        Children = children }

let gridSpan (span: int) (n: LayoutNode) : LayoutNode =
    { n with
        Layout = { n.Layout with GridSpan = span } }

let measured (measureContent: LayoutConstraint -> Size) (n: LayoutNode) : LayoutNode =
    { n with
        MeasureContent = Some measureContent }
