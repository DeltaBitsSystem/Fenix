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
          ProjectionTests.tests
          SkeletonTests.tests
          AnimationPrimitivesTests.tests
          SimPrimitivesTests.tests
          AssetTests.tests
          ClothTests.tests
          MeshSimplifierTests.tests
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

          test "GPU upload puts a row-vector translation in the fourth column" {
              let data = Array.zeroCreate<float32> 20
              Math.writeGpu data 2 (Matrix4x4.CreateTranslation(1f, 2f, 3f))
              let data = data[2..17]
              Expect.isTrue (closeTo 1f data[12]) $"data[12] = {data[12]}"
              Expect.isTrue (closeTo 2f data[13]) $"data[13] = {data[13]}"
              Expect.isTrue (closeTo 3f data[14]) $"data[14] = {data[14]}"
              Expect.isTrue (closeTo 1f data[15]) $"data[15] = {data[15]}"
              Expect.isTrue (closeTo 1f data[0]) $"data[0] = {data[0]}"
              Expect.isTrue (closeTo 1f data[5]) $"data[5] = {data[5]}"
              Expect.isTrue (closeTo 1f data[10]) $"data[10] = {data[10]}"
          }

          test "GPU upload matches the column-major layout of the transposed matrix" {
              let matrix =
                  Matrix4x4.CreateLookAt(Vector3(3f, 4f, 5f), Vector3.Zero, Vector3.UnitY)
                  * Matrix4x4.CreatePerspectiveFieldOfView(1f, 1.5f, 0.1f, 100f)

              let data = Array.zeroCreate<float32> 16
              Math.writeGpu data 0 matrix
              let column = Math.toGpuMatrix matrix

              let expected =
                  [| column.M11
                     column.M21
                     column.M31
                     column.M41
                     column.M12
                     column.M22
                     column.M32
                     column.M42
                     column.M13
                     column.M23
                     column.M33
                     column.M43
                     column.M14
                     column.M24
                     column.M34
                     column.M44 |]

              Expect.equal data expected "rows of the row-vector matrix are columns of the GPU matrix"
          }

          test "Halton jitter spans [-0.5, 0.5], repeats cleanly and shifts clip space without altering depth" {
              let offsets = [ for i in 0L .. 15L -> TemporalJitter.offset 16 i ]

              for j in offsets do
                  Expect.isGreaterThanOrEqual j.X -0.5f "x >= -0.5"
                  Expect.isLessThanOrEqual j.X 0.5f "x <= 0.5"
                  Expect.isGreaterThanOrEqual j.Y -0.5f "y >= -0.5"
                  Expect.isLessThanOrEqual j.Y 0.5f "y <= 0.5"

              Expect.equal (offsets |> List.distinct |> List.length) 16 "every phase in the cycle is distinct"
              Expect.equal (TemporalJitter.offset 16 16L) offsets[0] "cycle wraps cleanly"
              Expect.equal (TemporalJitter.offset 16 -1L) offsets[15] "negative index wraps safely"

              let vp =
                  Matrix4x4.CreateLookAt(Vector3(0f, 2f, 5f), Vector3.Zero, Vector3.UnitY)
                  * Projection.reversed (Matrix4x4.CreatePerspectiveFieldOfView(1f, 1.5f, 0.1f, 100f))

              let jitter = Vector2(0.25f, -0.5f)
              let jittered = TemporalJitter.apply vp jitter 200 100
              let p = Vector4(1f, 0.5f, -2f, 1f)
              let raw = Vector4.Transform(p, vp)
              let shifted = Vector4.Transform(p, jittered)
              Expect.isTrue (closeTo raw.W shifted.W) "w is unchanged"
              Expect.isTrue (closeTo raw.Z shifted.Z) "depth z is unchanged"
              Expect.isTrue (closeTo (shifted.X / shifted.W - raw.X / raw.W) (2f * 0.25f / 200f)) "exact NDC x shift"
              Expect.isTrue (closeTo (shifted.Y / shifted.W - raw.Y / raw.W) (-2f * -0.5f / 100f)) "exact NDC y shift"
          }

          test "camera cut detection triggers on teleports or sharp turns and stays quiet during pans" {
              Expect.isFalse
                  (TemporalJitter.isCameraCut Vector3.Zero (Vector3(0.5f, 0f, 0f)) Vector3.UnitZ Vector3.UnitZ 5f 0.5f)
                  "smooth pan is not a cut"

              Expect.isTrue
                  (TemporalJitter.isCameraCut Vector3.Zero (Vector3(10f, 0f, 0f)) Vector3.UnitZ Vector3.UnitZ 5f 0.5f)
                  "teleport is a cut"

              Expect.isTrue
                  (TemporalJitter.isCameraCut Vector3.Zero Vector3.Zero Vector3.UnitZ -Vector3.UnitZ 5f 0.5f)
                  "180-degree snap is a cut"
          }

          test "dynamic resolution drops immediately over budget, settles before rising and snaps to even pixels" {
              let settings =
                  { DynamicResolution.forBudget 10.0f 0.6f 1.25f with
                      SettleFrames = 3 }

              Expect.isOk (DynamicResolution.validate settings) "default budget settings validate"

              let s0 = DynamicResolution.init settings 1.0f
              let s1 = DynamicResolution.step settings (ValueSome 16.0) s0
              Expect.isLessThan s1.Scale s0.Scale "over-budget GPU time drops scale immediately"
              Expect.equal s1.CalmFrames 0 "drop resets calm counter"

              // Inside deadband [8.2, 10.0] ms: holds steady without oscillating.
              let steady = DynamicResolution.step settings (ValueSome 9.0) s1
              Expect.equal steady.Scale s1.Scale "deadband holds scale steady"

              // Sustained headroom rises only after SettleFrames consecutive calm frames.
              let c1 = DynamicResolution.step settings (ValueSome 5.0) steady
              let c2 = DynamicResolution.step settings (ValueSome 5.0) c1
              Expect.equal c2.Scale steady.Scale "does not climb before settle count"
              let c3 = DynamicResolution.step settings (ValueSome 5.0) c2
              Expect.isGreaterThan c3.Scale steady.Scale "climbs once settled under headroom"

              let struct (w, h) = DynamicResolution.dimensions 0.73f 1920 1080
              Expect.equal (w % 2) 0 "even width"
              Expect.equal (h % 2) 0 "even height"
              Expect.isGreaterThanOrEqual w 2 "minimum width"
          } ]

[<EntryPoint>]
let main argv =
    runTestsWithCLIArgs [| CLIArguments.Sequenced |] argv tests
