namespace Fenix.Render.Skia

open SkiaSharp
open Fenix.Core
open Fenix.Render.Skia.Converters

type SkiaCanvas(canvas: SKCanvas) =

    static let _init = SKGraphics.SetResourceCacheTotalByteLimit(4L * 1024L * 1024L)

    let applyFill (paint: SKPaint) (fill: FillStyle) =
        paint.Color <- toSkColor fill.Color
        paint.Style <- SKPaintStyle.Fill
        paint.IsAntialias <- true

    let applyStroke (paint: SKPaint) (stroke: StrokeStyle) =
        paint.Color <- toSkColor stroke.Color
        paint.Style <- SKPaintStyle.Stroke
        paint.StrokeWidth <- stroke.Width
        paint.IsAntialias <- true

    let resolveGradientPoints (rect: Rect) (gradient: LinearGradient) =
        let midX = rect.X + rect.Width / 2f
        let midY = rect.Y + rect.Height / 2f

        match gradient.Direction with
        | GradientDirection.ToTop -> SKPoint(midX, rect.Y), SKPoint(midX, rect.Bottom)
        | GradientDirection.ToBottom -> SKPoint(midX, rect.Bottom), SKPoint(midX, rect.Y)
        | GradientDirection.ToLeft -> SKPoint(rect.X, midY), SKPoint(rect.Right, midY)
        | GradientDirection.ToRight -> SKPoint(rect.Right, midY), SKPoint(rect.X, midY)
        | GradientDirection.ToTopLeft -> SKPoint(rect.X, rect.Y), SKPoint(rect.Right, rect.Bottom)
        | GradientDirection.ToTopRight -> SKPoint(rect.Right, rect.Y), SKPoint(rect.X, rect.Bottom)
        | GradientDirection.ToBottomLeft -> SKPoint(rect.X, rect.Bottom), SKPoint(rect.Right, rect.Y)
        | GradientDirection.ToBottomRight -> SKPoint(rect.Right, rect.Bottom), SKPoint(rect.X, rect.Y)
        | GradientDirection.Angle deg ->
            let rad = (float deg) * System.Math.PI / 180.0
            let dx = cos rad |> float32
            let dy = sin rad |> float32
            let halfW = rect.Width / 2f
            let halfH = rect.Height / 2f
            SKPoint(midX - dx * halfW, midY - dy * halfH), SKPoint(midX + dx * halfW, midY + dy * halfH)

    interface Fenix.Render.ICanvas with
        member _.Clear(color) = canvas.Clear(toSkColor color)

        member _.DrawRect(rect, fill, stroke) =
            fill
            |> Option.iter (fun f ->
                let paint = PaintPool.rent ()
                applyFill paint f
                canvas.DrawRect(toSkRect rect, paint)
                PaintPool.giveBack paint)

            stroke
            |> Option.iter (fun s ->
                let paint = PaintPool.rent ()
                applyStroke paint s
                canvas.DrawRect(toSkRect rect, paint)
                PaintPool.giveBack paint)

        member _.DrawRoundedRect(rect, radius, fill, stroke) =
            let skRect = toSkRect rect

            fill
            |> Option.iter (fun f ->
                let paint = PaintPool.rent ()
                applyFill paint f
                canvas.DrawRoundRect(skRect, radius, radius, paint)
                PaintPool.giveBack paint)

            stroke
            |> Option.iter (fun s ->
                let paint = PaintPool.rent ()
                applyStroke paint s
                canvas.DrawRoundRect(skRect, radius, radius, paint)
                PaintPool.giveBack paint)

        member _.DrawLine(p1, p2, stroke) =
            let paint = PaintPool.rent ()
            applyStroke paint stroke
            canvas.DrawLine(toSkPoint p1, toSkPoint p2, paint)
            PaintPool.giveBack paint

        member _.DrawText(text, position, style) =
            let font = FontCache.getOrCreate (style)
            let paint = PaintPool.rent ()
            paint.Color <- toSkColor style.Color
            canvas.DrawText(text, position.X, position.Y, SKTextAlign.Left, font, paint)
            PaintPool.giveBack paint

        member _.MeasureText(text, style) =
            let font = FontCache.getOrCreate (style)
            let width = font.MeasureText(text)
            let metrics = font.Metrics
            let height = metrics.Descent - metrics.Ascent

            { Width = width
              Height = height
              Baseline = -metrics.Ascent }

        member _.DrawImage(ImageHandle handle, destRect) =
            match handle with
            | :? SKImage as image ->
                let sampling = SKSamplingOptions(SKFilterMode.Nearest, SKMipmapMode.None)
                canvas.DrawImage(image, toSkRect destRect, sampling)
            | _ -> failwith "ImageHandle does not wrap an SKImage"

        member _.PushClip(rect) =
            canvas.Save() |> ignore
            canvas.ClipRect(toSkRect rect)

        member _.PopClip() = canvas.Restore()

        member _.PushTransform(m) =
            canvas.Save() |> ignore
            let mutable matrix = SKMatrix(m.M11, m.M21, m.M31, m.M12, m.M22, m.M32, 0f, 0f, 1f)
            canvas.Concat(&matrix)

        member _.PopTransform() = canvas.Restore()
        member _.Save() = canvas.Save()
        member _.RestoreTo(state) = canvas.RestoreToCount(state)

        member _.DrawRectGradient(rect, gradient, stroke) =
            let colors = gradient.Stops |> Array.map (fun s -> toSkColor s.Color)
            let positions = gradient.Stops |> Array.map (fun s -> s.Offset)
            let startPt, endPt = resolveGradientPoints rect gradient

            use shader =
                SKShader.CreateLinearGradient(startPt, endPt, colors, positions, SKShaderTileMode.Clamp)

            let paint = PaintPool.rent ()
            paint.IsAntialias <- true
            paint.Shader <- shader
            canvas.DrawRect(toSkRect rect, paint)
            PaintPool.giveBack paint

            stroke
            |> Option.iter (fun s ->
                let strokePaint = PaintPool.rent ()
                strokePaint.IsAntialias <- true
                strokePaint.Style <- SKPaintStyle.Stroke
                strokePaint.StrokeWidth <- s.Width
                strokePaint.Color <- toSkColor s.Color
                canvas.DrawRect(toSkRect rect, strokePaint)
                PaintPool.giveBack strokePaint)

        member _.DrawRoundedRectGradient(rect, radius, gradient, stroke) =
            let colors = gradient.Stops |> Array.map (fun s -> toSkColor s.Color)
            let positions = gradient.Stops |> Array.map (fun s -> s.Offset)
            let startPt, endPt = resolveGradientPoints rect gradient

            use shader =
                SKShader.CreateLinearGradient(startPt, endPt, colors, positions, SKShaderTileMode.Clamp)

            let skRect = toSkRect rect
            let paint = PaintPool.rent ()
            paint.IsAntialias <- true
            paint.Shader <- shader
            canvas.DrawRoundRect(skRect, radius, radius, paint)
            PaintPool.giveBack paint

            stroke
            |> Option.iter (fun s ->
                let strokePaint = PaintPool.rent ()
                strokePaint.IsAntialias <- true
                strokePaint.Style <- SKPaintStyle.Stroke
                strokePaint.StrokeWidth <- s.Width
                strokePaint.Color <- toSkColor s.Color
                canvas.DrawRoundRect(skRect, radius, radius, strokePaint)
                PaintPool.giveBack strokePaint)

        member _.DrawRectShadow(rect, shadow, fill, stroke) =
            let shadowPaint = PaintPool.rent ()
            shadowPaint.IsAntialias <- true
            shadowPaint.Color <- toSkColor shadow.Color
            shadowPaint.MaskFilter <- SKMaskFilter.CreateBlur(SKBlurStyle.Normal, shadow.Blur / 2f)

            let shadowRect =
                SKRect(
                    rect.X + shadow.OffsetX - shadow.Spread,
                    rect.Y + shadow.OffsetY - shadow.Spread,
                    rect.Right + shadow.OffsetX + shadow.Spread,
                    rect.Bottom + shadow.OffsetY + shadow.Spread
                )

            canvas.DrawRect(shadowRect, shadowPaint)
            PaintPool.giveBack shadowPaint

            fill
            |> Option.iter (fun f ->
                let fillPaint = PaintPool.rent ()
                fillPaint.IsAntialias <- true
                fillPaint.Color <- toSkColor f.Color
                canvas.DrawRect(toSkRect rect, fillPaint)
                PaintPool.giveBack fillPaint)

            stroke
            |> Option.iter (fun s ->
                let strokePaint = PaintPool.rent ()
                strokePaint.IsAntialias <- true
                strokePaint.Style <- SKPaintStyle.Stroke
                strokePaint.StrokeWidth <- s.Width
                strokePaint.Color <- toSkColor s.Color
                canvas.DrawRect(toSkRect rect, strokePaint)
                PaintPool.giveBack strokePaint)

        member _.DrawRoundedRectShadow(rect, radius, shadow, fill, stroke) =
            let shadowPaint = PaintPool.rent ()
            shadowPaint.IsAntialias <- true
            shadowPaint.Color <- toSkColor shadow.Color
            shadowPaint.MaskFilter <- SKMaskFilter.CreateBlur(SKBlurStyle.Normal, shadow.Blur / 2f)

            let shadowRect =
                SKRect(
                    rect.X + shadow.OffsetX - shadow.Spread,
                    rect.Y + shadow.OffsetY - shadow.Spread,
                    rect.Right + shadow.OffsetX + shadow.Spread,
                    rect.Bottom + shadow.OffsetY + shadow.Spread
                )

            canvas.DrawRoundRect(shadowRect, radius, radius, shadowPaint)
            PaintPool.giveBack shadowPaint
            let skRect = toSkRect rect

            fill
            |> Option.iter (fun f ->
                let fillPaint = PaintPool.rent ()
                fillPaint.IsAntialias <- true
                fillPaint.Color <- toSkColor f.Color
                canvas.DrawRoundRect(skRect, radius, radius, fillPaint)
                PaintPool.giveBack fillPaint)

            stroke
            |> Option.iter (fun s ->
                let strokePaint = PaintPool.rent ()
                strokePaint.IsAntialias <- true
                strokePaint.Style <- SKPaintStyle.Stroke
                strokePaint.StrokeWidth <- s.Width
                strokePaint.Color <- toSkColor s.Color
                canvas.DrawRoundRect(skRect, radius, radius, strokePaint)
                PaintPool.giveBack strokePaint)
