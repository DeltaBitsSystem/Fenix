namespace Fenix.Engine.Core

open System
open System.Numerics

[<Struct>]
type FrustumPlane = { Normal: Vector3; Distance: float32 }

/// Six normalized planes extracted from a row-vector view-projection matrix.
/// WebGPU clip space uses z in [0, w], so the near plane is the third column.
type Frustum = { Planes: FrustumPlane[] }

module Frustum =
    let private makePlane (plane: Vector4) =
        let length = Vector3(plane.X, plane.Y, plane.Z).Length()

        if length <= 1e-6f then
            None
        else
            Some
                { Normal = Vector3(plane.X, plane.Y, plane.Z) / length
                  Distance = plane.W / length }

    let fromViewProjection (matrix: Matrix4x4) =
        let c0 = Vector4(matrix.M11, matrix.M21, matrix.M31, matrix.M41)
        let c1 = Vector4(matrix.M12, matrix.M22, matrix.M32, matrix.M42)
        let c2 = Vector4(matrix.M13, matrix.M23, matrix.M33, matrix.M43)
        let c3 = Vector4(matrix.M14, matrix.M24, matrix.M34, matrix.M44)

        let planes =
            [| c3 + c0; c3 - c0; c3 + c1; c3 - c1; c2; c3 - c2 |] |> Array.choose makePlane

        { Planes = planes }

    let intersectsSphere (center: Vector3) (radius: float32) (frustum: Frustum) =
        frustum.Planes
        |> Array.forall (fun plane -> Vector3.Dot(plane.Normal, center) + plane.Distance >= -radius)

module SceneCulling =
    /// Conservative world-space sphere. The mesh bounds are measured from the
    /// mesh origin, so the transform position is the sphere center and the
    /// largest scale component expands the radius.
    let objectBounds (sceneObject: SceneObject) =
        let scale = sceneObject.Transform.Scale

        let maxScale = max (abs scale.X) (max (abs scale.Y) (abs scale.Z))

        sceneObject.Transform.Position, sceneObject.Mesh.BoundsRadius * maxScale

    let visibleIndices (viewProjection: Matrix4x4) (objects: SceneObject[]) : int[] =
        let frustum = Frustum.fromViewProjection viewProjection

        [| for index in 0 .. objects.Length - 1 do
               let center, radius = objectBounds objects[index]

               if Frustum.intersectsSphere center radius frustum then
                   yield index |]
