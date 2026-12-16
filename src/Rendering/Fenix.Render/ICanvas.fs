namespace Fenix.Render

open Fenix.Core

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
