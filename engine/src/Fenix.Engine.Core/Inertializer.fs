namespace Fenix.Engine.Core

open System
open System.Numerics

/// Critically damped spring-damper primitives for inertialized motion blending and smooth
/// biomechanical tracking. All functions are pure and allocation-free.
module SpringDamper =

    /// Converts a half-life in seconds to the spring damping coefficient `gamma = 2 * ln(2) / halfLife`.
    let inline halfLifeToDamping (halfLife: float32) : float32 =
        let h = max 1e-4f halfLife
        2.0f * 0.69314718f / h

    /// Critically damped decay toward zero for a scalar offset `x0` and velocity `v0` over `dt` seconds.
    let inline decayScalar (x0: float32) (v0: float32) (damping: float32) (dt: float32) : struct (float32 * float32) =
        let e = MathF.Exp(-damping * dt)
        let j = v0 + x0 * damping
        struct (e * (x0 + j * dt), e * (v0 - j * (damping * dt)))

    /// Critically damped decay toward zero for a 3D offset `x0` and velocity `v0` over `dt` seconds.
    let inline decayVec3 (x0: Vector3) (v0: Vector3) (damping: float32) (dt: float32) : struct (Vector3 * Vector3) =
        let e = MathF.Exp(-damping * dt)
        let j = v0 + x0 * damping
        struct (e * (x0 + j * dt), e * (v0 - j * (damping * dt)))

    /// Critically damped tracking of a scalar `target` from current `(x, v)` over `dt` seconds.
    let inline trackScalar
        (x: float32)
        (v: float32)
        (target: float32)
        (damping: float32)
        (dt: float32)
        : struct (float32 * float32) =
        let struct (dx, nv) = decayScalar (x - target) v damping dt
        struct (target + dx, nv)

    /// Critically damped tracking of a 3D `target` from current `(x, v)` over `dt` seconds.
    let inline trackVec3
        (x: Vector3)
        (v: Vector3)
        (target: Vector3)
        (damping: float32)
        (dt: float32)
        : struct (Vector3 * Vector3) =
        let struct (dx, nv) = decayVec3 (x - target) v damping dt
        struct (target + dx, nv)

    /// Shortest-arc logarithm of a unit quaternion as a 3D rotation vector (axis * angle).
    let toRotationVector (q: Quaternion) : Vector3 =
        let qn = Quaternion.Normalize q
        let qPos = if qn.W < 0.0f then -qn else qn
        let v = Vector3(qPos.X, qPos.Y, qPos.Z)
        let len = v.Length()

        if len < 1e-6f then
            2.0f * v
        else
            let angle = 2.0f * MathF.Atan2(len, qPos.W)
            v * (angle / len)

    /// Exponential map from a 3D rotation vector (axis * angle) to a unit quaternion.
    let fromRotationVector (v: Vector3) : Quaternion =
        let angle = v.Length()

        if angle < 1e-6f then
            Quaternion.Normalize(Quaternion(v * 0.5f, 1.0f))
        else
            let half = angle * 0.5f
            let s = MathF.Sin half / angle
            Quaternion(v * s, MathF.Cos half)
