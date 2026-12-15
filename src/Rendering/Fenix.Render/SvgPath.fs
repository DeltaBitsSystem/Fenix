namespace Fenix.Render

open System
open System.Globalization
open Fenix.Core

/// Parses SVG path data (the `d` attribute) into a Path. Supports every
/// command (M L H V C S Q T A Z, absolute and relative). Arcs become cubic
/// segments, so rotated and elliptical arcs are exact up to the curve
/// tolerance.
module SvgPath =
    type private Reader(text: string) =
        let mutable index = 0

        member _.SkipSeparators() =
            while index < text.Length && (Char.IsWhiteSpace text.[index] || text.[index] = ',') do
                index <- index + 1

        member this.AtEnd =
            this.SkipSeparators()
            index >= text.Length

        member this.PeekCommand =
            this.SkipSeparators()

            if
                index < text.Length
                && Char.IsLetter text.[index]
                && text.[index] <> 'e'
                && text.[index] <> 'E'
            then
                Some text.[index]
            else
                None

        member this.NextCommand() =
            let command = this.PeekCommand.Value
            index <- index + 1
            command

        member this.HasNumber =
            this.SkipSeparators()

            index < text.Length
            && (Char.IsDigit text.[index]
                || text.[index] = '-'
                || text.[index] = '+'
                || text.[index] = '.')

        member this.Number() =
            this.SkipSeparators()
            let start = index

            if index < text.Length && (text.[index] = '-' || text.[index] = '+') then
                index <- index + 1

            let mutable seenDot = false
            let mutable seenExponent = false
            let mutable stop = false

            while not stop && index < text.Length do
                let c = text.[index]

                if Char.IsDigit c then
                    index <- index + 1
                elif c = '.' && not seenDot && not seenExponent then
                    seenDot <- true
                    index <- index + 1
                elif (c = 'e' || c = 'E') && not seenExponent then
                    seenExponent <- true
                    index <- index + 1

                    if index < text.Length && (text.[index] = '-' || text.[index] = '+') then
                        index <- index + 1
                else
                    stop <- true

            match
                Single.TryParse(text.AsSpan(start, index - start), NumberStyles.Float, CultureInfo.InvariantCulture)
            with
            | true, value -> value
            | _ -> raise (FormatException(sprintf "Invalid number at %d in SVG path." start))

        member this.Flag() =
            this.SkipSeparators()

            if index < text.Length && (text.[index] = '0' || text.[index] = '1') then
                index <- index + 1
                text.[index - 1] = '1'
            else
                raise (FormatException(sprintf "Invalid arc flag at %d in SVG path." index))

    let private point x y : Point = { X = x; Y = y }

    let private arcToCubics
        (start: Point)
        (rx: float32)
        (ry: float32)
        (rotationDegrees: float32)
        (largeArc: bool)
        (sweep: bool)
        (finish: Point)
        : PathCommand list =
        if start = finish then
            []
        elif rx = 0f || ry = 0f then
            [ PathCommand.LineTo finish ]
        else
            let phi = float rotationDegrees * Math.PI / 180.0
            let cosPhi, sinPhi = Math.Cos phi, Math.Sin phi
            let x1, y1, x2, y2 = float start.X, float start.Y, float finish.X, float finish.Y
            let dx, dy = (x1 - x2) / 2.0, (y1 - y2) / 2.0
            let x1p = cosPhi * dx + sinPhi * dy
            let y1p = -sinPhi * dx + cosPhi * dy
            let mutable rx = abs (float rx)
            let mutable ry = abs (float ry)
            let lambda = (x1p * x1p) / (rx * rx) + (y1p * y1p) / (ry * ry)

            if lambda > 1.0 then
                rx <- rx * sqrt lambda
                ry <- ry * sqrt lambda

            let numerator = rx * rx * ry * ry - rx * rx * y1p * y1p - ry * ry * x1p * x1p
            let denominator = rx * rx * y1p * y1p + ry * ry * x1p * x1p
            let factor = sqrt (max 0.0 (numerator / denominator))
            let factor = if largeArc = sweep then -factor else factor
            let cxp = factor * rx * y1p / ry
            let cyp = -factor * ry * x1p / rx
            let cx = cosPhi * cxp - sinPhi * cyp + (x1 + x2) / 2.0
            let cy = sinPhi * cxp + cosPhi * cyp + (y1 + y2) / 2.0

            let angle (ux: float) (uy: float) (vx: float) (vy: float) =
                let sign = if ux * vy - uy * vx < 0.0 then -1.0 else 1.0

                let dot =
                    (ux * vx + uy * vy) / (sqrt (ux * ux + uy * uy) * sqrt (vx * vx + vy * vy))

                sign * Math.Acos(Math.Clamp(dot, -1.0, 1.0))

            let theta1 = angle 1.0 0.0 ((x1p - cxp) / rx) ((y1p - cyp) / ry)

            let mutable delta =
                angle ((x1p - cxp) / rx) ((y1p - cyp) / ry) ((-x1p - cxp) / rx) ((-y1p - cyp) / ry)

            if not sweep && delta > 0.0 then
                delta <- delta - 2.0 * Math.PI
            elif sweep && delta < 0.0 then
                delta <- delta + 2.0 * Math.PI

            let segments = int (Math.Ceiling(abs delta / (Math.PI / 2.0))) |> max 1
            let step = delta / float segments
            let k = 4.0 / 3.0 * Math.Tan(step / 4.0)

            let onEllipse (theta: float) =
                let x = rx * Math.Cos theta
                let y = ry * Math.Sin theta
                cosPhi * x - sinPhi * y + cx, sinPhi * x + cosPhi * y + cy

            let derivative (theta: float) =
                let x = -rx * Math.Sin theta
                let y = ry * Math.Cos theta
                cosPhi * x - sinPhi * y, sinPhi * x + cosPhi * y

            [ for segment in 0 .. segments - 1 do
                  let a = theta1 + float segment * step
                  let b = a + step
                  let ax, ay = onEllipse a
                  let bx, by = onEllipse b
                  let dax, day = derivative a
                  let dbx, dby = derivative b

                  let finishPoint =
                      if segment = segments - 1 then
                          finish
                      else
                          point (float32 bx) (float32 by)

                  PathCommand.CubicTo(
                      point (float32 (ax + k * dax)) (float32 (ay + k * day)),
                      point (float32 (bx - k * dbx)) (float32 (by - k * dby)),
                      finishPoint
                  ) ]

    let parseWith (fillRule: FillRule) (data: string) : Result<Path, string> =
        try
            let reader = Reader(data)
            let commands = ResizeArray<PathCommand>()
            let mutable current = point 0f 0f
            let mutable subpathStart = point 0f 0f
            let mutable lastControl: Point option = None
            let mutable lastCommand = ' '
            let mutable command = ' '

            while not reader.AtEnd do
                match reader.PeekCommand with
                | Some _ -> command <- reader.NextCommand()
                | None when command = ' ' -> raise (FormatException "SVG path must start with a command.")
                | None -> ()

                let relative = Char.IsLower command
                let upper = Char.ToUpperInvariant command
                let ox, oy = if relative then current.X, current.Y else 0f, 0f

                let reflect () =
                    match lastControl with
                    | Some control when "CSQT".Contains(Char.ToUpperInvariant lastCommand) ->
                        point (2f * current.X - control.X) (2f * current.Y - control.Y)
                    | _ -> current

                match upper with
                | 'Z' ->
                    commands.Add PathCommand.Close
                    current <- subpathStart
                    lastControl <- None
                | 'M' ->
                    let p = point (reader.Number() + ox) (reader.Number() + oy)
                    commands.Add(PathCommand.MoveTo p)
                    current <- p
                    subpathStart <- p
                    lastControl <- None
                    command <- if relative then 'l' else 'L'
                | 'L' ->
                    let p = point (reader.Number() + ox) (reader.Number() + oy)
                    commands.Add(PathCommand.LineTo p)
                    current <- p
                    lastControl <- None
                | 'H' ->
                    let p = point (reader.Number() + ox) current.Y
                    commands.Add(PathCommand.LineTo p)
                    current <- p
                    lastControl <- None
                | 'V' ->
                    let p = point current.X (reader.Number() + oy)
                    commands.Add(PathCommand.LineTo p)
                    current <- p
                    lastControl <- None
                | 'C' ->
                    let c1 = point (reader.Number() + ox) (reader.Number() + oy)
                    let c2 = point (reader.Number() + ox) (reader.Number() + oy)
                    let p = point (reader.Number() + ox) (reader.Number() + oy)
                    commands.Add(PathCommand.CubicTo(c1, c2, p))
                    lastControl <- Some c2
                    current <- p
                | 'S' ->
                    let c1 = reflect ()
                    let c2 = point (reader.Number() + ox) (reader.Number() + oy)
                    let p = point (reader.Number() + ox) (reader.Number() + oy)
                    commands.Add(PathCommand.CubicTo(c1, c2, p))
                    lastControl <- Some c2
                    current <- p
                | 'Q' ->
                    let c = point (reader.Number() + ox) (reader.Number() + oy)
                    let p = point (reader.Number() + ox) (reader.Number() + oy)
                    commands.Add(PathCommand.QuadraticTo(c, p))
                    lastControl <- Some c
                    current <- p
                | 'T' ->
                    let c = reflect ()
                    let p = point (reader.Number() + ox) (reader.Number() + oy)
                    commands.Add(PathCommand.QuadraticTo(c, p))
                    lastControl <- Some c
                    current <- p
                | 'A' ->
                    let rx = reader.Number()
                    let ry = reader.Number()
                    let rotation = reader.Number()
                    let largeArc = reader.Flag()
                    let sweep = reader.Flag()
                    let p = point (reader.Number() + ox) (reader.Number() + oy)
                    commands.AddRange(arcToCubics current rx ry rotation largeArc sweep p)
                    current <- p
                    lastControl <- None
                | other -> raise (FormatException(sprintf "Unsupported SVG path command '%c'." other))

                lastCommand <- command

                if upper = 'Z' then
                    command <- ' '

                    if not reader.AtEnd && reader.PeekCommand.IsNone then
                        raise (FormatException "Numbers after Z need a command.")

            Ok(Path.Create(fillRule, List.ofSeq commands))
        with :? FormatException as error ->
            Error error.Message

    let parse (data: string) = parseWith NonZero data

    /// Maps a path from a `viewBox` square into `target`, keeping aspect ratio
    /// and centering it.
    let fit (viewBox: Rect) (target: Rect) (path: Path) : Path =
        let scale = min (target.Width / viewBox.Width) (target.Height / viewBox.Height)
        let offsetX = target.X + (target.Width - viewBox.Width * scale) / 2f
        let offsetY = target.Y + (target.Height - viewBox.Height * scale) / 2f

        let map (p: Point) =
            point ((p.X - viewBox.X) * scale + offsetX) ((p.Y - viewBox.Y) * scale + offsetY)

        { path with
            Commands =
                path.Commands
                |> List.map (fun command ->
                    match command with
                    | PathCommand.MoveTo p -> PathCommand.MoveTo(map p)
                    | PathCommand.LineTo p -> PathCommand.LineTo(map p)
                    | PathCommand.QuadraticTo(c, p) -> PathCommand.QuadraticTo(map c, map p)
                    | PathCommand.CubicTo(c1, c2, p) -> PathCommand.CubicTo(map c1, map c2, map p)
                    | PathCommand.ArcTo(center, rx, ry, startAngle, sweepAngle) ->
                        PathCommand.ArcTo(map center, rx * scale, ry * scale, startAngle, sweepAngle)
                    | PathCommand.Close -> PathCommand.Close) }
