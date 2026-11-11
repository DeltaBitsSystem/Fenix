namespace Fenix.Render

open System
open System.Collections.Generic
open Fenix.Core

[<Struct>]
type PathVertex = { Px: float32; Py: float32 }

type PathMesh =
    { Vertices: PathVertex[]
      Indices: int[]
      TriangleCount: int }

    static member Empty =
        { Vertices = Array.empty
          Indices = Array.empty
          TriangleCount = 0 }

    member this.IsEmpty = this.Indices.Length = 0

type TessellationCacheStats =
    { Entries: int
      Bytes: int64
      Hits: int64
      Misses: int64
      Evictions: int64 }

type private Contour = { Points: Point list; Closed: bool }

module PathTessellator =
    let private closeEnough (a: Point) (b: Point) =
        abs (a.X - b.X) <= 1e-5f && abs (a.Y - b.Y) <= 1e-5f

    let private pointOnSegment (point: Point) (start: Point) (finish: Point) =
        let cross =
            (point.X - start.X) * (finish.Y - start.Y)
            - (point.Y - start.Y) * (finish.X - start.X)

        if abs cross > 1e-4f then
            false
        else
            point.X >= min start.X finish.X - 1e-4f
            && point.X <= max start.X finish.X + 1e-4f
            && point.Y >= min start.Y finish.Y - 1e-4f
            && point.Y <= max start.Y finish.Y + 1e-4f

    let private signedArea (points: Point[]) =
        let mutable area = 0f

        for index in 0 .. points.Length - 1 do
            let current = points[index]
            let next = points[(index + 1) % points.Length]
            area <- area + current.X * next.Y - next.X * current.Y

        area * 0.5f

    let private pointInTriangle (point: Point) (a: Point) (b: Point) (c: Point) =
        let d1 = (point.X - b.X) * (a.Y - b.Y) - (a.X - b.X) * (point.Y - b.Y)
        let d2 = (point.X - c.X) * (b.Y - c.Y) - (b.X - c.X) * (point.Y - c.Y)
        let d3 = (point.X - a.X) * (c.Y - a.Y) - (c.X - a.X) * (point.Y - a.Y)
        let hasNegative = d1 < -1e-5f || d2 < -1e-5f || d3 < -1e-5f
        let hasPositive = d1 > 1e-5f || d2 > 1e-5f || d3 > 1e-5f
        not (hasNegative && hasPositive)

    let private flattenPath (path: Path) (tolerance: float32) : Contour list =
        let tolerance = max 0.01f tolerance
        let contours = ResizeArray<Contour>()
        let point (x: float32) (y: float32) : Point = { X = x; Y = y }
        let mutable points = ResizeArray<Point>()
        let mutable current = point 0f 0f
        let mutable contourStart = point 0f 0f
        let mutable hasPoint = false

        let finishContour closed =
            if points.Count > 0 then
                let values = List.ofSeq points

                if values.Length >= 2 then
                    contours.Add { Points = values; Closed = closed }

                points <- ResizeArray<Point>()
                hasPoint <- false

        let append (point: Point) =
            if points.Count = 0 || not (closeEnough points[points.Count - 1] point) then
                points.Add point

        let flattenQuadratic (start: Point) (control: Point) (finish: Point) =
            let rec subdivide (depth: int) (p0: Point) (p1: Point) (p2: Point) =
                if depth >= 12 then
                    append p2
                else
                    let dx = p2.X - p0.X
                    let dy = p2.Y - p0.Y
                    let length = sqrt (dx * dx + dy * dy)

                    let distance =
                        if length <= 1e-5f then
                            sqrt ((p1.X - p0.X) ** 2f + (p1.Y - p0.Y) ** 2f)
                        else
                            abs (dx * (p0.Y - p1.Y) - (p0.X - p1.X) * dy) / length

                    if distance <= tolerance then
                        append p2
                    else
                        let p01: Point =
                            { X = (p0.X + p1.X) * 0.5f
                              Y = (p0.Y + p1.Y) * 0.5f }

                        let p12: Point =
                            { X = (p1.X + p2.X) * 0.5f
                              Y = (p1.Y + p2.Y) * 0.5f }

                        let mid: Point =
                            { X = (p01.X + p12.X) * 0.5f
                              Y = (p01.Y + p12.Y) * 0.5f }

                        subdivide (depth + 1) p0 p01 mid
                        subdivide (depth + 1) mid p12 p2

            subdivide 0 start control finish

        let flattenCubic (start: Point) (control1: Point) (control2: Point) (finish: Point) =
            let rec subdivide (depth: int) (p0: Point) (p1: Point) (p2: Point) (p3: Point) =
                if depth >= 12 then
                    append p3
                else
                    let dx = p3.X - p0.X
                    let dy = p3.Y - p0.Y
                    let length = sqrt (dx * dx + dy * dy)

                    let distance (point: Point) =
                        if length <= 1e-5f then
                            sqrt ((point.X - p0.X) ** 2f + (point.Y - p0.Y) ** 2f)
                        else
                            abs (dx * (p0.Y - point.Y) - (p0.X - point.X) * dy) / length

                    if max (distance p1) (distance p2) <= tolerance then
                        append p3
                    else
                        let p01: Point =
                            { X = (p0.X + p1.X) * 0.5f
                              Y = (p0.Y + p1.Y) * 0.5f }

                        let p12: Point =
                            { X = (p1.X + p2.X) * 0.5f
                              Y = (p1.Y + p2.Y) * 0.5f }

                        let p23: Point =
                            { X = (p2.X + p3.X) * 0.5f
                              Y = (p2.Y + p3.Y) * 0.5f }

                        let p012: Point =
                            { X = (p01.X + p12.X) * 0.5f
                              Y = (p01.Y + p12.Y) * 0.5f }

                        let p123: Point =
                            { X = (p12.X + p23.X) * 0.5f
                              Y = (p12.Y + p23.Y) * 0.5f }

                        let mid: Point =
                            { X = (p012.X + p123.X) * 0.5f
                              Y = (p012.Y + p123.Y) * 0.5f }

                        subdivide (depth + 1) p0 p01 p012 mid
                        subdivide (depth + 1) mid p123 p23 p3

            subdivide 0 start control1 control2 finish

        let flattenArc
            (center: Point)
            (radiusX: float32)
            (radiusY: float32)
            (startAngle: float32)
            (sweepAngle: float32)
            =
            let radius = max (abs radiusX) (abs radiusY)

            let step =
                if radius <= tolerance then
                    MathF.PI / 4f
                else
                    2f * MathF.Acos(max -1f (min 1f (1f - tolerance / radius)))

            let step = max (MathF.PI / 64f) (min (MathF.PI / 4f) step)
            let steps = max 2 (min 512 (int (MathF.Ceiling(MathF.Abs sweepAngle / step))))

            for index in 1..steps do
                let angle = startAngle + sweepAngle * float32 index / float32 steps

                append (point (center.X + cos angle * radiusX) (center.Y + sin angle * radiusY))

        for command in path.Commands do
            match command with
            | MoveTo point ->
                finishContour false
                current <- point
                contourStart <- point
                append point
                hasPoint <- true
            | LineTo point ->
                if not hasPoint then
                    append current
                    hasPoint <- true

                append point
                current <- point
            | QuadraticTo(control, finish) ->
                if not hasPoint then
                    append current
                    hasPoint <- true

                flattenQuadratic current control finish
                current <- finish
            | CubicTo(control1, control2, finish) ->
                if not hasPoint then
                    append current
                    hasPoint <- true

                flattenCubic current control1 control2 finish
                current <- finish
            | ArcTo(center, radiusX, radiusY, startAngle, sweepAngle) ->
                let startPoint =
                    point (center.X + cos startAngle * radiusX) (center.Y + sin startAngle * radiusY)

                if not hasPoint then
                    append startPoint
                    hasPoint <- true

                current <- startPoint
                flattenArc center radiusX radiusY startAngle sweepAngle

                current <-
                    point
                        (center.X + cos (startAngle + sweepAngle) * radiusX)
                        (center.Y + sin (startAngle + sweepAngle) * radiusY)
            | Close ->
                if hasPoint then
                    append contourStart
                    finishContour true
                    current <- contourStart

        finishContour false
        List.ofSeq contours

    let flatten (path: Path) (tolerance: float32) : Point list list =
        flattenPath path tolerance |> List.map (fun contour -> contour.Points)

    let private triangulateFill (contours: Contour list) : PathMesh =
        let vertices = ResizeArray<PathVertex>()
        let indices = ResizeArray<int>()

        for contour in contours do
            let mutable points = contour.Points |> Array.ofList

            if points.Length > 2 && closeEnough points[0] points[points.Length - 1] then
                points <- Array.sub points 0 (points.Length - 1)

            if points.Length >= 3 then
                if signedArea points < 0f then
                    Array.Reverse points

                let remaining = ResizeArray<int>(Seq.init points.Length id)
                let baseIndex = vertices.Count

                for point in points do
                    vertices.Add { Px = point.X; Py = point.Y }

                let mutable guard = 0

                while remaining.Count > 3 && guard < points.Length * points.Length + 16 do
                    guard <- guard + 1
                    let mutable found = false
                    let mutable index = 0

                    while not found && index < remaining.Count do
                        let previous = remaining[(index + remaining.Count - 1) % remaining.Count]
                        let current = remaining[index]
                        let next = remaining[(index + 1) % remaining.Count]
                        let a = points[previous]
                        let b = points[current]
                        let c = points[next]
                        let cross = (b.X - a.X) * (c.Y - b.Y) - (b.Y - a.Y) * (c.X - b.X)

                        if cross > 1e-5f then
                            let mutable contains = false
                            let mutable other = 0

                            while not contains && other < remaining.Count do
                                let candidate = remaining[other]

                                if candidate <> previous && candidate <> current && candidate <> next then
                                    let point = points[candidate]

                                    if not (closeEnough point a || closeEnough point b || closeEnough point c) then
                                        contains <- pointInTriangle point a b c

                                other <- other + 1

                            if not contains then
                                indices.Add(baseIndex + previous)
                                indices.Add(baseIndex + current)
                                indices.Add(baseIndex + next)
                                remaining.RemoveAt index
                                found <- true
                        else
                            index <- index + 1

                    if not found then
                        remaining.Clear()

                if remaining.Count = 3 then
                    indices.Add(baseIndex + remaining[0])
                    indices.Add(baseIndex + remaining[1])
                    indices.Add(baseIndex + remaining[2])

        { Vertices = vertices.ToArray()
          Indices = indices.ToArray()
          TriangleCount = indices.Count / 3 }

    let fill (path: Path) (tolerance: float32) : PathMesh =
        flattenPath path tolerance |> triangulateFill

    let private addTriangle
        (vertices: ResizeArray<PathVertex>)
        (indices: ResizeArray<int>)
        (a: Point)
        (b: Point)
        (c: Point)
        =
        let index = vertices.Count

        vertices.Add { Px = a.X; Py = a.Y }
        vertices.Add { Px = b.X; Py = b.Y }
        vertices.Add { Px = c.X; Py = c.Y }
        indices.Add index
        indices.Add(index + 1)
        indices.Add(index + 2)

    let private addCircle
        (vertices: ResizeArray<PathVertex>)
        (indices: ResizeArray<int>)
        (center: Point)
        (radius: float32)
        =
        let segments = 12
        let centerIndex = vertices.Count
        vertices.Add { Px = center.X; Py = center.Y }

        for index in 0..segments do
            let angle = MathF.PI * 2f * float32 index / float32 segments

            vertices.Add
                { Px = center.X + cos angle * radius
                  Py = center.Y + sin angle * radius }

        for index in 0 .. segments - 1 do
            indices.Add centerIndex
            indices.Add(centerIndex + index + 1)
            indices.Add(centerIndex + index + 2)

    let stroke (path: Path) (width: float32) (tolerance: float32) : PathMesh =
        let contours = flattenPath path tolerance
        let vertices = ResizeArray<PathVertex>()
        let indices = ResizeArray<int>()
        let half = max 0f width * 0.5f

        if half > 0f then
            for contour in contours do
                let points = contour.Points |> Array.ofList

                for index in 0 .. points.Length - 2 do
                    let start = points[index]
                    let finish = points[index + 1]
                    let dx = finish.X - start.X
                    let dy = finish.Y - start.Y
                    let length = sqrt (dx * dx + dy * dy)

                    if length > 1e-5f then
                        let nx = -dy / length * half
                        let ny = dx / length * half

                        addTriangle
                            vertices
                            indices
                            { X = start.X + nx; Y = start.Y + ny }
                            { X = finish.X + nx; Y = finish.Y + ny }
                            { X = finish.X - nx; Y = finish.Y - ny }

                        addTriangle
                            vertices
                            indices
                            { X = start.X + nx; Y = start.Y + ny }
                            { X = finish.X - nx; Y = finish.Y - ny }
                            { X = start.X - nx; Y = start.Y - ny }

                for point in points do
                    addCircle vertices indices point half

        { Vertices = vertices.ToArray()
          Indices = indices.ToArray()
          TriangleCount = indices.Count / 3 }

    let tessellate (path: Path) (fillEnabled: bool) (strokeWidth: float32) (tolerance: float32) : PathMesh =
        let filled = if fillEnabled then fill path tolerance else PathMesh.Empty

        let stroked =
            if strokeWidth > 0f then
                stroke path strokeWidth tolerance
            else
                PathMesh.Empty

        if filled.IsEmpty then
            stroked
        elif stroked.IsEmpty then
            filled
        else
            let vertices = Array.append filled.Vertices stroked.Vertices
            let offset = filled.Vertices.Length

            let indices =
                Array.append filled.Indices (stroked.Indices |> Array.map (fun index -> index + offset))

            { Vertices = vertices
              Indices = indices
              TriangleCount = indices.Length / 3 }

type internal TessellationEntry =
    { Mesh: PathMesh
      mutable LastUsed: int64
      Bytes: int64 }

/// Bounded tessellation mesh cache shared by paint and measurement paths.
type TessellationCache(maxEntries: int, maxBytes: int64) =
    let entries =
        Dictionary<struct (Path * bool * float32 * float32), TessellationEntry>()

    let mutable bytes = 0L
    let mutable hits = 0L
    let mutable misses = 0L
    let mutable evictions = 0L
    let mutable clock = 0L

    let meshBytes (mesh: PathMesh) =
        int64 mesh.Vertices.Length * 8L + int64 mesh.Indices.Length * 4L

    let remove (key: struct (Path * bool * float32 * float32)) =
        match entries.TryGetValue key with
        | true, entry ->
            bytes <- bytes - entry.Bytes
            entries.Remove key |> ignore
            true
        | _ -> false

    let evictOne () =
        let mutable candidate: (struct (Path * bool * float32 * float32) * TessellationEntry) option =
            None

        for pair in entries do
            match candidate with
            | None -> candidate <- Some(pair.Key, pair.Value)
            | Some(_, current) when pair.Value.LastUsed < current.LastUsed -> candidate <- Some(pair.Key, pair.Value)
            | _ -> ()

        match candidate with
        | Some(key, _) ->
            remove key |> ignore
            evictions <- evictions + 1L
            true
        | None -> false

    member _.GetOrAdd
        (
            path: Path,
            fillEnabled: bool,
            strokeWidth: float32,
            scale: float32,
            tolerance: float32
        ) : PathMesh =
        let key = struct (path, fillEnabled, strokeWidth, max 0.1f scale)
        clock <- clock + 1L

        match entries.TryGetValue key with
        | true, entry ->
            hits <- hits + 1L
            entry.LastUsed <- clock
            entry.Mesh
        | _ ->
            misses <- misses + 1L

            let mesh =
                PathTessellator.tessellate path fillEnabled strokeWidth (tolerance / max 0.1f scale)

            let size = meshBytes mesh

            let mutable guard = 0

            while (entries.Count >= maxEntries || bytes + size > maxBytes)
                  && guard < maxEntries * 2 + 4 do
                guard <- guard + 1

                if not (evictOne ()) then
                    guard <- maxEntries * 2 + 4

            if size <= maxBytes then
                let entry =
                    { Mesh = mesh
                      LastUsed = clock
                      Bytes = size }

                entries[key] <- entry
                bytes <- bytes + size
                mesh
            else
                mesh

    member _.Clear() =
        entries.Clear()
        bytes <- 0L

    member _.Stats =
        { Entries = entries.Count
          Bytes = bytes
          Hits = hits
          Misses = misses
          Evictions = evictions }
