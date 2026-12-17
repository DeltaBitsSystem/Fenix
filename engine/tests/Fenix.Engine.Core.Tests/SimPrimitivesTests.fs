module Fenix.Engine.Core.Tests.SimPrimitivesTests

open System
open System.Numerics
open Expecto
open Fenix.Engine.Core

let private padded (values: (float32 * float32) list) (padding: float32) =
    let count = values.Length
    let xs = Array.create (Simd.padCount8 count) padding
    let ys = Array.create (Simd.padCount8 count) padding

    values
    |> List.iteri (fun index (x, y) ->
        xs[index] <- x
        ys[index] <- y)

    xs, ys

let private scalarMinDistSq (xs: float32[]) (ys: float32[]) count exclude x y =
    seq {
        for index in 0 .. count - 1 do
            if index <> exclude then
                let dx = xs[index] - x
                let dy = ys[index] - y
                yield dx * dx + dy * dy
    }
    |> Seq.fold min Single.MaxValue

let private rngTests =
    testList
        "Rng"
        [ test "the same seed and stream give the same values" {
              let struct (a, _) = Rng.ofSeed 42UL |> Rng.uniform 0.0 10.0
              let struct (b, _) = Rng.ofSeed 42UL |> Rng.uniform 0.0 10.0
              Expect.equal a b "same seed produces same value"

              let struct (s1, _) = Rng.stream 10UL (Rng.keyOf "pass") |> Rng.intIn 1 100
              let struct (s2, _) = Rng.stream 10UL (Rng.keyOf "pass") |> Rng.intIn 1 100
              Expect.equal s1 s2 "same stream produces same integer"
          }

          test "draws stay in range and threading the state advances the stream" {
              let mutable rng = Rng.ofSeed 7UL
              let seen = Collections.Generic.HashSet<int>()

              for _ in 1..2000 do
                  let struct (value, next) = Rng.intIn -3 3 rng
                  Expect.isTrue (value >= -3 && value <= 3) "inclusive bounds"
                  seen.Add value |> ignore
                  rng <- next

              Expect.equal seen.Count 7 "every value in [-3, 3] appears"
          }

          test "beta, normal and weightedPick behave statistically" {
              let mutable rng = Rng.ofSeed 99UL
              let mutable betaSum = 0.0
              let mutable normalSum = 0.0
              let picks = Array.zeroCreate<int> 3
              let weights = [| 1.0; 0.0; 3.0 |]

              for _ in 1..20000 do
                  let struct (b, r1) = Rng.beta 2.0 6.0 rng
                  let struct (n, r2) = Rng.normal 5.0 2.0 r1
                  let struct (pick, r3) = Rng.weightedPick weights r2
                  betaSum <- betaSum + b
                  normalSum <- normalSum + n
                  picks[pick] <- picks[pick] + 1
                  rng <- r3

              Expect.floatClose { absolute = 0.01; relative = 0.0 } (betaSum / 20000.0) 0.25 "Beta(2, 6) mean"
              Expect.floatClose { absolute = 0.06; relative = 0.0 } (normalSum / 20000.0) 5.0 "Normal mean"
              Expect.equal picks[1] 0 "zero weight is never picked"

              Expect.floatClose
                  { absolute = 0.02; relative = 0.0 }
                  (float picks[2] / 20000.0)
                  0.75
                  "weights are respected"

              Expect.equal (Rng.weightedPick [||] rng |> fun struct (i, _) -> i) 0 "empty picks 0"
          }

          test "sampling does not allocate" {
              let weights = [| 1.0; 2.0; 3.0 |]
              let mutable rng = Rng.ofSeed 1UL
              let mutable sink = 0.0

              let bytes =
                  Allocation.measure 5000 (fun () ->
                      let struct (a, r1) = Rng.uniform 0.0 1.0 rng
                      let struct (b, r2) = Rng.normal 0.0 1.0 r1
                      let struct (c, r3) = Rng.beta 2.0 3.0 r2
                      let struct (d, r4) = Rng.weightedPick weights r3
                      let struct (e, r5) = Rng.bernoulli 0.5 r4
                      sink <- sink + a + b + c + float d + (if e then 1.0 else 0.0)
                      rng <- r5)

              Expect.equal bytes 0L "struct tuples only"
          } ]

let private simdTests =
    testList
        "Simd"
        [ test "minDistSq32 and countWithinRadii32 match scalar expectations" {
              let xs, ys = padded [ 0f, 0f; 3f, 4f; 10f, 0f; 1f, 1f; 2f, 0f ] 0f
              let count = 5

              Expect.floatClose
                  Accuracy.medium
                  (float (Simd.minDistSq32 count xs ys 0 0f 0f))
                  2.0
                  "nearest other is (1,1)"

              let struct (within1, within2, within3) =
                  Simd.countWithinRadii32 count xs ys 0f 0f 1.5f 4.5f 25.0f

              Expect.isTrue within1 "origin is within r1"
              Expect.equal within2 3 "(0,0), (1,1), (2,0) within r2"
              Expect.equal within3 4 "+ (3,4) within r3"
          }

          test "minDistSq32 never writes its inputs and ignores padding" {
              let xs, ys = padded [ 5f, 5f; 6f, 5f; 9f, 9f ] 0f
              let before = Array.copy xs

              for exclude in -1 .. 2 do
                  let expected = scalarMinDistSq xs ys 3 exclude 5f 5f

                  Expect.floatClose
                      Accuracy.medium
                      (float (Simd.minDistSq32 3 xs ys exclude 5f 5f))
                      (float expected)
                      $"exclude {exclude}"

              Expect.equal xs before "inputs untouched"
          }

          test "markPairMasks32 guards its limits and finds close pairs" {
              let xs, ys = padded [ 0f, 0f; 1f, 0f; 50f, 50f; 0.5f, 0.5f ] 1e9f
              let reach = Array.create xs.Length 0.6f
              let masks = Array.zeroCreate<uint64> 4
              Simd.markPairMasks32 4 0f xs ys reach masks
              Expect.equal masks[0] ((1UL <<< 1) ||| (1UL <<< 3)) "0 touches 1 and 3"
              Expect.equal masks[1] (1UL <<< 3) "1 touches 3"
              Expect.equal masks[2] 0UL "2 is alone"

              let big = Array.zeroCreate<float32> 72

              Expect.throwsT<ArgumentException>
                  (fun () -> Simd.markPairMasks32 65 0f big big big (Array.zeroCreate 65))
                  "65 bodies overflow a mask"

              Expect.throwsT<ArgumentException>
                  (fun () -> Simd.markPairMasks32 4 0f [| 0f |] ys reach masks)
                  "unpadded input"
          }

          test "kernels do not allocate" {
              let xs, ys = padded [ for i in 0..21 -> float32 i, float32 (i % 5) ] 0f
              let reach = Array.create xs.Length 1f
              let masks = Array.zeroCreate<uint64> 22
              let mutable sink = 0f

              let bytes =
                  Allocation.measure 2000 (fun () ->
                      sink <- sink + Simd.minDistSq32 22 xs ys 3 4f 1f
                      let struct (_, c2, _) = Simd.countWithinRadii32 22 xs ys 4f 1f 1f 4f 9f
                      sink <- sink + float32 c2
                      Simd.markPairMasks32 22 0.1f xs ys reach masks)

              Expect.equal bytes 0L "no allocation"
          } ]

let private stepTests =
    testList
        "Fixed step, grid and buffers"
        [ test "FixedStepClock reports the steps to run and clamps large deltas" {
              let clock = FixedStepClock.Create(0.025, 0.05)
              let first = clock.Advance 0.10
              Expect.equal first.Steps 2 "clamped to 0.05 -> 2 steps"
              Expect.equal first.FirstStep 0L "starts at step 0"
              Expect.floatClose Accuracy.medium first.Clock.Accumulator 0.0 "exact remainder"

              let second = first.Clock.Advance 0.0375
              Expect.equal (second.FirstStep, second.Steps) (2L, 1) "continues at step 2"
              Expect.floatClose Accuracy.medium second.Clock.Alpha 0.5 "half way into the next step"
          }

          test "FixedStepClock advances without allocating" {
              let mutable clock = FixedStepClock.Create(1.0 / 60.0)
              let mutable total = 0L

              let bytes =
                  Allocation.measure 10000 (fun () ->
                      let advance = clock.Advance(1.0 / 144.0)
                      total <- total + int64 advance.Steps
                      clock <- advance.Clock)

              Expect.equal bytes 0L "no closure, no allocation"
              Expect.equal clock.StepCount total "every step is counted"
          }

          test "SpatialGrid2D queries into spans without allocating" {
              let grid = SpatialGrid2D(-55f, -35f, 55f, 35f, 5f, 32)
              grid.Insert(0, 0f, 0f)
              grid.Insert(1, 2f, 2f)
              grid.Insert(2, 20f, 20f)
              grid.Insert(3, -4f, 1f)
              let results = Array.zeroCreate<int> 8

              let found = grid.QueryRadius(0f, 0f, 3.5f, Span results)
              Expect.equal (results[0 .. found - 1] |> Array.sort) [| 0; 1 |] "within radius 3.5"

              let inRect = grid.QueryRect(-5f, -1f, 1f, 2f, Span results)
              Expect.equal (results[0 .. inRect - 1] |> Array.sort) [| 0; 3 |] "inside the rectangle"

              Expect.equal (grid.QueryRect(-60f, -60f, 60f, 60f, Span(results, 0, 2))) 2 "a full span stops the query"
              Expect.throwsT<ArgumentOutOfRangeException> (fun () -> grid.Insert(32, 0f, 0f)) "ids are bounded"

              let mutable sink = 0

              let bytes =
                  Allocation.measure 2000 (fun () ->
                      sink <- sink + grid.QueryRadius(0f, 0f, 10f, Span results)
                      sink <- sink + grid.QueryRect(-10f, -10f, 10f, 10f, Span results))

              Expect.equal bytes 0L "no visitor closures"
          }

          test "RingBuffer bounds-checks and copies oldest first" {
              let ring = RingBuffer<int>(3)
              Expect.throwsT<InvalidOperationException> (fun () -> ring.Newest |> ignore) "empty"

              for value in [ 10; 20; 30; 40 ] do
                  ring.Push value

              Expect.equal ring.Count 3 "capped at capacity"
              Expect.isTrue ring.IsFull "full"
              Expect.equal ring[0] 20 "oldest is 20"
              Expect.equal ring.Newest 40 "newest is 40"
              Expect.throwsT<ArgumentOutOfRangeException> (fun () -> ring[3] |> ignore) "past the end"
              Expect.throwsT<ArgumentOutOfRangeException> (fun () -> ring[-1] |> ignore) "before the start"

              let copy = Array.zeroCreate<int> 4
              Expect.equal (ring.CopyTo(Span copy)) 3 "three copied"
              Expect.equal copy[0..2] [| 20; 30; 40 |] "oldest first"

              let bytes = Allocation.measure 5000 (fun () -> ring.Push ring.Newest)
              Expect.equal bytes 0L "push does not allocate"
          }

          test "PhaseProfiler records phases without allocating" {
              let profiler = PhaseProfiler(2)

              let bytes =
                  Allocation.measure 1000 (fun () ->
                      let start = profiler.Begin()
                      profiler.End(1, start))

              Expect.equal (profiler.CallCount 1) 1002L "every call recorded, warm-up included"
              Expect.isGreaterThanOrEqual (profiler.TotalMilliseconds 1) 0.0 "non-negative ms"
              Expect.throwsT<ArgumentOutOfRangeException> (fun () -> profiler.End(2, 0L)) "unknown phase"
              Expect.equal bytes 0L "no allocation"
          }

          test "Geometry2D segmentClosestPoint and splines work" {
              let p =
                  Geometry2D.segmentClosestPoint (Vector2(0f, 0f)) (Vector2(10f, 0f)) (Vector2(3f, 5f))

              Expect.floatClose Accuracy.medium (float p.X) 3.0 "clamped X"
              Expect.floatClose Accuracy.medium (float p.Y) 0.0 "clamped Y"

              let mid =
                  Geometry2D.cubicBezier (Vector2(0f, 0f)) (Vector2(0f, 4f)) (Vector2(10f, 4f)) (Vector2(10f, 0f)) 0.5f

              Expect.floatClose Accuracy.medium (float mid.X) 5.0 "bezier midpoint X"
              Expect.floatClose Accuracy.medium (float mid.Y) 3.0 "bezier midpoint Y"

              let through =
                  Geometry2D.catmullRom (Vector2(-1f, 0f)) (Vector2(0f, 0f)) (Vector2(1f, 1f)) (Vector2(2f, 1f)) 1f

              Expect.floatClose Accuracy.medium (float through.Y) 1.0 "Catmull-Rom passes through p2"
          } ]

let tests = testList "SimPrimitives" [ rngTests; simdTests; stepTests ]
