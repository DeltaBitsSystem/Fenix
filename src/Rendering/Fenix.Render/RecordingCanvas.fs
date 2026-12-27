namespace Fenix.Render.Testing

open Fenix.Core
open Fenix.Render

/// One recorded drawing call.
type CanvasOp =
    | OpClear of Color
    | OpRect of Rect * FillStyle option * StrokeStyle option
    | OpRoundedRect of Rect * radius: float32 * FillStyle option * StrokeStyle option
    | OpLine of Point * Point * StrokeStyle
    | OpText of string * Point * TextStyle
    | OpGlyphs of GlyphRun * Point * Color
    | OpImage of ImageHandle * Rect
    | OpPath of Path * FillStyle option * StrokeStyle option
    | OpPathStroked of Path * FillStyle option * StrokeStyle * PathStrokeOptions
    | OpPathGradient of Path * LinearGradient * StrokeStyle option
    | OpGradient of Rect * radius: float32 * LinearGradient
    | OpShadow of Rect * radius: float32 * Shadow
    | OpPushClip of Rect
    | OpPushClipPath of Path
    | OpPopClip

/// A canvas that records calls instead of drawing, for testing painters and
/// custom controls without a GPU. Text measures as `0.6 * size` per char, with a line box of
/// `size` and the baseline `0.8 * size` below its top. `OpText` records the baseline origin.
type RecordingCanvas() =
    let ops = ResizeArray<CanvasOp>()
    let mutable saves = 0

    member _.Ops = List.ofSeq ops
    member _.Clear() = ops.Clear()

    member _.Texts =
        ops
        |> Seq.choose (fun op ->
            match op with
            | OpText(text, _, _) -> Some text
            | _ -> None)
        |> List.ofSeq

    member _.RoundedRects =
        ops
        |> Seq.choose (fun op ->
            match op with
            | OpRoundedRect(rect, radius, fill, stroke) -> Some(rect, radius, fill, stroke)
            | _ -> None)
        |> List.ofSeq

    /// Stroke options of every styled stroke, in draw order.
    member _.StrokeOptions =
        ops
        |> Seq.choose (fun op ->
            match op with
            | OpPathStroked(_, _, _, options) -> Some options
            | _ -> None)
        |> List.ofSeq

    member _.Paths =
        ops
        |> Seq.choose (fun op ->
            match op with
            | OpPath(path, fill, stroke) -> Some(path, fill, stroke)
            | OpPathStroked(path, fill, stroke, _) -> Some(path, fill, Some stroke)
            | _ -> None)
        |> List.ofSeq

    static member MeasureText(text: string, style: TextStyle) : TextMetrics =
        { Width = float32 text.Length * style.Size * 0.6f
          Height = style.Size
          Baseline = style.Size * 0.8f }

    interface ICanvas with
        member _.Clear color = ops.Add(OpClear color)
        member _.DrawRect(rect, fill, stroke) = ops.Add(OpRect(rect, fill, stroke))

        member _.DrawRoundedRect(rect, radius, fill, stroke) =
            ops.Add(OpRoundedRect(rect, radius, fill, stroke))

        member _.DrawLine(a, b, stroke) = ops.Add(OpLine(a, b, stroke))
        member _.DrawText(text, origin, style) = ops.Add(OpText(text, origin, style))

        member _.MeasureText(text, style) =
            RecordingCanvas.MeasureText(text, style)

        member _.DrawImage(image, rect) = ops.Add(OpImage(image, rect))
        member _.PushClip rect = ops.Add(OpPushClip rect)
        member _.PopClip() = ops.Add OpPopClip
        member _.PushTransform _ = ()
        member _.PopTransform() = ()

        member _.Save() =
            saves <- saves + 1
            saves

        member _.RestoreTo _ = ()
        member _.DrawRectGradient(rect, gradient, _) = ops.Add(OpGradient(rect, 0f, gradient))

        member _.DrawRoundedRectGradient(rect, radius, gradient, _) =
            ops.Add(OpGradient(rect, radius, gradient))

        member _.DrawRectShadow(rect, shadow, fill, stroke) =
            ops.Add(OpShadow(rect, 0f, shadow))
            ops.Add(OpRect(rect, fill, stroke))

        member _.DrawRoundedRectShadow(rect, radius, shadow, fill, stroke) =
            ops.Add(OpShadow(rect, radius, shadow))
            ops.Add(OpRoundedRect(rect, radius, fill, stroke))

        member _.DrawPath(path, fill, stroke) = ops.Add(OpPath(path, fill, stroke))
        member _.PushLayer _ = ()
        member _.PopLayer() = ()
        member _.DrawImage(image, rect, _) = ops.Add(OpImage(image, rect))

    interface IGlyphCanvas with
        member _.DrawGlyphs(run, origin, color) = ops.Add(OpGlyphs(run, origin, color))

    interface IGradientPathCanvas with
        member _.DrawPathGradient(path, gradient, stroke) =
            ops.Add(OpPathGradient(path, gradient, stroke))

    interface IPathClipCanvas with
        member _.PushClipPath(path) = ops.Add(OpPushClipPath path)

    interface IStyledPathCanvas with
        member _.DrawPathStroked(path, fill, stroke, options) =
            ops.Add(OpPathStroked(path, fill, stroke, options))
