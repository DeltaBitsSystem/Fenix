namespace Fenix.Engine.Core

open System

/// Zero-allocation uniform 2D grid backed by flat pre-allocated arrays. Ids are `0 .. maxItems - 1`;
/// insert each id at most once between `Clear` calls. Queries write matching ids into a caller span
/// and return how many they wrote, so a frame loop needs no visitor closure.
[<Sealed>]
type SpatialGrid2D(minX: float32, minY: float32, maxX: float32, maxY: float32, cellSize: float32, maxItems: int) =
    let cell = max 0.001f cellSize
    let invCell = 1.0f / cell
    let cols = max 1 (int (ceil ((maxX - minX) * invCell)))
    let rows = max 1 (int (ceil ((maxY - minY) * invCell)))
    let head = Array.create (cols * rows) -1
    let next = Array.create (max 1 maxItems) -1
    let itemX = Array.zeroCreate<float32> (max 1 maxItems)
    let itemY = Array.zeroCreate<float32> (max 1 maxItems)
    let mutable count = 0

    let clampCol x =
        max 0 (min (cols - 1) (int ((x - minX) * invCell)))

    let clampRow y =
        max 0 (min (rows - 1) (int ((y - minY) * invCell)))

    member _.Cols = cols
    member _.Rows = rows
    member _.Count = count

    member _.Clear() =
        Array.Fill(head, -1)
        count <- 0

    member _.Capacity = next.Length

    member _.Insert(id: int, x: float32, y: float32) =
        if id < 0 || id >= next.Length then
            raise (ArgumentOutOfRangeException(nameof id, id, $"Ids run from 0 to {next.Length - 1}."))

        let cellIdx = clampRow y * cols + clampCol x
        itemX[id] <- x
        itemY[id] <- y
        next[id] <- head[cellIdx]
        head[cellIdx] <- id
        count <- count + 1

    /// Ids inside the rectangle, in grid order. Stops when `results` is full.
    member _.QueryRect(qMinX: float32, qMinY: float32, qMaxX: float32, qMaxY: float32, results: Span<int>) : int =
        let mutable written = 0
        let c0 = clampCol qMinX
        let c1 = clampCol qMaxX
        let r0 = clampRow qMinY
        let r1 = clampRow qMaxY

        for r = r0 to r1 do
            let rowBase = r * cols

            for c = c0 to c1 do
                let mutable idx = head[rowBase + c]

                while idx >= 0 do
                    let x = itemX[idx]
                    let y = itemY[idx]

                    if x >= qMinX && x <= qMaxX && y >= qMinY && y <= qMaxY && written < results.Length then
                        results[written] <- idx
                        written <- written + 1

                    idx <- next[idx]

        written

    /// Ids within `radius` of the center, in grid order. Stops when `results` is full.
    member _.QueryRadius(cx: float32, cy: float32, radius: float32, results: Span<int>) : int =
        let mutable written = 0
        let r2 = radius * radius
        let c0 = clampCol (cx - radius)
        let c1 = clampCol (cx + radius)
        let r0 = clampRow (cy - radius)
        let r1 = clampRow (cy + radius)

        for r = r0 to r1 do
            let rowBase = r * cols

            for c = c0 to c1 do
                let mutable idx = head[rowBase + c]

                while idx >= 0 do
                    let dx = itemX[idx] - cx
                    let dy = itemY[idx] - cy

                    if dx * dx + dy * dy <= r2 && written < results.Length then
                        results[written] <- idx
                        written <- written + 1

                    idx <- next[idx]

        written
