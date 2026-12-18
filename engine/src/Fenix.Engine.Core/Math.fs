namespace Fenix.Engine.Core

open System
open System.Numerics

/// Small, explicit math helpers. The engine uses System.Numerics types directly so
/// there is one vector/matrix vocabulary across gameplay, rendering and tools.
[<RequireQualifiedAccess>]
module Math =
    let inline radians (degrees: float32) = degrees * MathF.PI / 180f

    let clamp01 (value: float32) = max 0f (min 1f value)

    let smoothstep (edge0: float32) (edge1: float32) (value: float32) =
        if edge0 = edge1 then
            0f
        else
            let t = clamp01 ((value - edge0) / (edge1 - edge0))
            t * t * (3f - 2f * t)

    /// Column-vector equivalent of a System.Numerics row-vector matrix, for CPU math that mirrors a
    /// shader. Uploads do not need it: see `writeGpu`.
    let toGpuMatrix (matrix: Matrix4x4) = Matrix4x4.Transpose matrix

    /// Writes a System.Numerics row-vector matrix into a WGSL `mat4x4<f32>` slot. Its rows in order
    /// are exactly the column-major layout of the transposed (column-vector) matrix, so no transpose
    /// is computed and nothing is allocated.
    let writeGpu (data: float32[]) (offset: int) (matrix: Matrix4x4) =
        data[offset] <- matrix.M11
        data[offset + 1] <- matrix.M12
        data[offset + 2] <- matrix.M13
        data[offset + 3] <- matrix.M14
        data[offset + 4] <- matrix.M21
        data[offset + 5] <- matrix.M22
        data[offset + 6] <- matrix.M23
        data[offset + 7] <- matrix.M24
        data[offset + 8] <- matrix.M31
        data[offset + 9] <- matrix.M32
        data[offset + 10] <- matrix.M33
        data[offset + 11] <- matrix.M34
        data[offset + 12] <- matrix.M41
        data[offset + 13] <- matrix.M42
        data[offset + 14] <- matrix.M43
        data[offset + 15] <- matrix.M44

    let upperLeft3x3Rows (matrix: Matrix4x4) =
        [| matrix.M11
           matrix.M12
           matrix.M13
           matrix.M21
           matrix.M22
           matrix.M23
           matrix.M31
           matrix.M32
           matrix.M33 |]

    /// Normal transform for the column-vector convention used by WGSL:
    /// the model matrix the shader receives is the transpose of the System.Numerics
    /// matrix, so its inverse-transpose is simply the inverse upper-left block.
    let normalMatrix (model: Matrix4x4) =
        let mutable inverse = Matrix4x4.Identity

        if Matrix4x4.Invert(model, &inverse) then
            inverse
        else
            Matrix4x4.Identity

/// Projection helpers shared by every renderer.
[<RequireQualifiedAccess>]
module Projection =
    /// Maps clip depth z to w - z, so NDC depth runs 1 at the near plane to 0 at the far plane.
    /// Float depth is densest near 0, which cancels perspective crowding: precision stays nearly
    /// constant with distance. Pair it with a cleared-to-0 depth buffer and a `Greater` compare.
    let reverseDepth =
        Matrix4x4(1f, 0f, 0f, 0f, 0f, 1f, 0f, 0f, 0f, 0f, -1f, 0f, 0f, 0f, 1f, 1f)

    let reversed (projection: Matrix4x4) =
        Matrix4x4.Multiply(projection, reverseDepth)
