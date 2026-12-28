namespace Fenix.Engine.Core

open System
open System.Numerics

/// Sub-pixel camera jitter and camera-cut detection for temporal anti-aliasing and upscaling.
[<RequireQualifiedAccess>]
module TemporalJitter =
    let private radicalInverse (baseValue: int) (index: int) =
        let mutable value = 0.0
        let mutable factor = 1.0 / float baseValue
        let mutable n = index

        while n > 0 do
            value <- value + float (n % baseValue) * factor
            n <- n / baseValue
            factor <- factor / float baseValue

        float32 value

    /// Halton(2, 3) sub-pixel offset in [-0.5, 0.5] pixels for `frameIndex` in a cycle of `phaseCount` frames.
    let offset (phaseCount: int) (frameIndex: int64) : Vector2 =
        let phases = max 1 phaseCount
        let wrapped = int ((frameIndex % int64 phases + int64 phases) % int64 phases) + 1
        Vector2(radicalInverse 2 wrapped - 0.5f, radicalInverse 3 wrapped - 0.5f)

    /// Shifts a view-projection matrix by `jitterPixels` in screen-down pixel coordinates.
    let apply (viewProjection: Matrix4x4) (jitterPixels: Vector2) (width: int) (height: int) : Matrix4x4 =
        if width <= 0 || height <= 0 || jitterPixels = Vector2.Zero then
            viewProjection
        else
            let dx = 2f * jitterPixels.X / float32 width
            let dy = -2f * jitterPixels.Y / float32 height

            let shift =
                Matrix4x4(1f, 0f, 0f, 0f, 0f, 1f, 0f, 0f, 0f, 0f, 1f, 0f, dx, dy, 0f, 1f)

            Matrix4x4.Multiply(viewProjection, shift)

    /// True when the camera jumped or turned sharply enough that temporal history should be discarded.
    let isCameraCut
        (previousPosition: Vector3)
        (currentPosition: Vector3)
        (previousForward: Vector3)
        (currentForward: Vector3)
        (maxPositionStep: float32)
        (minForwardDot: float32)
        : bool =
        let moved = Vector3.DistanceSquared(previousPosition, currentPosition)

        let turned =
            Vector3.Dot(Vector3.Normalize previousForward, Vector3.Normalize currentForward)

        not (Single.IsFinite moved && Single.IsFinite turned)
        || moved > maxPositionStep * maxPositionStep
        || turned < minForwardDot
