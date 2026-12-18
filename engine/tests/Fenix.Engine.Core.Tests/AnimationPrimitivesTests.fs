module Fenix.Engine.Core.Tests.AnimationPrimitivesTests

open System
open System.Numerics
open Expecto
open Fenix.Engine.Core

[<Tests>]
let tests =
    testList
        "AnimationPrimitives"
        [ test "SpringDamper converges smoothly to target with zero allocations" {
              let damping = SpringDamper.halfLifeToDamping 0.12f
              let mutable x = 2.5f
              let mutable v = -1.0f

              for _ in 1..60 do
                  let struct (nx, nv) = SpringDamper.trackScalar x v 0.0f damping (1.0f / 60.0f)
                  x <- nx
                  v <- nv

              Expect.isLessThan (abs x) 0.01f "should converge near zero within 1s"

              let mutable vx = Vector3(1.0f, -2.0f, 0.5f)
              let mutable vv = Vector3.Zero
              let target = Vector3(0.0f, 1.0f, 0.0f)

              let bytes =
                  Allocation.measure 1000 (fun () ->
                      let struct (nx, nv) = SpringDamper.trackVec3 vx vv target damping 0.016f
                      vx <- nx
                      vv <- nv)

              Expect.equal bytes 0L "SpringDamper tracking must allocate zero bytes"
          }

          test "SpringDamper rotation vector roundtrips unit quaternions" {
              let q = Quaternion.CreateFromYawPitchRoll(0.7f, -0.35f, 0.22f)
              let rv = SpringDamper.toRotationVector q
              let rt = SpringDamper.fromRotationVector rv
              let dot = abs (Quaternion.Dot(q, rt))
              Expect.isGreaterThan dot 0.9999f "exp/log rotation vector should roundtrip quaternion"
          }

          test "MotionFeatureIndex search matches brute-force L2 and allocates zero bytes" {
              let rng = Random 42
              let frames = 512
              let dims = 27

              let values =
                  Array.init (frames * dims) (fun _ -> float32 (rng.NextDouble() * 4.0 - 2.0))

              let candidates = [| 0..2 .. frames - 1 |]
              let index = MotionFeatureIndex.create dims values candidates 16 4

              let query = Array.zeroCreate<float32> index.PaddedStride
              let mask = Array.zeroCreate<float32> index.PaddedStride

              for d = 0 to dims - 1 do
                  query[d] <- float32 (rng.NextDouble() * 4.0 - 2.0)
                  mask[d] <- if d % 5 = 0 then 0.0f else float32 (0.5 + rng.NextDouble())

              let mutable expectedBest = -1
              let mutable expectedCost = Single.PositiveInfinity

              for frame in candidates do
                  let mutable c = 0.0f
                  let row = frame * dims

                  for d = 0 to dims - 1 do
                      let delta = query[d] - values[row + d]
                      c <- c + mask[d] * delta * delta

                  if c < expectedCost then
                      expectedCost <- c
                      expectedBest <- frame

              let struct (actualBest, actualCost) =
                  MotionFeatureIndex.search index query mask Single.PositiveInfinity

              Expect.equal actualBest expectedBest "SIMD AABB search must match brute-force best frame"
              Expect.floatClose Accuracy.medium (float actualCost) (float expectedCost) "cost must match brute-force"

              let bytes =
                  Allocation.measure 500 (fun () ->
                      MotionFeatureIndex.search index query mask Single.PositiveInfinity |> ignore)

              Expect.equal bytes 0L "MotionFeatureIndex.search must allocate zero bytes"
          } ]
