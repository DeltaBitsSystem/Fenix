namespace Fenix.Core

open System.Numerics

type Matrix3x2 = System.Numerics.Matrix3x2

// ════════════════════════════════════════════════════════════
// GEOMETRY
// ════════════════════════════════════════════════════════════

[<Struct>]
type Point = { X: float32; Y: float32 }

[<Struct>]
type Size = { Width: float32; Height: float32 }

[<Struct>]
type Rect =
    { X: float32
      Y: float32
      Width: float32
      Height: float32 }

    member this.Right = this.X + this.Width
    member this.Bottom = this.Y + this.Height

    member this.Contains(p: Point) =
        p.X >= this.X && p.X <= this.Right && p.Y >= this.Y && p.Y <= this.Bottom

// ════════════════════════════════════════════════════════════
// DIMENSIONS
// ════════════════════════════════════════════════════════════

/// A size or an offset along one axis.
/// `Px` is logical pixels, `Fr` a flex weight shared with siblings, `Percent` a share (0 to 100)
/// of the parent's content box, `Fill` the whole content box and `Auto` the measured content.
[<Struct>]
type Dim =
    | Px of float32
    | Fr of float32
    | Auto
    | Fill
    | Percent of percent: float32

// ════════════════════════════════════════════════════════════
// ENUMS
// ════════════════════════════════════════════════════════════

/// One track of a grid's column template: `Px` fixed, `Fr` a share of the width left after the
/// other tracks, `Percent` a share of the grid's content width, `Auto` the widest cell in the
/// column. `Fill` counts as `Fr 1`.
type GridTemplate =
    {
        Columns: Dim list
        /// Space between rows; `None` uses the container's gap, which always separates columns.
        RowGap: float32 option
        /// When set, the grid ignores `Columns` and fits as many equal columns of at least this width
        /// as there is room for, never more than it has children.
        MinColumn: float32 option
    }

type Direction =
    | Row
    | Column
    | Overlay
    /// Children fill the cells left to right and wrap into auto-sized rows.
    | Grid of GridTemplate

type Justify =
    | Start
    | Center
    | End
    | SpaceBetween

type Align =
    | Start
    | Center
    | End
    | Stretch

type Wrap =
    | NoWrap
    | Wrap

type Overflow =
    | Visible
    | Hidden
    | Scroll

// ════════════════════════════════════════════════════════════
// EDGES (padding, margin)
// ════════════════════════════════════════════════════════════

[<Struct>]
type Edges =
    { Left: float32
      Top: float32
      Right: float32
      Bottom: float32 }

    static member Uniform(v) =
        { Left = v
          Top = v
          Right = v
          Bottom = v }

    static member Zero = Edges.Uniform 0f

// ════════════════════════════════════════════════════════════
// COLOR
// ════════════════════════════════════════════════════════════

[<Struct>]
type Color =
    { R: byte
      G: byte
      B: byte
      A: byte }

    static member rgb r g b = { R = r; G = g; B = b; A = 255uy }
    static member rgba r g b a = { R = r; G = g; B = b; A = a }
    static member White = Color.rgb 255uy 255uy 255uy
    static member Black = Color.rgb 0uy 0uy 0uy
    static member Transparent = { R = 0uy; G = 0uy; B = 0uy; A = 0uy }

    /// Parses CSS hex colors: `#rgb`, `#rrggbb` or `#rrggbbaa` (alpha last).
    static member tryHex(value: string) : Color option =
        let hexValue (c: char) =
            if c >= '0' && c <= '9' then int c - int '0'
            elif c >= 'a' && c <= 'f' then int c - int 'a' + 10
            elif c >= 'A' && c <= 'F' then int c - int 'A' + 10
            else -1

        if isNull value then
            None
        else
            let digits = value.Trim().TrimStart('#')

            if digits |> Seq.exists (fun c -> hexValue c < 0) then
                None
            else
                let pair index =
                    byte (hexValue digits.[index] * 16 + hexValue digits.[index + 1])

                let single index = byte (hexValue digits.[index] * 17)

                match digits.Length with
                | 3 -> Some(Color.rgb (single 0) (single 1) (single 2))
                | 6 -> Some(Color.rgb (pair 0) (pair 2) (pair 4))
                | 8 -> Some(Color.rgba (pair 0) (pair 2) (pair 4) (pair 6))
                | _ -> None

    /// Parses CSS hex colors; throws on invalid input (use for literals).
    static member hex(value: string) : Color =
        match Color.tryHex value with
        | Some color -> color
        | None -> invalidArg (nameof value) (sprintf "'%s' is not a #rgb, #rrggbb or #rrggbbaa color." value)

    /// The same color at `opacity` (0..1) of full alpha.
    member this.WithOpacity(opacity: float32) =
        let alpha =
            byte (System.Math.Round(float (System.Math.Clamp(opacity, 0f, 1f)) * 255.0))

        Color.rgba this.R this.G this.B alpha

    /// This color composited over `background` (sRGB "source over"), as an
    /// opaque color: `accent.WithOpacity(0.13f).Over surface`.
    member this.Over(background: Color) =
        let alpha = float32 this.A / 255f

        let channel (top: byte) (bottom: byte) =
            byte (System.MathF.Round(float32 top * alpha + float32 bottom * (1f - alpha)))

        Color.rgb (channel this.R background.R) (channel this.G background.G) (channel this.B background.B)

// ════════════════════════════════════════════════════════════
// STYLES
// ════════════════════════════════════════════════════════════

type StrokeStyle = { Width: float32; Color: Color }
type FillStyle = { Color: Color }

type TextStyle =
    { FontFamily: string
      Size: float32
      Color: Color
      Bold: bool
      Italic: bool }

    static member Default =
        { FontFamily = "Arial"
          Size = 16f
          Color = Color.Black
          Bold = false
          Italic = false }

type Shadow =
    { OffsetX: float32
      OffsetY: float32
      Blur: float32
      Spread: float32
      Color: Color }

    static member Drop(x, y, blur, color) =
        { OffsetX = x
          OffsetY = y
          Blur = blur
          Spread = 0f
          Color = color }

type GradientDirection =
    | ToTop
    | ToBottom
    | ToLeft
    | ToRight
    | ToTopLeft
    | ToTopRight
    | ToBottomLeft
    | ToBottomRight
    | Angle of degrees: float

type GradientStop = { Color: Color; Offset: float32 }

type LinearGradient =
    { Direction: GradientDirection
      Stops: GradientStop[] }

    static member Vertical(topColor: Color, bottomColor: Color) =
        { Direction = GradientDirection.ToBottom
          Stops = [| { Color = topColor; Offset = 0f }; { Color = bottomColor; Offset = 1f } |] }

[<Struct>]
type TextMetrics =
    { Width: float32
      Height: float32
      Baseline: float32 }

/// Tightly packed, top-down RGBA8 pixels. One pixel is four bytes. The pixel array
/// must not be mutated after the first upload; renderers cache the uploaded texture.
type ImageData =
    { Width: int
      Height: int
      Pixels: byte[] }

    static member Empty =
        { Width = 0
          Height = 0
          Pixels = Array.empty<byte> }

type ImageHandle = ImageHandle of ImageData

/// Qualified access: a bare `Fill` must mean `Dim.Fill` in layout code that opens Fenix.Core.
[<RequireQualifiedAccess>]
type ImageFit =
    | Contain
    | Cover
    | Fill
    | ScaleDown

// ════════════════════════════════════════════════════════════
// TEXT RUNS (inline styled text segments)
// ════════════════════════════════════════════════════════════

type TextRun = { Text: string; Style: TextStyle }

type TextBlockData =
    { Runs: TextRun[]
      LineHeight: float32
      ShowLineNumbers: bool
      LineNumberColor: Color
      LineNumberWidth: float32
      CurrentLine: int
      CurrentLineHighlight: Color
      Wrap: bool }

module TextBlockData =
    let Default =
        { Runs = [||]
          LineHeight = 20f
          ShowLineNumbers = false
          LineNumberColor = Color.rgb 110uy 110uy 110uy
          LineNumberWidth = 48f
          CurrentLine = -1
          CurrentLineHighlight = Color.Transparent
          Wrap = false }

// ════════════════════════════════════════════════════════════
// LAYOUT CONSTRAINT (v2 — replaces bare Size for measure constraints)
// ════════════════════════════════════════════════════════════

[<Struct>]
type LayoutConstraint =
    { MinWidth: float32
      MaxWidth: float32
      MinHeight: float32
      MaxHeight: float32 }

    member this.Deflate(edges: Edges) =
        { MinWidth = max 0f (this.MinWidth - edges.Left - edges.Right)
          MaxWidth = max 0f (this.MaxWidth - edges.Left - edges.Right)
          MinHeight = max 0f (this.MinHeight - edges.Top - edges.Bottom)
          MaxHeight = max 0f (this.MaxHeight - edges.Top - edges.Bottom) }

    member this.Clamp(size: Size) =
        { Width = min (max size.Width this.MinWidth) this.MaxWidth
          Height = min (max size.Height this.MinHeight) this.MaxHeight }

    static member Infinite =
        { MinWidth = 0f
          MaxWidth = infinityf
          MinHeight = 0f
          MaxHeight = infinityf }

    member this.Intersect(other: LayoutConstraint) =
        { MinWidth = max this.MinWidth other.MinWidth
          MaxWidth = min this.MaxWidth other.MaxWidth
          MinHeight = max this.MinHeight other.MinHeight
          MaxHeight = min this.MaxHeight other.MaxHeight }

    static member Exactly(w, h) =
        { MinWidth = w
          MaxWidth = w
          MinHeight = h
          MaxHeight = h }

// ════════════════════════════════════════════════════════════
// MEASURE / ARRANGE RESULTS (v2 — separate passes)
// ════════════════════════════════════════════════════════════

type MeasureResult =
    { DesiredSize: Size
      Children: MeasureResult[] }

type ArrangeResult =
    { Rect: Rect
      Children: ArrangeResult[] }

// ════════════════════════════════════════════════════════════
// SIZE EXTENSIONS (v2 — helpers for constraint math)
// ════════════════════════════════════════════════════════════

[<RequireQualifiedAccess>]
module Size =
    let infinity =
        { Width = infinityf
          Height = infinityf }

    let zero = { Width = 0f; Height = 0f }

    let deflate (e: Edges) (s: Size) =
        { Width = max 0f (s.Width - e.Left - e.Right)
          Height = max 0f (s.Height - e.Top - e.Bottom) }

    let inflate (e: Edges) (s: Size) =
        { Width = s.Width + e.Left + e.Right
          Height = s.Height + e.Top + e.Bottom }

    let min (a: Size) (b: Size) =
        { Width = min a.Width b.Width
          Height = min a.Height b.Height }

    let max (a: Size) (b: Size) =
        { Width = max a.Width b.Width
          Height = max a.Height b.Height }

    let elemWiseMin (a: Size) (b: Size) = min a b
    let elemWiseMax (a: Size) (b: Size) = max a b

    let lerp (t: float32) (a: Size) (b: Size) =
        { Width = a.Width + (b.Width - a.Width) * t
          Height = a.Height + (b.Height - a.Height) * t }

// ════════════════════════════════════════════════════════════
// POSITION
// ════════════════════════════════════════════════════════════

/// Where an absolutely placed child sits inside its parent's content box.
/// Offsets take `Px` or `Percent`; any other `Dim` counts as unset. The child's `Anchor`
/// (0 to 1 of its own size) lands on the point the offsets name, so `Left = Percent 50`
/// with `Anchor.X = 0.5` centres it. Without an anchor, `Left`/`Top` pin the child's near
/// edge and `Right`/`Bottom` its far edge. With both `Left` and `Right` set the child stretches
/// between them, and the same for `Top` and `Bottom`.
type Placement =
    {
        Left: Dim option
        Top: Dim option
        Right: Dim option
        Bottom: Dim option
        Anchor: Point option
        /// Keeps the placed child inside the content box when its offsets would push it out.
        ClampInside: bool
    }

    static member Default =
        { Left = None
          Top = None
          Right = None
          Bottom = None
          Anchor = None
          ClampInside = false }

type Position =
    /// Laid out by the parent's direction, taking space from its siblings.
    | Flow
    /// Measured on its own and placed against the parent's content box; takes no space
    /// from siblings and is painted after them in child order.
    | Absolute of Placement

// ════════════════════════════════════════════════════════════
// LAYOUT PROPS
// ════════════════════════════════════════════════════════════

type LayoutProps =
    {
        Direction: Direction
        Width: Dim option
        Height: Dim option
        MinWidth: float32 option
        MaxWidth: float32 option
        MinHeight: float32 option
        MaxHeight: float32 option
        Grow: float32
        Shrink: float32
        Basis: Dim option
        Justify: Justify
        Align: Align
        AlignSelf: Align option
        Wrap: Wrap
        Gap: float32
        Padding: Edges
        Margin: Edges
        Overflow: Overflow
        /// Width divided by height. Fills in the size the props leave open, or fits the node
        /// inside the space it is given when neither axis is set.
        AspectRatio: float32 option
        Position: Position
        /// Number of grid columns this child covers; ignored outside a grid.
        GridSpan: int
    }

    static member Default =
        { Direction = Direction.Row
          Width = None
          Height = None
          MinWidth = None
          MaxWidth = None
          MinHeight = None
          MaxHeight = None
          Grow = 0f
          Shrink = 1f
          Basis = None
          Justify = Justify.Start
          Align = Align.Stretch
          AlignSelf = None
          Wrap = Wrap.NoWrap
          Gap = 0f
          Padding = Edges.Zero
          Margin = Edges.Zero
          Overflow = Overflow.Visible
          AspectRatio = None
          Position = Flow
          GridSpan = 1 }

// ════════════════════════════════════════════════════════════
// LAYOUT NODE (minimal type for layout computation)
// ════════════════════════════════════════════════════════════

type LayoutNode =
    { Layout: LayoutProps
      Children: LayoutNode[]
      MeasureContent: (LayoutConstraint -> Size) option
      TextBlockData: TextBlockData option
      mutable Parent: LayoutNode option
      mutable CachedConstraint: LayoutConstraint option
      mutable CachedMeasure: MeasureResult option
      mutable CachedArrange: ArrangeResult option
      mutable IsMeasureValid: bool
      mutable IsArrangeValid: bool }

// ════════════════════════════════════════════════════════════
// LAYOUT RESULT
// ════════════════════════════════════════════════════════════

type LayoutResult =
    { Node: LayoutNode
      Rect: Rect
      Children: LayoutResult[] }
