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

type LineJoin =
    | Miter
    | Round
    | Bevel

type LineCap =
    | Butt
    | Round
    | Square

/// How a stroke turns corners, ends and breaks into dashes. `DashPattern` alternates on and off
/// lengths in logical pixels starting with "on" (an odd count repeats once, as in SVG);
/// `DashOffset` shifts where the pattern starts along each contour. Each dash gets the caps.
type PathStrokeOptions =
    { Join: LineJoin
      Cap: LineCap
      MiterLimit: float32
      DashPattern: float32[] option
      DashOffset: float32 }

    static member Default =
        { Join = LineJoin.Round
          Cap = LineCap.Round
          MiterLimit = 4f
          DashPattern = None
          DashOffset = 0f }

    static member Dashed(pattern: float32[]) =
        { PathStrokeOptions.Default with
            Cap = LineCap.Butt
            DashPattern = Some pattern }

type private Contour = { Points: Point list; Closed: bool }

[<Struct>]
type private FillEdge =
    { X0: float
      Y0: float
      X1: float
      Y1: float
      Direction: int }

    member this.XAt(y: float) =
        this.X0 + (y - this.Y0) * (this.X1 - this.X0) / (this.Y1 - this.Y0)

module PathTessellator =
    let private closeEnough (a: Point) (b: Point) =
        abs (a.X - b.X) <= 1e-5f && abs (a.Y - b.Y) <= 1e-5f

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
            | PathCommand.MoveTo point ->
                finishContour false
                current <- point
                contourStart <- point
                append point
                hasPoint <- true
            | PathCommand.LineTo point ->
                if not hasPoint then
                    append current
                    hasPoint <- true

                append point
                current <- point
            | PathCommand.QuadraticTo(control, finish) ->
                if not hasPoint then
                    append current
                    hasPoint <- true

                flattenQuadratic current control finish
                current <- finish
            | PathCommand.CubicTo(control1, control2, finish) ->
                if not hasPoint then
                    append current
                    hasPoint <- true

                flattenCubic current control1 control2 finish
                current <- finish
            | PathCommand.ArcTo(center, radiusX, radiusY, startAngle, sweepAngle) ->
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
            | PathCommand.Close ->
                if hasPoint then
                    append contourStart
                    finishContour true
                    current <- contourStart

        finishContour false
        List.ofSeq contours

    let flatten (path: Path) (tolerance: float32) : Point list list =
        flattenPath path tolerance |> List.map (fun contour -> contour.Points)

    let private fillEdges (contours: Contour list) : FillEdge[] =
        let edges = ResizeArray<FillEdge>()

        for contour in contours do
            let points = contour.Points |> Array.ofList

            if points.Length >= 3 then
                for index in 0 .. points.Length - 1 do
                    let a = points[index]
                    let b = points[(index + 1) % points.Length]
                    let ax, ay, bx, by = float a.X, float a.Y, float b.X, float b.Y

                    if ay < by then
                        edges.Add
                            { X0 = ax
                              Y0 = ay
                              X1 = bx
                              Y1 = by
                              Direction = 1 }
                    elif by < ay then
                        edges.Add
                            { X0 = bx
                              Y0 = by
                              X1 = ax
                              Y1 = ay
                              Direction = -1 }

        edges.ToArray() |> Array.sortBy (fun edge -> edge.Y0)

    let private crossingHeights (edges: FillEdge[]) (heights: ResizeArray<float>) =
        for i in 0 .. edges.Length - 1 do
            let a = edges[i]
            let mutable j = i + 1

            while j < edges.Length && edges[j].Y0 < a.Y1 do
                let b = edges[j]

                if max (min a.X0 a.X1) (min b.X0 b.X1) <= min (max a.X0 a.X1) (max b.X0 b.X1) then
                    let dax = a.X1 - a.X0
                    let day = a.Y1 - a.Y0
                    let dbx = b.X1 - b.X0
                    let dby = b.Y1 - b.Y0
                    let denominator = dax * dby - day * dbx

                    if abs denominator > 1e-12 then
                        let ox = b.X0 - a.X0
                        let oy = b.Y0 - a.Y0
                        let t = (ox * dby - oy * dbx) / denominator
                        let u = (ox * day - oy * dax) / denominator

                        if t > 1e-9 && t < 1.0 - 1e-9 && u > 1e-9 && u < 1.0 - 1e-9 then
                            heights.Add(a.Y0 + t * day)

                j <- j + 1

    let private slabEpsilon = 1e-7

    let private triangulateFill (rule: FillRule) (contours: Contour list) : PathMesh =
        let edges = fillEdges contours
        let vertices = ResizeArray<PathVertex>()
        let indices = ResizeArray<int>()

        if edges.Length > 0 then
            let candidates = ResizeArray<float>()

            for edge in edges do
                candidates.Add edge.Y0
                candidates.Add edge.Y1

            crossingHeights edges candidates
            candidates.Sort()
            let heights = ResizeArray<float>()

            for height in candidates do
                if heights.Count = 0 || height - heights[heights.Count - 1] > slabEpsilon then
                    heights.Add height

            let inside winding =
                match rule with
                | NonZero -> winding <> 0
                | EvenOdd -> winding &&& 1 <> 0

            let active = ResizeArray<FillEdge>()
            let spanning = ResizeArray<struct (float * FillEdge)>()
            let mutable next = 0

            let emit (left: FillEdge) (right: FillEdge) (top: float) (bottom: float) =
                let lt = float32 (left.XAt top)
                let rt = float32 (right.XAt top)
                let lb = float32 (left.XAt bottom)
                let rb = float32 (right.XAt bottom)
                let t = float32 top
                let b = float32 bottom
                let first = vertices.Count
                vertices.Add { Px = lt; Py = t }
                vertices.Add { Px = rt; Py = t }
                vertices.Add { Px = rb; Py = b }
                vertices.Add { Px = lb; Py = b }

                if abs (rt - lt) > 1e-6f || abs (rb - lb) > 1e-6f then
                    if abs (rt - lt) > 1e-6f then
                        indices.Add first
                        indices.Add(first + 1)
                        indices.Add(first + 2)

                    if abs (rb - lb) > 1e-6f then
                        indices.Add first
                        indices.Add(first + 2)
                        indices.Add(first + 3)

            for slab in 0 .. heights.Count - 2 do
                let top = heights[slab]
                let bottom = heights[slab + 1]
                active.RemoveAll(fun edge -> edge.Y1 <= top + slabEpsilon) |> ignore

                while next < edges.Length && edges[next].Y0 < bottom - slabEpsilon do
                    active.Add edges[next]
                    next <- next + 1

                let middle = (top + bottom) * 0.5
                spanning.Clear()

                for edge in active do
                    if edge.Y0 <= top + slabEpsilon && edge.Y1 >= bottom - slabEpsilon then
                        spanning.Add(struct (edge.XAt middle, edge))

                let ordered = spanning.ToArray() |> Array.sortBy (fun (struct (x, _)) -> x)
                let mutable winding = 0
                let mutable start = -1

                for index in 0 .. ordered.Length - 1 do
                    let struct (_, edge) = ordered[index]
                    winding <- winding + edge.Direction

                    match inside winding, start with
                    | true, -1 -> start <- index
                    | false, first when first >= 0 ->
                        let struct (_, left) = ordered[first]
                        emit left edge top bottom
                        start <- -1
                    | _ -> ()

        { Vertices = vertices.ToArray()
          Indices = indices.ToArray()
          TriangleCount = indices.Count / 3 }

    let fill (path: Path) (tolerance: float32) : PathMesh =
        flattenPath path tolerance |> triangulateFill path.FillRule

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

    let private addFan
        (vertices: ResizeArray<PathVertex>)
        (indices: ResizeArray<int>)
        (center: Point)
        (radius: float32)
        (startAngle: float32)
        (sweep: float32)
        (tolerance: float32)
        =
        let step =
            if radius <= tolerance then
                MathF.PI / 4f
            else
                2f * MathF.Acos(max -1f (min 1f (1f - tolerance / radius)))

        let step = max (MathF.PI / 32f) (min (MathF.PI / 4f) step)
        let steps = max 2 (int (MathF.Ceiling(MathF.Abs sweep / step)))
        let centerIndex = vertices.Count
        vertices.Add { Px = center.X; Py = center.Y }

        for index in 0..steps do
            let angle = startAngle + sweep * float32 index / float32 steps

            vertices.Add
                { Px = center.X + cos angle * radius
                  Py = center.Y + sin angle * radius }

        for index in 0 .. steps - 1 do
            indices.Add centerIndex
            indices.Add(centerIndex + index + 1)
            indices.Add(centerIndex + index + 2)

    let private dedupe (points: Point[]) =
        let result = ResizeArray<Point>()

        for point in points do
            if result.Count = 0 || not (closeEnough result[result.Count - 1] point) then
                result.Add point

        result.ToArray()

    /// Splits a flattened polyline into the "on" runs of a dash pattern. Returns None when the
    /// pattern draws everything (no usable gaps).
    let dashRuns (points: Point[]) (closed: bool) (pattern: float32[]) (offset: float32) =
        let pattern =
            if pattern.Length % 2 = 1 then
                Array.append pattern pattern
            else
                pattern

        let total = Array.sum pattern

        if
            pattern.Length = 0
            || total <= 1e-4f
            || Array.exists (fun value -> value < 0f || Single.IsNaN value || Single.IsInfinity value) pattern
        then
            None
        else
            let runs = ResizeArray<Point[]>()
            let current = ResizeArray<Point>()
            let mutable index = 0
            let mutable phase = ((offset % total) + total) % total

            while phase >= pattern[index] do
                phase <- phase - pattern[index]
                index <- (index + 1) % pattern.Length

            let mutable remaining = pattern[index] - phase
            let mutable on = index % 2 = 0
            let startsOn = on
            let count = points.Length
            let segments = if closed then count else count - 1

            if on then
                current.Add points[0]

            for segment in 0 .. segments - 1 do
                let a = points[segment]
                let b = points[(segment + 1) % count]
                let dx = b.X - a.X
                let dy = b.Y - a.Y
                let length = sqrt (dx * dx + dy * dy)
                let mutable travelled = 0f

                while length - travelled > remaining do
                    travelled <- travelled + remaining
                    let t = travelled / length
                    let split = { X = a.X + dx * t; Y = a.Y + dy * t }

                    if on then
                        current.Add split
                        runs.Add(current.ToArray())
                        current.Clear()
                    else
                        current.Add split

                    on <- not on
                    index <- (index + 1) % pattern.Length
                    remaining <- pattern[index]

                remaining <- remaining - (length - travelled)

                if on then
                    current.Add b

            if on && current.Count > 0 then
                if closed && startsOn && runs.Count > 0 then
                    runs[0] <- Array.append (current.ToArray()) runs[0].[1..]
                else
                    runs.Add(current.ToArray())

            Some(List.ofSeq runs)

    let strokeWith (options: PathStrokeOptions) (path: Path) (width: float32) (tolerance: float32) : PathMesh =
        let contours = flattenPath path tolerance
        let vertices = ResizeArray<PathVertex>()
        let indices = ResizeArray<int>()
        let half = max 0f width * 0.5f
        let tolerance = max 0.01f tolerance

        let point (x: float32) (y: float32) : Point = { X = x; Y = y }

        let direction (a: Point) (b: Point) =
            let dx = b.X - a.X
            let dy = b.Y - a.Y
            let length = sqrt (dx * dx + dy * dy)
            struct (dx / length, dy / length)

        let addSegment (start: Point) (finish: Point) =
            let struct (dx, dy) = direction start finish
            let nx = -dy * half
            let ny = dx * half

            addTriangle
                vertices
                indices
                (point (start.X + nx) (start.Y + ny))
                (point (finish.X + nx) (finish.Y + ny))
                (point (finish.X - nx) (finish.Y - ny))

            addTriangle
                vertices
                indices
                (point (start.X + nx) (start.Y + ny))
                (point (finish.X - nx) (finish.Y - ny))
                (point (start.X - nx) (start.Y - ny))

        let addJoin (p: Point) (struct (d0x, d0y)) (struct (d1x, d1y)) =
            let cross = d0x * d1y - d0y * d1x
            let dot = d0x * d1x + d0y * d1y

            if abs cross < 1e-4f && dot > 0f then
                ()
            elif abs cross < 1e-4f then
                match options.Join with
                | LineJoin.Round ->
                    let startAngle = MathF.Atan2(d0x, -d0y)
                    addFan vertices indices p half startAngle (-MathF.PI) tolerance
                | _ -> ()
            else
                let s = if cross > 0f then -1f else 1f
                let a = point (p.X + s * -d0y * half) (p.Y + s * d0x * half)
                let b = point (p.X + s * -d1y * half) (p.Y + s * d1x * half)

                let bevel () = addTriangle vertices indices p a b

                match options.Join with
                | LineJoin.Bevel -> bevel ()
                | LineJoin.Miter ->
                    let ratio = 1f / sqrt ((1f + dot) * 0.5f)

                    if ratio <= options.MiterLimit then
                        let scale = s * half / (1f + dot)
                        let tip = point (p.X + (-d0y - d1y) * scale) (p.Y + (d0x + d1x) * scale)
                        addTriangle vertices indices p a tip
                        addTriangle vertices indices p tip b
                    else
                        bevel ()
                | LineJoin.Round ->
                    let angleA = MathF.Atan2(s * d0x, s * -d0y)
                    let angleB = MathF.Atan2(s * d1x, s * -d1y)
                    let mutable sweep = angleB - angleA

                    while sweep > MathF.PI do
                        sweep <- sweep - 2f * MathF.PI

                    while sweep < -MathF.PI do
                        sweep <- sweep + 2f * MathF.PI

                    addFan vertices indices p half angleA sweep tolerance

        let addCap (p: Point) (struct (dx, dy)) =
            match options.Cap with
            | LineCap.Butt -> ()
            | LineCap.Square ->
                let nx = -dy * half
                let ny = dx * half
                let ex = dx * half
                let ey = dy * half

                addTriangle
                    vertices
                    indices
                    (point (p.X + nx) (p.Y + ny))
                    (point (p.X + nx + ex) (p.Y + ny + ey))
                    (point (p.X - nx + ex) (p.Y - ny + ey))

                addTriangle
                    vertices
                    indices
                    (point (p.X + nx) (p.Y + ny))
                    (point (p.X - nx + ex) (p.Y - ny + ey))
                    (point (p.X - nx) (p.Y - ny))
            | LineCap.Round ->
                let startAngle = MathF.Atan2(dx, -dy)
                addFan vertices indices p half startAngle (-MathF.PI) tolerance

        let strokePolyline (points: Point[]) (closed: bool) =
            let count = points.Length

            if count = 1 then
                match options.Cap with
                | LineCap.Round -> addFan vertices indices points[0] half 0f (2f * MathF.PI) tolerance
                | LineCap.Square ->
                    let p = points[0]

                    addTriangle
                        vertices
                        indices
                        (point (p.X - half) (p.Y - half))
                        (point (p.X + half) (p.Y - half))
                        (point (p.X + half) (p.Y + half))

                    addTriangle
                        vertices
                        indices
                        (point (p.X - half) (p.Y - half))
                        (point (p.X + half) (p.Y + half))
                        (point (p.X - half) (p.Y + half))
                | LineCap.Butt -> ()
            elif count >= 2 then
                let segmentCount = if closed then count else count - 1

                let segmentDirection index =
                    direction points[index % count] points[(index + 1) % count]

                for index in 0 .. segmentCount - 1 do
                    addSegment points[index % count] points[(index + 1) % count]

                if closed then
                    for index in 0 .. count - 1 do
                        addJoin points[index] (segmentDirection ((index + count - 1) % count)) (segmentDirection index)
                else
                    for index in 1 .. count - 2 do
                        addJoin points[index] (segmentDirection (index - 1)) (segmentDirection index)

                    let struct (sx, sy) = segmentDirection 0
                    addCap points[0] (struct (-sx, -sy))
                    addCap points[count - 1] (segmentDirection (count - 2))

        if half > 0f then
            for contour in contours do
                let mutable points = dedupe (Array.ofList contour.Points)

                let closed =
                    contour.Closed
                    && points.Length > 2
                    && closeEnough points[0] points[points.Length - 1]

                if closed then
                    points <- Array.sub points 0 (points.Length - 1)

                let dashes =
                    match options.DashPattern with
                    | Some pattern when points.Length >= 2 -> dashRuns points closed pattern options.DashOffset
                    | _ -> None

                match dashes with
                | Some runs ->
                    for run in runs do
                        strokePolyline (dedupe run) false
                | None -> strokePolyline points closed

        { Vertices = vertices.ToArray()
          Indices = indices.ToArray()
          TriangleCount = indices.Count / 3 }

    let tessellateWith
        (options: PathStrokeOptions)
        (path: Path)
        (fillEnabled: bool)
        (strokeWidth: float32)
        (tolerance: float32)
        : PathMesh =
        let filled = if fillEnabled then fill path tolerance else PathMesh.Empty

        let stroked =
            if strokeWidth > 0f then
                strokeWith options path strokeWidth tolerance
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
        Dictionary<struct (Path * bool * PathStrokeOptions * float32 * float32), TessellationEntry>()

    let mutable bytes = 0L
    let mutable hits = 0L
    let mutable misses = 0L
    let mutable evictions = 0L
    let mutable clock = 0L

    let meshBytes (mesh: PathMesh) =
        int64 mesh.Vertices.Length * 8L + int64 mesh.Indices.Length * 4L

    let remove (key: struct (Path * bool * PathStrokeOptions * float32 * float32)) =
        match entries.TryGetValue key with
        | true, entry ->
            bytes <- bytes - entry.Bytes
            entries.Remove key |> ignore
            true
        | _ -> false

    let evictOne () =
        let mutable candidate: (struct (Path * bool * PathStrokeOptions * float32 * float32) * TessellationEntry) option =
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
            options: PathStrokeOptions,
            scale: float32,
            tolerance: float32
        ) : PathMesh =
        let key = struct (path, fillEnabled, options, strokeWidth, max 0.1f scale)
        clock <- clock + 1L

        match entries.TryGetValue key with
        | true, entry ->
            hits <- hits + 1L
            entry.LastUsed <- clock
            entry.Mesh
        | _ ->
            misses <- misses + 1L

            let mesh =
                PathTessellator.tessellateWith options path fillEnabled strokeWidth (tolerance / max 0.1f scale)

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
