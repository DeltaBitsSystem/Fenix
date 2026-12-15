namespace Fenix.Render

open System
open Fenix.Core

/// Winding rule used when a filled path is converted to triangles.
type FillRule =
    | NonZero
    | EvenOdd

/// One immutable path command. Coordinates and radii are in logical units.
/// Qualified access keeps `Close` and `MoveTo` from shadowing application union cases.
[<RequireQualifiedAccess>]
type PathCommand =
    | MoveTo of Point
    | LineTo of Point
    | QuadraticTo of control: Point * finish: Point
    | CubicTo of control1: Point * control2: Point * finish: Point
    | ArcTo of center: Point * radiusX: float32 * radiusY: float32 * startAngle: float32 * sweepAngle: float32
    | Close

/// Immutable vector geometry shared by the CPU tessellator and ICanvas.
type Path =
    { Commands: PathCommand list
      FillRule: FillRule }

    member this.IsEmpty = this.Commands.IsEmpty

    member this.Bounds =
        let mutable minX = Single.PositiveInfinity
        let mutable minY = Single.PositiveInfinity
        let mutable maxX = Single.NegativeInfinity
        let mutable maxY = Single.NegativeInfinity

        let includePoint (point: Point) =
            minX <- min minX point.X
            minY <- min minY point.Y
            maxX <- max maxX point.X
            maxY <- max maxY point.Y

        let includeQuadratic (start: Point) (control: Point) (finish: Point) =
            for step in 0..16 do
                let t = float32 step / 16f
                let mt = 1f - t

                includePoint
                    { X = mt * mt * start.X + 2f * mt * t * control.X + t * t * finish.X
                      Y = mt * mt * start.Y + 2f * mt * t * control.Y + t * t * finish.Y }

        let includeCubic (start: Point) (control1: Point) (control2: Point) (finish: Point) =
            for step in 0..16 do
                let t = float32 step / 16f
                let mt = 1f - t
                let mt2 = mt * mt
                let t2 = t * t

                includePoint
                    { X =
                        mt2 * mt * start.X
                        + 3f * mt2 * t * control1.X
                        + 3f * mt * t2 * control2.X
                        + t2 * t * finish.X
                      Y =
                        mt2 * mt * start.Y
                        + 3f * mt2 * t * control1.Y
                        + 3f * mt * t2 * control2.Y
                        + t2 * t * finish.Y }

        let includeArc
            (center: Point)
            (radiusX: float32)
            (radiusY: float32)
            (startAngle: float32)
            (sweepAngle: float32)
            =
            let steps = max 4 (int (MathF.Ceiling(MathF.Abs sweepAngle / (MathF.PI / 16f))))

            for step in 0..steps do
                let angle = startAngle + sweepAngle * float32 step / float32 steps

                includePoint
                    { X = center.X + cos angle * radiusX
                      Y = center.Y + sin angle * radiusY }

        let mutable current = { X = 0f; Y = 0f }
        let mutable contourStart = { X = 0f; Y = 0f }

        for command in this.Commands do
            match command with
            | PathCommand.MoveTo point ->
                current <- point
                contourStart <- point
                includePoint point
            | PathCommand.LineTo point ->
                includePoint current
                includePoint point
                current <- point
            | PathCommand.QuadraticTo(control, finish) ->
                includeQuadratic current control finish
                current <- finish
            | PathCommand.CubicTo(control1, control2, finish) ->
                includeCubic current control1 control2 finish
                current <- finish
            | PathCommand.ArcTo(center, radiusX, radiusY, startAngle, sweepAngle) ->
                includeArc center radiusX radiusY startAngle sweepAngle

                current <-
                    { X = center.X + cos (startAngle + sweepAngle) * radiusX
                      Y = center.Y + sin (startAngle + sweepAngle) * radiusY }
            | PathCommand.Close ->
                includePoint current
                includePoint contourStart
                current <- contourStart

        if Single.IsInfinity minX then
            { X = 0f
              Y = 0f
              Width = 0f
              Height = 0f }
        else
            { X = minX
              Y = minY
              Width = maxX - minX
              Height = maxY - minY }

    static member Empty = { Commands = []; FillRule = NonZero }

    static member Create(fillRule: FillRule, commands: PathCommand list) =
        { Commands = commands
          FillRule = fillRule }

    static member Rectangle(rect: Rect) =
        { Commands =
            [ PathCommand.MoveTo { X = rect.X; Y = rect.Y }
              PathCommand.LineTo { X = rect.Right; Y = rect.Y }
              PathCommand.LineTo { X = rect.Right; Y = rect.Bottom }
              PathCommand.LineTo { X = rect.X; Y = rect.Bottom }
              PathCommand.Close ]
          FillRule = NonZero }

    static member Circle(center: Point, radius: float32) =
        { Commands =
            [ PathCommand.MoveTo { X = center.X + radius; Y = center.Y }
              PathCommand.ArcTo(center, radius, radius, 0f, MathF.PI * 2f)
              PathCommand.Close ]
          FillRule = NonZero }

/// Mutable, append-only construction helper for Path values.
type PathBuilder(?fillRule: FillRule) =
    let commands = ResizeArray<PathCommand>()

    member _.FillRule = defaultArg fillRule NonZero

    member _.MoveTo(point: Point) = commands.Add(PathCommand.MoveTo point)

    member _.MoveTo(x: float32, y: float32) =
        commands.Add(PathCommand.MoveTo { X = x; Y = y })

    member _.LineTo(point: Point) = commands.Add(PathCommand.LineTo point)

    member _.LineTo(x: float32, y: float32) =
        commands.Add(PathCommand.LineTo { X = x; Y = y })

    member _.QuadraticTo(control: Point, finish: Point) =
        commands.Add(PathCommand.QuadraticTo(control, finish))

    member _.QuadraticTo(cx: float32, cy: float32, x: float32, y: float32) =
        commands.Add(PathCommand.QuadraticTo({ X = cx; Y = cy }, { X = x; Y = y }))

    member _.CubicTo(control1: Point, control2: Point, finish: Point) =
        commands.Add(PathCommand.CubicTo(control1, control2, finish))

    member _.CubicTo(c1x: float32, c1y: float32, c2x: float32, c2y: float32, x: float32, y: float32) =
        commands.Add(PathCommand.CubicTo({ X = c1x; Y = c1y }, { X = c2x; Y = c2y }, { X = x; Y = y }))

    member _.ArcTo(center: Point, radiusX: float32, radiusY: float32, startAngle: float32, sweepAngle: float32) =
        commands.Add(PathCommand.ArcTo(center, radiusX, radiusY, startAngle, sweepAngle))

    member _.Close() = commands.Add PathCommand.Close

    member _.Build() =
        { Commands = List.ofSeq commands
          FillRule = defaultArg fillRule NonZero }
