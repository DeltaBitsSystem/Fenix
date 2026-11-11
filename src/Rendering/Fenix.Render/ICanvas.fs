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

module CanvasPaths =
    let drawPathStroked (canvas: ICanvas) path fill (stroke: StrokeStyle) options =
        match canvas with
        | :? IStyledPathCanvas as styled -> styled.DrawPathStroked(path, fill, stroke, options)
        | _ -> canvas.DrawPath(path, fill, Some stroke)
