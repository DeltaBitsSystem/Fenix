namespace Fenix.Render

open System.Numerics
open Fenix.Core

/// Linear gradients over tessellated paths, shaded on the CPU.
///
/// Path vertices carry their own colour and the GPU interpolates it linearly across each
/// triangle. A gradient is linear between two neighbouring stops, so splitting every triangle at
/// each stop line makes that interpolation exact, hard stops included: a kit's stripes, hoops,
/// halves and sashes are one path with repeated stop offsets, with no clip mask.
module PathGradient =
    /// Start and end of the gradient line for a box, by the same rule as rectangle gradients, so a
    /// path and a rectangle with the same bounds shade alike.
    let axis (bounds: Rect) (direction: GradientDirection) =
        let midX = bounds.X + bounds.Width / 2f
        let midY = bounds.Y + bounds.Height / 2f

        match direction with
        | GradientDirection.ToTop -> Vector2(midX, bounds.Bottom), Vector2(midX, bounds.Y)
        | GradientDirection.ToBottom -> Vector2(midX, bounds.Y), Vector2(midX, bounds.Bottom)
        | GradientDirection.ToLeft -> Vector2(bounds.Right, midY), Vector2(bounds.X, midY)
        | GradientDirection.ToRight -> Vector2(bounds.X, midY), Vector2(bounds.Right, midY)
        | GradientDirection.ToTopLeft -> Vector2(bounds.Right, bounds.Bottom), Vector2(bounds.X, bounds.Y)
        | GradientDirection.ToTopRight -> Vector2(bounds.X, bounds.Bottom), Vector2(bounds.Right, bounds.Y)
        | GradientDirection.ToBottomLeft -> Vector2(bounds.Right, bounds.Y), Vector2(bounds.X, bounds.Bottom)
        | GradientDirection.ToBottomRight -> Vector2(bounds.X, bounds.Y), Vector2(bounds.Right, bounds.Bottom)
        | GradientDirection.Angle degrees ->
            let radians = degrees * System.Math.PI / 180.0
            let dx = float32 (cos radians)
            let dy = float32 (sin radians)
            let reach = abs dx * bounds.Width / 2f + abs dy * bounds.Height / 2f
            Vector2(midX - dx * reach, midY - dy * reach), Vector2(midX + dx * reach, midY + dy * reach)

    let private toVector (color: Color) =
        Vector4(float32 color.R / 255f, float32 color.G / 255f, float32 color.B / 255f, float32 color.A / 255f)

    /// One stretch of the gradient line with a colour that is linear in `t` inside it.
    type private Band =
        { Low: float32
          High: float32
          LowColor: Vector4
          HighColor: Vector4 }

    let private bands (gradient: LinearGradient) =
        let stops = gradient.Stops |> Array.sortBy _.Offset

        if stops.Length = 0 then
            [||]
        else
            let first = stops[0]
            let last = stops[stops.Length - 1]

            [| yield
                   { Low = -infinityf
                     High = first.Offset
                     LowColor = toVector first.Color
                     HighColor = toVector first.Color }
               for index in 0 .. stops.Length - 2 do
                   let left = stops[index]
                   let right = stops[index + 1]

                   // Two stops at one offset are a hard edge: no band between them.
                   if right.Offset - left.Offset > 1e-6f then
                       yield
                           { Low = left.Offset
                             High = right.Offset
                             LowColor = toVector left.Color
                             HighColor = toVector right.Color }
               yield
                   { Low = last.Offset
                     High = infinityf
                     LowColor = toVector last.Color
                     HighColor = toVector last.Color } |]

    let private colorIn (band: Band) (t: float32) =
        if
            not (System.Single.IsFinite band.Low)
            || not (System.Single.IsFinite band.High)
            || band.High - band.Low <= 1e-6f
        then
            band.LowColor
        else
            Vector4.Lerp(band.LowColor, band.HighColor, (t - band.Low) / (band.High - band.Low))

    /// Keeps the part of a convex polygon where `t` is on the kept side of `limit`.
    let private clip (polygon: ResizeArray<Vector2 * float32>) (limit: float32) (keepAbove: bool) =
        let inside (_, t) =
            if keepAbove then t >= limit else t <= limit

        let result = ResizeArray<Vector2 * float32>()

        if System.Single.IsFinite limit then
            for index in 0 .. polygon.Count - 1 do
                let current = polygon[index]
                let previous = polygon[(index + polygon.Count - 1) % polygon.Count]

                let crossing ((p0: Vector2, t0: float32), (p1: Vector2, t1: float32)) =
                    let share = (limit - t0) / (t1 - t0)
                    Vector2.Lerp(p0, p1, share), limit

                match inside previous, inside current with
                | true, true -> result.Add current
                | true, false -> result.Add(crossing (previous, current))
                | false, true ->
                    result.Add(crossing (previous, current))
                    result.Add current
                | false, false -> ()

            result
        else
            polygon

    /// Triangle vertices (position and colour) that fill `mesh` with `gradient` laid over `bounds`.
    let shade (mesh: PathMesh) (bounds: Rect) (gradient: LinearGradient) : struct (Vector2 * Vector4)[] =
        let start, finish = axis bounds gradient.Direction
        let direction = finish - start
        let lengthSquared = Vector2.Dot(direction, direction)
        let bands = bands gradient

        let parameter (point: Vector2) =
            if lengthSquared <= 1e-8f then
                0f
            else
                Vector2.Dot(point - start, direction) / lengthSquared

        let output = ResizeArray<struct (Vector2 * Vector4)>(mesh.Indices.Length)

        if bands.Length > 0 then
            for triangle in 0 .. mesh.Indices.Length / 3 - 1 do
                let corner index =
                    let vertex = mesh.Vertices[mesh.Indices[triangle * 3 + index]]
                    let point = Vector2(vertex.Px, vertex.Py)
                    point, parameter point

                let corners = [| corner 0; corner 1; corner 2 |]
                let lowest = corners |> Array.map snd |> Array.min
                let highest = corners |> Array.map snd |> Array.max

                for band in bands do
                    if highest >= band.Low && lowest <= band.High then
                        let piece = clip (ResizeArray corners) band.Low true
                        let piece = clip piece band.High false

                        if piece.Count >= 3 then
                            let colored (point: Vector2, t: float32) = struct (point, colorIn band t)

                            for fan in 1 .. piece.Count - 2 do
                                output.Add(colored piece[0])
                                output.Add(colored piece[fan])
                                output.Add(colored piece[fan + 1])

        output.ToArray()

    /// The colour the gradient has at its middle, for canvases that cannot shade a path.
    let middleColor (gradient: LinearGradient) =
        let bands = bands gradient

        match bands |> Array.tryFind (fun band -> band.Low <= 0.5f && 0.5f <= band.High) with
        | Some band ->
            let value = colorIn band 0.5f

            Color.rgba
                (byte (value.X * 255f + 0.5f))
                (byte (value.Y * 255f + 0.5f))
                (byte (value.Z * 255f + 0.5f))
                (byte (value.W * 255f + 0.5f))
        | None -> Color.rgba 0uy 0uy 0uy 0uy
