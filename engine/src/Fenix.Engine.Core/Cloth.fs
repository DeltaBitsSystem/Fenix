namespace Fenix.Engine.Core

open System
open System.Collections.Generic
open System.Numerics

[<Struct>]
type ClothConstraint = { A: int; B: int; RestLength: float32 }

type ClothSettings =
    {
        /// Share of last step's velocity kept each step; below 1 it stands in for air drag.
        Damping: float32
        /// Pull of each free particle back toward its rest position, per second squared per metre.
        RestStiffness: float32
        Gravity: Vector3
        /// Constraint relaxation passes per step; more passes make the cloth stretch less.
        Iterations: int
        /// Share of a collider's penetration removed in one step; below 1 keeps contact from snapping.
        ContactResponse: float32
        /// Lowest height a free particle may reach, or none for cloth without a floor.
        Floor: float32 voption
    }

/// Acceleration on a free particle at `position` and simulation time `time`, such as wind.
type ClothForce = delegate of position: Vector3 * time: float32 -> Vector3

module ClothTopology =
    /// One distance constraint per unique triangle edge, at the edge's rest length. `triangles` holds particle
    /// indices three at a time; degenerate edges shorter than a tenth of a millimetre are dropped.
    let edgeConstraints (rest: Vector3[]) (triangles: int[]) : ClothConstraint[] =
        let seen = HashSet<int64>()
        let constraints = ResizeArray<ClothConstraint>()

        let add a b =
            if a <> b then
                let lo, hi = min a b, max a b

                if seen.Add((int64 lo <<< 32) ||| int64 hi) then
                    let length = Vector3.Distance(rest[lo], rest[hi])

                    if length > 1e-4f then
                        constraints.Add { A = lo; B = hi; RestLength = length }

        let mutable index = 0

        while index + 2 < triangles.Length do
            add triangles[index] triangles[index + 1]
            add triangles[index + 1] triangles[index + 2]
            add triangles[index + 2] triangles[index]
            index <- index + 3

        constraints.ToArray()

/// Position-based Verlet cloth: free particles integrate, colliders push them out, then distance constraints relax
/// the sheet back toward its rest lengths. Pinned particles never move. Stepping allocates nothing.
[<Sealed>]
type Cloth(rest: Vector3[], pinned: bool[], constraints: ClothConstraint[], settings: ClothSettings) =
    do
        if pinned.Length <> rest.Length then
            invalidArg (nameof pinned) "Every particle needs a pinned flag."

        for c in constraints do
            if c.A < 0 || c.B < 0 || c.A >= rest.Length || c.B >= rest.Length then
                invalidArg (nameof constraints) $"Constraint {c.A}-{c.B} names a particle that does not exist."

    let positions = Array.copy rest
    let previous = Array.copy rest

    let closestOnSegment (a: Vector3) (b: Vector3) (point: Vector3) =
        let ab = b - a
        let lengthSquared = ab.LengthSquared()

        if lengthSquared < 1e-6f then
            a
        else
            a + ab * Math.Clamp(Vector3.Dot(point - a, ab) / lengthSquared, 0f, 1f)

    member _.Positions = positions
    member _.RestPositions = rest
    member _.Pinned = pinned
    member _.ParticleCount = rest.Length
    member _.ConstraintCount = constraints.Length
    member _.Settings = settings

    member _.Reset() =
        Array.Copy(rest, positions, rest.Length)
        Array.Copy(rest, previous, rest.Length)

    /// Advances free particles by one Verlet step of `dt` seconds under gravity, the rest tether and `force`.
    member _.Integrate(dt: float32, time: float32, force: ClothForce) =
        let dtSquared = dt * dt

        for p = 0 to positions.Length - 1 do
            if not pinned[p] then
                let current = positions[p]
                let velocity = (current - previous[p]) * settings.Damping
                previous[p] <- current

                let acceleration =
                    settings.Gravity
                    + (rest[p] - current) * settings.RestStiffness
                    + (if isNull force then
                           Vector3.Zero
                       else
                           force.Invoke(current, time))

                positions[p] <- current + velocity + acceleration * dtSquared

    /// Pushes free particles out of a sphere of `radius` swept from `start` to `finish`, so a fast body cannot pass
    /// between two steps, and moves each touched particle by `carry` as well (the body dragging the cloth along).
    member _.CollideSweptSphere(start: Vector3, finish: Vector3, radius: float32, carry: Vector3) =
        let radiusSquared = radius * radius
        let travel = finish - start
        let travelLength = travel.Length()

        for p = 0 to positions.Length - 1 do
            if not pinned[p] then
                let current = positions[p]
                let delta = current - closestOnSegment start finish current
                let distanceSquared = delta.LengthSquared()

                if distanceSquared < radiusSquared then
                    let distance = MathF.Sqrt(max 1e-6f distanceSquared)

                    let direction =
                        if distance > 1e-4f then delta / distance
                        elif travelLength > 1e-4f then travel / travelLength
                        else Vector3.UnitX

                    positions[p] <- current + direction * ((radius - distance) * settings.ContactResponse) + carry

    /// Pushes free particles horizontally out of an upright cylinder standing on `base`, between `bottom` and `top`
    /// metres above it: a cheap stand-in for a body.
    member _.CollideUprightCylinder(baseCenter: Vector3, radius: float32, bottom: float32, top: float32) =
        let radiusSquared = radius * radius

        for p = 0 to positions.Length - 1 do
            if not pinned[p] then
                let current = positions[p]

                if current.Y >= baseCenter.Y + bottom && current.Y <= baseCenter.Y + top then
                    let dx = current.X - baseCenter.X
                    let dz = current.Z - baseCenter.Z
                    let distanceSquared = dx * dx + dz * dz

                    if distanceSquared < radiusSquared then
                        let distance = MathF.Sqrt(max 1e-6f distanceSquared)
                        let push = radius - distance

                        positions[p] <-
                            if distance > 1e-4f then
                                Vector3(current.X + dx / distance * push, current.Y, current.Z + dz / distance * push)
                            else
                                Vector3(current.X + push, current.Y, current.Z)

    /// Relaxes every distance constraint `Iterations` times, holding pinned ends, then applies the floor.
    member _.Solve() =
        for _ = 1 to settings.Iterations do
            for index = 0 to constraints.Length - 1 do
                let c = constraints[index]
                let a = positions[c.A]
                let b = positions[c.B]
                let delta = b - a
                let length = delta.Length()

                if length > 1e-5f then
                    let correction = delta * ((length - c.RestLength) / length * 0.5f)
                    let freeA = not pinned[c.A]
                    let freeB = not pinned[c.B]

                    if freeA && freeB then
                        positions[c.A] <- a + correction
                        positions[c.B] <- b - correction
                    elif freeA then
                        positions[c.A] <- a + correction * 2f
                    elif freeB then
                        positions[c.B] <- b - correction * 2f

            match settings.Floor with
            | ValueSome floor ->
                for p = 0 to positions.Length - 1 do
                    if not pinned[p] && positions[p].Y < floor then
                        positions[p] <- Vector3(positions[p].X, floor, positions[p].Z)
            | ValueNone -> ()

    /// Area-weighted particle normals for `triangles` (particle indices three at a time), written into `normals`.
    member _.ComputeNormals(triangles: ReadOnlySpan<int>, normals: Span<Vector3>) =
        normals.Slice(0, positions.Length).Clear()
        let mutable index = 0

        while index + 2 < triangles.Length do
            let p0 = triangles[index]
            let p1 = triangles[index + 1]
            let p2 = triangles[index + 2]

            let face =
                Vector3.Cross(positions[p1] - positions[p0], positions[p2] - positions[p0])

            normals[p0] <- normals[p0] + face
            normals[p1] <- normals[p1] + face
            normals[p2] <- normals[p2] + face
            index <- index + 3

        for p = 0 to positions.Length - 1 do
            let lengthSquared = normals[p].LengthSquared()

            normals[p] <-
                if lengthSquared > 1e-8f then
                    normals[p] / MathF.Sqrt lengthSquared
                else
                    Vector3.UnitY
