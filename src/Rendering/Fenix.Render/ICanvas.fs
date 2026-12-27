namespace Fenix.Render

open Fenix.Core

/// The 2D drawing surface. Coordinates are logical pixels, y down.
///
/// Text contract: `DrawText(text, origin, style)` places `origin` at the left end of the
/// baseline. Glyphs rise above `origin.Y` by the ascent and descenders drop below it.
/// `MeasureText` reports `Baseline` as the distance from the top of the line box to the baseline,
/// so a line whose box starts at `top` draws at `top + metrics.Baseline`; `CanvasText.drawTopLeft`
/// does exactly that.
type ICanvas =
    abstract member Clear: Color -> unit
    abstract member DrawRect: Rect * FillStyle option * StrokeStyle option -> unit
    abstract member DrawRoundedRect: Rect * radius: float32 * FillStyle option * StrokeStyle option -> unit
    abstract member DrawLine: Point * Point * StrokeStyle -> unit
    abstract member DrawText: string * Point * TextStyle -> unit
    abstract member MeasureText: string * TextStyle -> TextMetrics
    abstract member DrawImage: ImageHandle * destRect: Rect -> unit
    abstract member PushClip: Rect -> unit
    abstract member PopClip: unit -> unit
    /// Applies inside the transform in place, so a scene drawn under a scale is scaled whole.
    abstract member PushTransform: Matrix3x2 -> unit
    abstract member PopTransform: unit -> unit
    abstract member Save: unit -> int
    abstract member RestoreTo: int -> unit
    abstract member DrawRectGradient: Rect * LinearGradient * StrokeStyle option -> unit
    abstract member DrawRoundedRectGradient: Rect * radius: float32 * LinearGradient * StrokeStyle option -> unit
    abstract member DrawRectShadow: Rect * Shadow * FillStyle option * StrokeStyle option -> unit

    abstract member DrawRoundedRectShadow:
        Rect * radius: float32 * Shadow * FillStyle option * StrokeStyle option -> unit

    abstract member DrawPath: Path * fill: FillStyle option * stroke: StrokeStyle option -> unit
    abstract member PushLayer: LayerOptions -> unit
    abstract member PopLayer: unit -> unit
    abstract member DrawImage: ImageHandle * destRect: Rect * options: ImageOptions -> unit

/// Letters of one face that are already in their places, measured from the left end of the baseline with y down. Unlike
/// `DrawText`, nothing is rounded to pixels or adjusted to them: what was laid out once looks the same at any zoom, in
/// a browser and on paper. `Fenix.Fonts` makes them, with `Shaper` and the key of a `Typeface`.
[<ReferenceEquality>]
type GlyphRun =
    {
        Face: string
        Size: float32
        Glyphs: int[]
        Places: Point[]
        /// The characters each glyph stands for, empty for the ones that only complete another. Documents keep them, so
        /// their text can be searched and copied.
        Texts: string[]
    }

type IGlyphCanvas =
    abstract member DrawGlyphs: GlyphRun * origin: Point * Color -> unit

type IStyledPathCanvas =
    abstract member DrawPathStroked: Path * fill: FillStyle option * stroke: StrokeStyle * PathStrokeOptions -> unit

/// Canvases that can fill a path with a linear gradient. The WebGPU renderer and the recording
/// canvas implement it; `CanvasPaths.drawPathGradient` falls back to a solid fill elsewhere.
type IGradientPathCanvas =
    abstract member DrawPathGradient: Path * LinearGradient * stroke: StrokeStyle option -> unit

/// Canvases that clip subsequent drawing to the inside of a path. The WebGPU renderer writes the
/// path to a stencil buffer; `CanvasPaths.pushClipPath` falls back to the path's bounds elsewhere.
/// A path clip shares the stack with `PushClip`/`PopClip`, so `PopClip` closes either.
type IPathClipCanvas =
    abstract member PushClipPath: Path -> unit

/// Optional canvas capability for drawing a named 3D scene viewport rendered by the presenter.
type ISceneViewportCanvas =
    abstract member DrawSceneViewport: key: string * destRect: Rect * cornerRadius: float32 -> unit

module CanvasPaths =
    let drawPathStroked (canvas: ICanvas) path fill (stroke: StrokeStyle) options =
        match canvas with
        | :? IStyledPathCanvas as styled -> styled.DrawPathStroked(path, fill, stroke, options)
        | _ -> canvas.DrawPath(path, fill, Some stroke)

    /// Fills `path` with `gradient` laid over the path's bounds, then strokes it. A canvas without
    /// gradient support fills with the gradient's middle colour, so the shape still shows.
    let drawPathGradient (canvas: ICanvas) path gradient stroke =
        match canvas with
        | :? IGradientPathCanvas as shaded -> shaded.DrawPathGradient(path, gradient, stroke)
        | _ -> canvas.DrawPath(path, Some { Color = PathGradient.middleColor gradient }, stroke)

    /// Clips subsequent drawing to the inside of `path` (nonzero winding) until `PopClip`. A canvas
    /// without path clipping uses the path's bounds, which keeps the stack balanced.
    let pushClipPath (canvas: ICanvas) (path: Path) =
        match canvas with
        | :? IPathClipCanvas as clipped -> clipped.PushClipPath path
        | _ -> canvas.PushClip(path.Bounds)

module CanvasGlyphs =
    /// Draws letters in their places. Every canvas of Fenix can; one that cannot draws nothing.
    let draw (canvas: ICanvas) (run: GlyphRun) (origin: Point) (color: Color) =
        match canvas with
        | :? IGlyphCanvas as canvas when run.Glyphs.Length > 0 -> canvas.DrawGlyphs(run, origin, color)
        | _ -> ()

module CanvasText =
    /// The baseline y for a line of `text` whose box starts at `top`.
    let baselineFromTop (canvas: ICanvas) text style top =
        top + canvas.MeasureText(text, style).Baseline

    /// Draws `text` with the top-left corner of its line box at `topLeft`.
    let drawTopLeft (canvas: ICanvas) text (topLeft: Point) style =
        canvas.DrawText(
            text,
            { X = topLeft.X
              Y = baselineFromTop canvas text style topLeft.Y },
            style
        )

    /// Draws `text` centered horizontally and vertically inside `bounds`.
    let drawCentered (canvas: ICanvas) text (bounds: Rect) style =
        let metrics = canvas.MeasureText(text, style)

        canvas.DrawText(
            text,
            { X = bounds.X + (bounds.Width - metrics.Width) * 0.5f
              Y = bounds.Y + (bounds.Height - metrics.Height) * 0.5f + metrics.Baseline },
            style
        )
