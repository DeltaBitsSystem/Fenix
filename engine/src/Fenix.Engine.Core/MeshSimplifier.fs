namespace Fenix.Engine.Core

open System
open System.Numerics

/// Coarser index buffers over the vertices a mesh already has, for drawing it from afar. Every level reads the same
/// vertex buffer, so skinning, shapes and per-vertex data need no second copy.
[<RequireQualifiedAccess>]
module MeshSimplifier =
    /// What a position lets happen to it. Two vertices at one position are two sides of a seam: a change of material,
    /// of normal or of texture coordinates.
    type private Kind =
        | Unused = 0uy
        | Inside = 1uy
        | Border = 2uy
        | Seam = 3uy
        | Locked = 4uy

    let private absent = -1
    let private several = -2

    let private quadricSize = 11

    /// Weights of the planes that hold an open edge where it is, against the surface's own.
    let private borderWeight = 10.0

    let private seamWeight = 1.0

    /// A triangle may turn this far (as a cosine) before a collapse counts as folding the surface.
    let private foldLimit = 0.25f

    let private addPlane (quadrics: float[]) position (normal: Vector3) (through: Vector3) weight =
        let a, b, c = float normal.X, float normal.Y, float normal.Z
        let d = -(a * float through.X + b * float through.Y + c * float through.Z)
        let at = position * quadricSize
        quadrics[at] <- quadrics[at] + weight * a * a
        quadrics[at + 1] <- quadrics[at + 1] + weight * b * b
        quadrics[at + 2] <- quadrics[at + 2] + weight * c * c
        quadrics[at + 3] <- quadrics[at + 3] + weight * a * b
        quadrics[at + 4] <- quadrics[at + 4] + weight * a * c
        quadrics[at + 5] <- quadrics[at + 5] + weight * b * c
        quadrics[at + 6] <- quadrics[at + 6] + weight * a * d
        quadrics[at + 7] <- quadrics[at + 7] + weight * b * d
        quadrics[at + 8] <- quadrics[at + 8] + weight * c * d
        quadrics[at + 9] <- quadrics[at + 9] + weight * d * d
        quadrics[at + 10] <- quadrics[at + 10] + weight

    /// Mean squared distance from `p` to the planes gathered at `position`.
    let private squaredError (quadrics: float[]) position (p: Vector3) =
        let x, y, z = float p.X, float p.Y, float p.Z
        let at = position * quadricSize
        let weight = quadrics[at + 10]

        if weight <= 0.0 then
            0.0
        else
            let value =
                quadrics[at] * x * x
                + quadrics[at + 1] * y * y
                + quadrics[at + 2] * z * z
                + quadrics[at + 9]
                + 2.0
                  * (quadrics[at + 3] * x * y
                     + quadrics[at + 4] * x * z
                     + quadrics[at + 5] * y * z
                     + quadrics[at + 6] * x
                     + quadrics[at + 7] * y
                     + quadrics[at + 8] * z)

            abs value / weight

    /// The first vertex at each vertex's position.
    let private weld (positions: Vector3[]) =
        let first = Collections.Generic.Dictionary<Vector3, int>(positions.Length)

        Array.init positions.Length (fun vertex ->
            match first.TryGetValue positions[vertex] with
            | true, known -> known
            | _ ->
                first[positions[vertex]] <- vertex
                vertex)

    /// The triangle corners around each vertex, and what its open edges make of it.
    type private Topology(positions: Vector3[], weld: int[]) =
        let count = positions.Length
        let starts = Array.zeroCreate<int> (count + 1)
        let mutable corners = Array.empty<int>
        let openTo = Array.zeroCreate<int> count
        let openFrom = Array.zeroCreate<int> count
        let kinds = Array.zeroCreate<Kind> count
        // The first two vertices in use at each position, and how many there are.
        let sides = Array.zeroCreate<int> (count * 2)
        let sideCount = Array.zeroCreate<int> count

        let next corner =
            if corner % 3 = 2 then corner - 2 else corner + 1

        let previous corner =
            if corner % 3 = 0 then corner + 2 else corner - 1

        let at (indices: int[]) corner = indices[corner]

        let hasEdge (indices: int[]) source target =
            let mutable found = false
            let mutable i = starts[source]

            while not found && i < starts[source + 1] do
                found <- at indices (next corners[i]) = target
                i <- i + 1

            found

        let mark (slots: int[]) vertex value =
            slots[vertex] <- if slots[vertex] = absent then value else several

        let samePlace a b = a >= 0 && b >= 0 && weld[a] = weld[b]

        let kindOf position =
            let a, b = sides[position * 2], sides[position * 2 + 1]

            match sideCount[position] with
            | 0 -> Kind.Unused
            | 1 when openTo[a] = absent && openFrom[a] = absent -> Kind.Inside
            | 1 when openTo[a] >= 0 && openFrom[a] >= 0 && not (samePlace openTo[a] openFrom[a]) -> Kind.Border
            | 2 when samePlace openTo[a] openFrom[b] && samePlace openFrom[a] openTo[b] -> Kind.Seam
            | _ -> Kind.Locked

        member _.Starts = starts
        member _.Corners = corners
        member _.OpenTo = openTo
        member _.OpenFrom = openFrom
        member _.Kinds = kinds
        member _.SideCount position = sideCount[position]
        member _.Side position index = sides[position * 2 + index]
        member _.Next corner = next corner
        member _.Previous corner = previous corner

        member _.Read(indices: int[], length: int) =
            Array.Clear starts
            Array.Clear sideCount
            Array.Fill(openTo, absent)
            Array.Fill(openFrom, absent)

            if corners.Length < length then
                corners <- Array.zeroCreate length

            for corner in 0 .. length - 1 do
                let vertex = indices[corner]
                starts[vertex + 1] <- starts[vertex + 1] + 1

            for vertex in 0 .. count - 1 do
                if starts[vertex + 1] > 0 then
                    let position = weld[vertex]

                    if sideCount[position] < 2 then
                        sides[position * 2 + sideCount[position]] <- vertex

                    sideCount[position] <- sideCount[position] + 1

                starts[vertex + 1] <- starts[vertex + 1] + starts[vertex]

            // Filling backwards leaves every start where it began.
            let fill = Array.sub starts 1 count

            for corner in length - 1 .. -1 .. 0 do
                let vertex = indices[corner]
                fill[vertex] <- fill[vertex] - 1
                corners[fill[vertex]] <- corner

            for corner in 0 .. length - 1 do
                let source, target = indices[corner], indices[next corner]

                if not (hasEdge indices target source) then
                    mark openTo source target
                    mark openFrom target source

            for position in 0 .. count - 1 do
                kinds[position] <- kindOf position

    let private gatherQuadrics (positions: Vector3[]) (weld: int[]) (topology: Topology) (indices: int[]) =
        let quadrics = Array.zeroCreate<float> (positions.Length * quadricSize)

        for triangle in 0 .. indices.Length / 3 - 1 do
            let corner offset = indices[triangle * 3 + offset]
            let a, b, c = positions[corner 0], positions[corner 1], positions[corner 2]
            let cross = Vector3.Cross(b - a, c - a)
            let length = cross.Length()

            if length > 0f then
                let normal = cross / length

                for offset in 0..2 do
                    addPlane quadrics weld[corner offset] normal a (float length * 0.5)

                for offset in 0..2 do
                    let source, target = corner offset, corner ((offset + 1) % 3)

                    if topology.OpenTo[source] = target || topology.OpenFrom[target] = source then
                        let edge = positions[target] - positions[source]
                        let across = Vector3.Cross(edge, normal)

                        if across.LengthSquared() > 0f then
                            let scale =
                                if topology.Kinds[weld[source]] = Kind.Border then
                                    borderWeight
                                else
                                    seamWeight

                            let weight = float (edge.LengthSquared()) * scale
                            let plane = Vector3.Normalize across
                            addPlane quadrics weld[source] plane positions[source] weight
                            addPlane quadrics weld[target] plane positions[source] weight

        quadrics

    /// For each of `errors` (ascending distances, in the units of `positions`), the triangles left when the surface may
    /// move about that far. Material borders, texture seams and open edges stay closed and in place. Degenerate
    /// triangles are dropped, and each level is a further step of the one before.
    let levels (positions: Vector3[]) (indices: uint32[]) (errors: float32[]) : uint32[][] =
        let weld = weld positions
        let topology = Topology(positions, weld)
        let current = indices |> Array.map int
        let mutable length = current.Length
        let target = Array.init positions.Length id
        let touched = Array.zeroCreate<bool> positions.Length

        /// Rewrites the triangles after the collapses of a pass and drops those that lost their area.
        let compact () =
            let mutable kept = 0

            for triangle in 0 .. length / 3 - 1 do
                let a = target[current[triangle * 3]]
                let b = target[current[triangle * 3 + 1]]
                let c = target[current[triangle * 3 + 2]]

                if weld[a] <> weld[b] && weld[b] <> weld[c] && weld[c] <> weld[a] then
                    current[kept] <- a
                    current[kept + 1] <- b
                    current[kept + 2] <- c
                    kept <- kept + 3

            length <- kept

        compact ()
        topology.Read(current, length)
        let quadrics = gatherQuadrics positions weld topology (Array.sub current 0 length)

        /// The vertex the other side of a seam goes to when `source` goes to `destination`, `absent` when it has none.
        let otherSide source destination =
            let position = weld[source]

            let twin =
                if topology.Side position 0 = source then
                    topology.Side position 1
                else
                    topology.Side position 0

            let moved =
                if topology.OpenTo[source] = destination then
                    topology.OpenFrom[twin]
                else
                    topology.OpenTo[twin]

            struct (twin, moved)

        let allowed source destination =
            let along =
                topology.OpenTo[source] = destination || topology.OpenFrom[source] = destination

            let kind = topology.Kinds[weld[destination]]

            match topology.Kinds[weld[source]] with
            | Kind.Inside -> true
            | Kind.Border -> along && (kind = Kind.Border || kind = Kind.Locked)
            | Kind.Seam -> along && (kind = Kind.Seam || kind = Kind.Locked)
            | _ -> false

        /// Whether moving `source` turns over a triangle that survives the move.
        let folds source (destination: int) =
            let place = weld[destination]
            let moved = positions[destination]
            let mutable folded = false
            let mutable i = topology.Starts[source]

            while not folded && i < topology.Starts[source + 1] do
                let corner = topology.Corners[i]
                let b = target[current[topology.Next corner]]
                let c = target[current[topology.Previous corner]]

                if weld[b] <> place && weld[c] <> place then
                    let edge = positions[c] - positions[b]
                    let before = Vector3.Cross(edge, positions[source] - positions[b])
                    let after = Vector3.Cross(edge, moved - positions[b])

                    folded <- Vector3.Dot(before, after) <= foldLimit * before.Length() * after.Length()

                i <- i + 1

            folded

        let sources = ResizeArray<struct (int * int)>()
        let costs = ResizeArray<float>()

        let consider source destination limit =
            if allowed source destination then
                let cost = squaredError quadrics weld[source] positions[destination]

                if cost <= limit then
                    sources.Add(struct (source, destination))
                    costs.Add cost

        let merge source destination =
            let from, into = weld[source] * quadricSize, weld[destination] * quadricSize

            for i in 0 .. quadricSize - 1 do
                quadrics[into + i] <- quadrics[into + i] + quadrics[from + i]

        /// One round of collapses, cheapest first, none next to another that would change its cost.
        let collapse limit =
            sources.Clear()
            costs.Clear()

            for corner in 0 .. length - 1 do
                let a, b = current[corner], current[topology.Next corner]
                consider a b limit
                consider b a limit

            let order = costs.ToArray()
            let picks = sources.ToArray()
            Array.Sort(order, picks)
            Array.Clear touched
            let mutable collapsed = 0

            for struct (source, destination) in picks do
                if not touched[weld[source]] && not touched[weld[destination]] then
                    let struct (twin, twinTo) =
                        if topology.Kinds[weld[source]] = Kind.Seam then
                            otherSide source destination
                        else
                            struct (absent, absent)

                    let whole = twin = absent || (twinTo >= 0 && weld[twinTo] = weld[destination])

                    if
                        whole
                        && not (folds source destination)
                        && (twin = absent || not (folds twin twinTo))
                    then
                        target[source] <- destination

                        if twin <> absent then
                            target[twin] <- twinTo

                        merge source destination
                        touched[weld[source]] <- true
                        touched[weld[destination]] <- true
                        collapsed <- collapsed + 1

            compact ()
            topology.Read(current, length)
            collapsed

        errors
        |> Array.map (fun error ->
            let limit = float error * float error
            let mutable working = true

            while working do
                let before = length / 3
                working <- collapse limit * 100 > before

            Array.init length (fun i -> uint32 current[i]))
