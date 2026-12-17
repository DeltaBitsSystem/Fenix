namespace Fenix.Engine.Core

open System
open System.Numerics

[<Struct>]
type FrustumPlane = { Normal: Vector3; Distance: float32 }

/// Six normalized planes extracted from a row-vector view-projection matrix. WebGPU clip space
/// uses z in [0, w]; the planes are the same for standard and reversed depth. A degenerate plane
/// accepts everything.
[<Struct>]
type Frustum =
    { Left: FrustumPlane
      Right: FrustumPlane
      Bottom: FrustumPlane
      Top: FrustumPlane
      Near: FrustumPlane
      Far: FrustumPlane }

module Frustum =
    let private makePlane (plane: Vector4) =
        let length = Vector3(plane.X, plane.Y, plane.Z).Length()

        if length <= 1e-6f then
            { Normal = Vector3.Zero
              Distance = Single.MaxValue }
        else
            { Normal = Vector3(plane.X, plane.Y, plane.Z) / length
              Distance = plane.W / length }

    let fromViewProjection (matrix: Matrix4x4) =
        let c0 = Vector4(matrix.M11, matrix.M21, matrix.M31, matrix.M41)
        let c1 = Vector4(matrix.M12, matrix.M22, matrix.M32, matrix.M42)
        let c2 = Vector4(matrix.M13, matrix.M23, matrix.M33, matrix.M43)
        let c3 = Vector4(matrix.M14, matrix.M24, matrix.M34, matrix.M44)

        { Left = makePlane (c3 + c0)
          Right = makePlane (c3 - c0)
          Bottom = makePlane (c3 + c1)
          Top = makePlane (c3 - c1)
          Near = makePlane c2
          Far = makePlane (c3 - c2) }

    let inline private outside (plane: FrustumPlane) (center: Vector3) radius =
        Vector3.Dot(plane.Normal, center) + plane.Distance < -radius

    let intersectsSphere (center: Vector3) (radius: float32) (frustum: Frustum) =
        not (
            outside frustum.Left center radius
            || outside frustum.Right center radius
            || outside frustum.Bottom center radius
            || outside frustum.Top center radius
            || outside frustum.Near center radius
            || outside frustum.Far center radius
        )

module SceneCulling =
    /// Conservative world-space sphere. The mesh bounds are measured from the mesh origin, so the
    /// transform position is the sphere center and the largest scale component expands the radius.
    let objectBounds (sceneObject: SceneObject) =
        let scale = sceneObject.Transform.Scale
        let maxScale = max (abs scale.X) (max (abs scale.Y) (abs scale.Z))
        struct (sceneObject.Transform.Position, sceneObject.Mesh.BoundsRadius * maxScale)

    /// Writes the indices of visible objects into `indices` and returns how many. Allocation free;
    /// `indices` needs room for every object.
    let visibleInto (viewProjection: Matrix4x4) (objects: SceneObject[]) (indices: Span<int>) =
        if indices.Length < objects.Length then
            invalidArg (nameof indices) "The index span is shorter than the object array."

        let frustum = Frustum.fromViewProjection viewProjection
        let mutable count = 0

        for index in 0 .. objects.Length - 1 do
            let struct (center, radius) = objectBounds objects[index]

            if Frustum.intersectsSphere center radius frustum then
                indices[count] <- index
                count <- count + 1

        count

    let visibleIndices (viewProjection: Matrix4x4) (objects: SceneObject[]) : int[] =
        let indices = Array.zeroCreate<int> objects.Length
        let count = visibleInto viewProjection objects (Span indices)
        Array.sub indices 0 count
