module Fenix.Engine.Core.Tests.SceneTests

open System
open System.Numerics
open Expecto
open Fenix.Engine.Core

let private closeTo (expected: float32) (actual: float32) = abs (expected - actual) < 1e-4f

let private expectVector (expected: Vector3) (actual: Vector3) =
    Expect.isTrue (closeTo expected.X actual.X) $"X: expected {expected.X}, got {actual.X}"
    Expect.isTrue (closeTo expected.Y actual.Y) $"Y: expected {expected.Y}, got {actual.Y}"
    Expect.isTrue (closeTo expected.Z actual.Z) $"Z: expected {expected.Z}, got {actual.Z}"

let private triangleNormal (mesh: Mesh) (triangle: int) =
    let index offset = int mesh.Indices[triangle * 3 + offset]
    let a = mesh.Vertices[index 0]
    let b = mesh.Vertices[index 1]
    let c = mesh.Vertices[index 2]
    Vector3.Normalize(Vector3.Cross(b.Position - a.Position, c.Position - a.Position)), a.Normal

let tests =
    testList
        "Fenix.Engine.Core"
        [ CullingTests.tests
          FramePlanTests.tests
          SkeletonTests.tests
          SimPrimitivesTests.tests
          test "cube has 24 vertices and 12 triangles" {
              Expect.equal Meshes.cube.Vertices.Length 24 "one quad per face"
              Expect.equal Meshes.cube.Indices.Length 36 "two triangles per face"
          }

          test "cube triangles wind counter-clockwise around their outward normals" {
              for triangle in 0 .. Meshes.cube.Indices.Length / 3 - 1 do
                  let faceNormal, vertexNormal = triangleNormal Meshes.cube triangle
                  Expect.isGreaterThan (Vector3.Dot(faceNormal, vertexNormal)) 0f $"triangle {triangle} faces inward"
          }

          test "ground plane faces up" {
              Expect.equal (Meshes.plane 10f).Vertices.Length 4 "a quad"
              Expect.equal (Meshes.plane 10f).Indices.Length 6 "two triangles"

              for triangle in 0..1 do
                  let faceNormal, vertexNormal = triangleNormal (Meshes.plane 10f) triangle
                  Expect.isGreaterThan (Vector3.Dot(faceNormal, vertexNormal)) 0f $"triangle {triangle} faces down"
          }

          test "transform applies scale, rotation and translation in order" {
              let transform =
                  { Position = Vector3(2f, 3f, 4f)
                    Rotation = Quaternion.CreateFromYawPitchRoll(MathF.PI / 2f, 0f, 0f)
                    Scale = Vector3(2f, 2f, 2f) }

              // Unit X scales to 2, yaws to -Z, then translates.
              expectVector (Vector3(2f, 3f, 2f)) (Vector3.Transform(Vector3.UnitX, transform.Matrix))
          }

          test "camera target projects to the center of the viewport" {
              let camera = Camera.Default

              let clip =
                  Vector4.Transform(Vector4(camera.Target, 1f), camera.ViewProjection(16f / 9f))

              let ndcX = clip.X / clip.W
              let ndcY = clip.Y / clip.W
              Expect.isTrue (closeTo 0f ndcX) $"expected centered X, got {ndcX}"
              Expect.isTrue (closeTo 0f ndcY) $"expected centered Y, got {ndcY}"
              Expect.isGreaterThan clip.W 0f "target must be in front of the camera"
          }

          test "row-vector translation becomes a column in the GPU matrix" {
              let gpu = Math.toGpuMatrix (Matrix4x4.CreateTranslation(1f, 2f, 3f))
              Expect.isTrue (closeTo 1f gpu.M14) "translation X belongs to the first row, fourth column"
              Expect.isTrue (closeTo 2f gpu.M24) "translation Y belongs to the second row, fourth column"
              Expect.isTrue (closeTo 3f gpu.M34) "translation Z belongs to the third row, fourth column"
              Expect.isTrue (closeTo 1f gpu.M44) "homogeneous row keeps one"
          }

          test "column-major upload puts translation in the fourth column" {
              let data = Array.zeroCreate<float32> 16
              let gpu = Math.toGpuMatrix (Matrix4x4.CreateTranslation(1f, 2f, 3f))
              Math.writeColumnMajor data 0 gpu
              Expect.isTrue (closeTo 1f data[12]) $"data[12] = {data[12]}"
              Expect.isTrue (closeTo 2f data[13]) $"data[13] = {data[13]}"
              Expect.isTrue (closeTo 3f data[14]) $"data[14] = {data[14]}"
              Expect.isTrue (closeTo 1f data[15]) $"data[15] = {data[15]}"
              Expect.isTrue (closeTo 1f data[0]) $"data[0] = {data[0]}"
              Expect.isTrue (closeTo 1f data[5]) $"data[5] = {data[5]}"
              Expect.isTrue (closeTo 1f data[10]) $"data[10] = {data[10]}"
          } ]

[<EntryPoint>]
let main argv =
    runTestsWithCLIArgs [| CLIArguments.Sequenced |] argv tests
