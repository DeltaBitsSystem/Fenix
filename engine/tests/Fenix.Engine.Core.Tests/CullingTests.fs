module Fenix.Engine.Core.Tests.CullingTests

open System
open System.Numerics
open Expecto
open Fenix.Engine.Core

let private material = Material.Diffuse(Vector3(0.8f, 0.7f, 0.6f))

let private camera =
    { Camera.Default with
        Position = Vector3(0f, 0f, 10f)
        Target = Vector3.Zero
        Up = Vector3.UnitY
        FieldOfView = Math.radians 60f
        NearPlane = 0.1f
        FarPlane = 100f }

let private objectAt (position: Vector3) (scale: Vector3) =
    { Mesh = Meshes.cube
      Transform =
        { Position = position
          Rotation = Quaternion.Identity
          Scale = scale }
      Material = material }

let private visibleAt (position: Vector3) (scale: Vector3) =
    let objects = [| objectAt position scale |]

    SceneCulling.visibleIndices (camera.ViewProjection 1f) objects |> Array.length = 1

let tests =
    testList
        "Culling"
        [ test "an object in front of the camera is visible" {
              Expect.isTrue (visibleAt Vector3.Zero Vector3.One) "object at the target"
          }

          test "an object behind the camera is culled" {
              Expect.isFalse (visibleAt (Vector3(0f, 0f, 20f)) Vector3.One) "object behind"
          }

          test "an object outside the side planes is culled" {
              Expect.isFalse (visibleAt (Vector3(50f, 0f, 0f)) Vector3.One) "object far to the side"
          }

          test "an object beyond the far plane is culled" {
              Expect.isFalse (visibleAt (Vector3(0f, 0f, -200f)) Vector3.One) "object beyond far"
          }

          test "a sphere that crosses the frustum plane stays visible" {
              Expect.isTrue (visibleAt (Vector3(50f, 0f, 0f)) (Vector3(100f))) "large sphere crosses the side"
          }

          test "the culler keeps only visible indices" {
              let objects =
                  [| objectAt Vector3.Zero Vector3.One
                     objectAt (Vector3(0f, 0f, 20f)) Vector3.One
                     objectAt (Vector3(0f, 0f, -200f)) Vector3.One |]

              let indices = SceneCulling.visibleIndices (camera.ViewProjection 1f) objects
              Expect.sequenceEqual indices [| 0 |] "only the object in front"
          }

          test "object bounds follow the transform position and largest scale" {
              let object = objectAt (Vector3(2f, 3f, 4f)) (Vector3(2f, 3f, 1f))
              let center, radius = SceneCulling.objectBounds object

              Expect.equal center (Vector3(2f, 3f, 4f)) "center is the transform position"
              Expect.isTrue (abs (radius - Meshes.cube.BoundsRadius * 3f) < 1e-3f) $"radius was {radius}"
          } ]
