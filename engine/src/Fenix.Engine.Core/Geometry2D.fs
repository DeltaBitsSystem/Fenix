namespace Fenix.Engine.Core

open System.Numerics

/// Zero-allocation 2D geometry, segment projection, and spline interpolation helpers.
[<RequireQualifiedAccess>]
module Geometry2D =

    let inline distSq (a: Vector2) (b: Vector2) : float32 =
        let d = b - a
        d.X * d.X + d.Y * d.Y

    let inline lerp (a: Vector2) (b: Vector2) (t: float32) : Vector2 = a + (b - a) * t

    let segmentClosestPoint (a: Vector2) (b: Vector2) (p: Vector2) : Vector2 =
        let ab = b - a
        let lenSq = ab.X * ab.X + ab.Y * ab.Y

        if lenSq <= 1e-12f then
            a
        else
            let ap = p - a
            let t = max 0f (min 1f ((ap.X * ab.X + ap.Y * ab.Y) / lenSq))
            a + ab * t

    let inline segmentDistSq (a: Vector2) (b: Vector2) (p: Vector2) : float32 = distSq p (segmentClosestPoint a b p)

    let inline pointInAabb (minCorner: Vector2) (maxCorner: Vector2) (p: Vector2) : bool =
        p.X >= minCorner.X
        && p.X <= maxCorner.X
        && p.Y >= minCorner.Y
        && p.Y <= maxCorner.Y

    let cubicBezier (p0: Vector2) (p1: Vector2) (p2: Vector2) (p3: Vector2) (t: float32) : Vector2 =
        let u = 1f - t
        let uu = u * u
        let tt = t * t
        p0 * (uu * u) + p1 * (3f * uu * t) + p2 * (3f * u * tt) + p3 * (tt * t)

    let catmullRom (p0: Vector2) (p1: Vector2) (p2: Vector2) (p3: Vector2) (t: float32) : Vector2 =
        let t2 = t * t
        let t3 = t2 * t

        0.5f
        * ((2f * p1)
           + (-p0 + p2) * t
           + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2
           + (-p0 + 3f * p1 - 3f * p2 + p3) * t3)
