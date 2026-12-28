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

          test "markPairMasks32Active matches scalar across all width tiers (5, 13, 22, 30)" {
              let rng = Random 12345

              for count in [ 5; 13; 22; 30 ] do
                  let paddedCount = Simd.padCount8 count
                  let xs = Array.create paddedCount 1e9f
                  let ys = Array.create paddedCount 1e9f
                  let reach = Array.zeroCreate<float32> paddedCount
                  let margin = 0.051f

                  for i = 0 to count - 1 do
                      xs[i] <- float32 (rng.NextDouble() * 20.0 - 10.0)
                      ys[i] <- float32 (rng.NextDouble() * 20.0 - 10.0)
                      reach[i] <- float32 (1.0 + rng.NextDouble() * 2.5)

                  let actual = Array.zeroCreate<uint64> count

                  let struct (outer, active) =
                      Simd.markPairMasks32Active count margin xs ys reach actual

                  let mutable expOuter = 0UL
                  let mutable expActive = 0UL

                  for a = 0 to count - 1 do
                      let mutable row = 0UL

                      for b = a + 1 to count - 1 do
                          let dx = xs[b] - xs[a]
                          let dy = ys[b] - ys[a]
                          let bound = reach[a] + margin + reach[b]

                          if dx * dx + dy * dy <= bound * bound then
                              row <- row ||| (1UL <<< b)

                      Expect.equal actual[a] row $"row {a} for count={count}"

                      if row <> 0UL then
                          let bit = 1UL <<< a
                          expOuter <- expOuter ||| bit
                          expActive <- expActive ||| bit ||| row

                  Expect.equal outer expOuter $"outer mask for count={count}"
                  Expect.equal active expActive $"active mask for count={count}"
          }

          test "solveBoundedSteering64 and integrateKinematics2D64 match scalar bit-for-bit" {
              let rng = Random 777
              let count = 22
              let padded = Simd.padCount8 count
              let posX = Array.zeroCreate<float> padded
              let posY = Array.zeroCreate<float> padded
              let posZ = Array.zeroCreate<float> padded
              let velX = Array.zeroCreate<float> padded
              let velY = Array.zeroCreate<float> padded
              let velZ = Array.zeroCreate<float> padded
              let targetX = Array.zeroCreate<float> padded
              let targetY = Array.zeroCreate<float> padded
              let tau = Array.create padded 1.0
              let grip = Array.create padded 8.0
              let commit = Array.create padded 1.0
              let bodyReach = Array.create padded 1.2
              let fullReach = Array.create padded 2.8

              for i = 0 to count - 1 do
                  posX[i] <- rng.NextDouble() * 40.0 - 20.0
                  posY[i] <- rng.NextDouble() * 30.0 - 15.0
                  posZ[i] <- if i % 7 = 0 then 0.4 else 0.0

                  velX[i] <-
                      if i = 0 then 0.0
                      elif i = 1 then 1e-4
                      else rng.NextDouble() * 14.0 - 7.0

                  velY[i] <-
                      if i = 0 then 0.0
                      elif i = 1 then -1e-4
                      else rng.NextDouble() * 14.0 - 7.0

                  velZ[i] <- if i % 7 = 0 then 1.5 else 0.0
                  targetX[i] <- if i = 2 then velX[i] else rng.NextDouble() * 14.0 - 7.0
                  targetY[i] <- if i = 2 then velY[i] else rng.NextDouble() * 14.0 - 7.0
                  tau[i] <- 0.8 + rng.NextDouble() * 0.7
                  grip[i] <- 5.0 + rng.NextDouble() * 5.0
                  commit[i] <- if i % 5 = 0 then 0.4 else 1.0

              let accX = Array.zeroCreate<float> padded
              let accY = Array.zeroCreate<float> padded
              let travel = Array.zeroCreate<float> padded
              let rc32 = Array.zeroCreate<float32> padded
              let dt = 0.025
              let stepAccel = 3.2
              let brakeTauShare = 0.6
              let brakeStepShare = 0.5
              let ballX, ballY, ballZ, ballBase = 1.5, -2.0, 0.11, 2.5

              let mask =
                  Simd.solveBoundedSteering64
                      count
                      dt
                      dt
                      stepAccel
                      brakeTauShare
                      brakeStepShare
                      ballX
                      ballY
                      ballZ
                      ballBase
                      posX
                      posY
                      posZ
                      velX
                      velY
                      velZ
                      targetX
                      targetY
                      tau
                      grip
                      commit
                      bodyReach
                      fullReach
                      accX
                      accY
                      travel
                      rc32

              let mutable expMask = 0UL

              for i = 0 to count - 1 do
                  let vx, vy = velX[i], velY[i]
                  let tx, ty = targetX[i], targetY[i]
                  let c = commit[i]
                  let g = grip[i] * c
                  let t = tau[i]
                  let speed = sqrt (vx * vx + vy * vy)
                  let dx, dy = tx - vx, ty - vy
                  let brakeTau = t * brakeTauShare
                  let step = stepAccel * c
                  let brakeStep = g * brakeStepShare

                  let eax, eay, eLen =
                      if speed < 1e-3 then
                          let mag = sqrt (dx * dx + dy * dy)
                          let lowAcc = min (min (max (mag / t) step * c) g) (mag / dt)
                          let factor = if mag > 1e-9 then lowAcc / mag else 0.0
                          dx * factor, dy * factor, (if mag > 1e-9 then lowAcc else 0.0)
                      else
                          let ux, uy = vx / speed, vy / speed
                          let along = dx * ux + dy * uy
                          let acrossX, acrossY = dx - along * ux, dy - along * uy
                          let across = sqrt (acrossX * acrossX + acrossY * acrossY)

                          let alongWanted =
                              if along >= 0.0 then
                                  min (max (along / t) step * c) (along / dt)
                              else
                                  max -g (max (min (along / brakeTau) -brakeStep) (along / dt))

                          let acrossWanted = min g (min (max (across / brakeTau) brakeStep) (across / dt))
                          let total = sqrt (alongWanted * alongWanted + acrossWanted * acrossWanted)
                          let share = if total > g then g / total else 1.0
                          let alongAcc = alongWanted * share
                          let acrossAcc = acrossWanted * share
                          let acrossFactor = if across > 1e-9 then acrossAcc / across else 0.0
                          alongAcc * ux + acrossX * acrossFactor, alongAcc * uy + acrossY * acrossFactor, total * share

                  let eTravel = speed * dt + 0.5 * eLen * dt * dt

                  Expect.equal
                      (BitConverter.DoubleToInt64Bits accX[i])
                      (BitConverter.DoubleToInt64Bits eax)
                      $"accX[{i}]"

                  Expect.equal
                      (BitConverter.DoubleToInt64Bits accY[i])
                      (BitConverter.DoubleToInt64Bits eay)
                      $"accY[{i}]"

                  Expect.equal
                      (BitConverter.DoubleToInt64Bits travel[i])
                      (BitConverter.DoubleToInt64Bits eTravel)
                      $"travel[{i}]"

                  Expect.equal rc32[i] (float32 (bodyReach[i] + eTravel)) $"rc32[{i}]"

                  let dxB, dyB, dzB = ballX - posX[i], ballY - posY[i], ballZ - posZ[i]
                  let bnd = fullReach[i] + ballBase + eTravel + abs velZ[i] * dt

                  if dxB * dxB + dyB * dyB + dzB * dzB <= bnd * bnd then
                      expMask <- expMask ||| (1UL <<< i)

              Expect.equal mask expMask "ball candidate mask matches scalar"

              let outX = Array.zeroCreate<float> padded
              let outY = Array.zeroCreate<float> padded
              let outVx = Array.zeroCreate<float> padded
              let outVy = Array.zeroCreate<float> padded
              let outTr = Array.zeroCreate<float> padded
              let outSp = Array.zeroCreate<float> padded

              Simd.integrateKinematics2D64
                  count
                  dt
                  52.5
                  34.0
                  posX
                  posY
                  velX
                  velY
                  accX
                  accY
                  outX
                  outY
                  outVx
                  outVy
                  outTr
                  outSp

              for i = 0 to count - 1 do
                  let sx = max -52.5 (min 52.5 (posX[i] + velX[i] * dt + 0.5 * accX[i] * dt * dt))
                  let sy = max -34.0 (min 34.0 (posY[i] + velY[i] * dt + 0.5 * accY[i] * dt * dt))
                  let svx = velX[i] + accX[i] * dt
                  let svy = velY[i] + accY[i] * dt
                  let dxT, dyT = sx - posX[i], sy - posY[i]
                  Expect.equal (BitConverter.DoubleToInt64Bits outX[i]) (BitConverter.DoubleToInt64Bits sx) $"outX[{i}]"
                  Expect.equal (BitConverter.DoubleToInt64Bits outY[i]) (BitConverter.DoubleToInt64Bits sy) $"outY[{i}]"

                  Expect.equal
                      (BitConverter.DoubleToInt64Bits outVx[i])
                      (BitConverter.DoubleToInt64Bits svx)
                      $"outVx[{i}]"

                  Expect.equal
                      (BitConverter.DoubleToInt64Bits outVy[i])
                      (BitConverter.DoubleToInt64Bits svy)
                      $"outVy[{i}]"

                  Expect.equal
                      (BitConverter.DoubleToInt64Bits outTr[i])
                      (BitConverter.DoubleToInt64Bits(sqrt (dxT * dxT + dyT * dyT)))
                      $"outTr[{i}]"

                  Expect.equal
                      (BitConverter.DoubleToInt64Bits outSp[i])
                      (BitConverter.DoubleToInt64Bits(sqrt (svx * svx + svy * svy)))
                      $"outSp[{i}]"
          }

          test "minDistSqPairBatch32, distSqAndNearest32, maskLessThan32 and anyPointNearSegment64 match scalar" {
              let rng = Random 9001

              for tmCount, oppCount in [ 0, 0; 1, 5; 7, 11; 11, 11; 16, 14 ] do
                  let tmX = Array.create 16 1e9f
                  let tmY = Array.create 16 1e9f
                  let oppX = Array.create 16 1e9f
                  let oppY = Array.create 16 1e9f

                  for i = 0 to tmCount - 1 do
                      tmX[i] <- float32 (rng.NextDouble() * 80.0 - 40.0)
                      tmY[i] <- float32 (rng.NextDouble() * 60.0 - 30.0)

                  for i = 0 to oppCount - 1 do
                      oppX[i] <- float32 (rng.NextDouble() * 80.0 - 40.0)
                      oppY[i] <- float32 (rng.NextDouble() * 60.0 - 30.0)

                  let candCount = 10
                  let candX = Array.init candCount (fun _ -> float32 (rng.NextDouble() * 80.0 - 40.0))
                  let candY = Array.init candCount (fun _ -> float32 (rng.NextDouble() * 60.0 - 30.0))
                  let outTm = Array.zeroCreate<float32> candCount
                  let outOpp = Array.zeroCreate<float32> candCount
                  let excl = if tmCount > 0 then tmCount / 2 else -1

                  Simd.minDistSqPairBatch32 tmCount tmX tmY excl oppCount oppX oppY candCount candX candY outTm outOpp

                  for k = 0 to candCount - 1 do
                      let expTm = scalarMinDistSq tmX tmY tmCount excl candX[k] candY[k]
                      let expOpp = scalarMinDistSq oppX oppY oppCount -1 candX[k] candY[k]
                      Expect.equal outTm[k] expTm $"batch tm k={k} ({tmCount},{oppCount})"
                      Expect.equal outOpp[k] expOpp $"batch opp k={k} ({tmCount},{oppCount})"

                  let distBuf = Array.create 16 Single.MaxValue
                  let nearest = Simd.distSqAndNearest32 tmCount tmX tmY excl candX[0] candY[0] distBuf
                  let mutable expNear = -1
                  let mutable expSq = Single.MaxValue

                  for i = 0 to tmCount - 1 do
                      if i <> excl then
                          let dx = candX[0] - tmX[i]
                          let dy = candY[0] - tmY[i]
                          let d2 = dx * dx + dy * dy

                          if d2 < expSq then
                              expSq <- d2
                              expNear <- i

                  Expect.equal nearest expNear $"nearest ({tmCount})"

                  if tmCount > 0 then
                      let bound = expSq + 25.0f
                      let mask = Simd.maskLessThan32 tmCount distBuf bound
                      let mutable expMask = 0u

                      for i = 0 to tmCount - 1 do
                          if i <> excl then
                              let dx = candX[0] - tmX[i]
                              let dy = candY[0] - tmY[i]

                              if dx * dx + dy * dy < bound then
                                  expMask <- expMask ||| (1u <<< i)

                      Expect.equal mask expMask $"maskLessThan32 ({tmCount})"

              let pCount = 11

              let px =
                  Array.init 16 (fun i -> if i < pCount then rng.NextDouble() * 40.0 - 20.0 else 1e9)

              let py =
                  Array.init 16 (fun i -> if i < pCount then rng.NextDouble() * 30.0 - 15.0 else 1e9)

              for _ = 1 to 100 do
                  let ax, ay = rng.NextDouble() * 30.0 - 15.0, rng.NextDouble() * 20.0 - 10.0
                  let bx, by = rng.NextDouble() * 30.0 - 15.0, rng.NextDouble() * 20.0 - 10.0
                  let dx, dy = bx - ax, by - ay
                  let len2 = dx * dx + dy * dy

                  if len2 >= 4.0 then
                      let actual = Simd.anyPointNearSegment64 pCount px py ax ay dx dy len2 0.12 0.90 2.56
                      let mutable expected = false

                      for i = 0 to pCount - 1 do
                          let ox, oy = px[i] - ax, py[i] - ay
                          let t = (ox * dx + oy * dy) / len2

                          if t > 0.12 && t < 0.90 then
                              let ex, ey = ox - t * dx, oy - t * dy

                              if ex * ex + ey * ey <= 2.56 then
                                  expected <- true

                      Expect.equal actual expected "anyPointNearSegment64 matches scalar"
          }

          test
              "minDistPairBatch32To64, anyPointNearSegmentsFromOrigin64, blend3ClampedInterleaved2D64 and firstStepWithinReach64 match scalar" {
              let rng = Random 1337

              for tmCount, oppCount, candCount in [ 0, 0, 5; 1, 5, 8; 7, 11, 10; 11, 11, 10; 16, 14, 16 ] do
                  let tmX = Array.create 16 1e9f
                  let tmY = Array.create 16 1e9f
                  let oppX = Array.create 16 1e9f
                  let oppY = Array.create 16 1e9f

                  for i = 0 to tmCount - 1 do
                      tmX[i] <- float32 (rng.NextDouble() * 80.0 - 40.0)
                      tmY[i] <- float32 (rng.NextDouble() * 60.0 - 30.0)

                  for i = 0 to oppCount - 1 do
                      oppX[i] <- float32 (rng.NextDouble() * 80.0 - 40.0)
                      oppY[i] <- float32 (rng.NextDouble() * 60.0 - 30.0)

                  let candX = Array.create 16 0f
                  let candY = Array.create 16 0f

                  for k = 0 to candCount - 1 do
                      candX[k] <- float32 (rng.NextDouble() * 80.0 - 40.0)
                      candY[k] <- float32 (rng.NextDouble() * 60.0 - 30.0)

                  let outTmSq = Array.zeroCreate<float32> 16
                  let outOppSq = Array.zeroCreate<float32> 16
                  let outTmDist = Array.zeroCreate<float> 16
                  let outOppDist = Array.zeroCreate<float> 16
                  let excl = if tmCount > 0 then tmCount / 2 else -1

                  Simd.minDistSqPairBatch32
                      tmCount
                      tmX
                      tmY
                      excl
                      oppCount
                      oppX
                      oppY
                      candCount
                      candX
                      candY
                      outTmSq
                      outOppSq

                  Simd.minDistPairBatch32To64
                      tmCount
                      tmX
                      tmY
                      excl
                      oppCount
                      oppX
                      oppY
                      candCount
                      candX
                      candY
                      outTmDist
                      outOppDist

                  for k = 0 to candCount - 1 do
                      let expTmSq = scalarMinDistSq tmX tmY tmCount excl candX[k] candY[k]
                      let expOppSq = scalarMinDistSq oppX oppY oppCount -1 candX[k] candY[k]

                      let expTmD =
                          if expTmSq = Single.MaxValue then
                              Double.MaxValue
                          else
                              sqrt (float expTmSq)

                      let expOppD =
                          if expOppSq = Single.MaxValue then
                              Double.MaxValue
                          else
                              sqrt (float expOppSq)

                      Expect.equal outTmSq[k] expTmSq $"transposed sq tm k={k}"
                      Expect.equal outOppSq[k] expOppSq $"transposed sq opp k={k}"

                      Expect.equal
                          (BitConverter.DoubleToInt64Bits outTmDist[k])
                          (BitConverter.DoubleToInt64Bits expTmD)
                          $"dist64 tm k={k}"

                      Expect.equal
                          (BitConverter.DoubleToInt64Bits outOppDist[k])
                          (BitConverter.DoubleToInt64Bits expOppD)
                          $"dist64 opp k={k}"

                  let candX64 = Array.init 16 (fun k -> float candX[k])

                  let actualBest =
                      Simd.bestVoronoiCandidate32To64
                          tmCount
                          tmX
                          tmY
                          excl
                          oppCount
                          oppX
                          oppY
                          candCount
                          candX
                          candY
                          candX64
                          4.0
                          (1.0 / 8.0)
                          (1.0 / 16.0)
                          (1.0 / 105.0)
                          (1.0 / 16.0)
                          0.35
                          0.40
                          0.15
                          0.10

                  let mutable expBestIdx = 0
                  let mutable expBestScore = Double.NegativeInfinity

                  for k = 0 to candCount - 1 do
                      let spread = max 0.0 (min 1.0 ((outTmDist[k] - 4.0) * (1.0 / 8.0)))

                      let avoid =
                          if oppCount > 0 then
                              max 0.0 (min 1.0 (outOppDist[k] * (1.0 / 16.0)))
                          else
                              1.0

                      let progress = max 0.0 (min 1.0 (0.5 + candX64[k] * (1.0 / 105.0)))
                      let openness = max -1.0 (min 1.0 ((outOppDist[k] - outTmDist[k]) * (1.0 / 16.0)))
                      let score = ((0.35 * spread + 0.40 * avoid) + 0.15 * progress) + 0.10 * openness

                      if score > expBestScore then
                          expBestScore <- score
                          expBestIdx <- k

                  Expect.equal actualBest expBestIdx $"bestVoronoiCandidate32To64 ({tmCount},{oppCount},{candCount})"

              for obsCount in [ 0; 1; 4; 7; 11; 12; 15 ] do
                  let ox =
                      Array.init 16 (fun i -> if i < obsCount then rng.NextDouble() * 40.0 - 20.0 else 1e9)

                  let oy =
                      Array.init 16 (fun i -> if i < obsCount then rng.NextDouble() * 30.0 - 15.0 else 1e9)

                  let ax, ay = rng.NextDouble() * 20.0 - 10.0, rng.NextDouble() * 15.0 - 7.5
                  let bx = Array.init 5 (fun _ -> rng.NextDouble() * 30.0 - 15.0)
                  let by = Array.init 5 (fun _ -> rng.NextDouble() * 20.0 - 10.0)

                  let actualMask =
                      Simd.anyPointNearSegmentsFromOrigin64 obsCount ox oy ax ay 5 bx by 4.0 0.12 0.90 2.56

                  let mutable expMask = 0u

                  for k = 0 to 4 do
                      let dx, dy = bx[k] - ax, by[k] - ay
                      let len2 = dx * dx + dy * dy

                      if
                          len2 >= 4.0
                          && Simd.anyPointNearSegment64 obsCount ox oy ax ay dx dy len2 0.12 0.90 2.56
                      then
                          expMask <- expMask ||| (1u <<< k)

                  Expect.equal actualMask expMask $"anyPointNearSegmentsFromOrigin64 obs={obsCount}"

              for slotCount in [ 1; 4; 11; 18 ] do
                  let s0X = Array.init slotCount (fun _ -> float32 (rng.NextDouble() * 100.0 - 50.0))
                  let s0Y = Array.init slotCount (fun _ -> float32 (rng.NextDouble() * 70.0 - 35.0))
                  let s1X = Array.init slotCount (fun _ -> float32 (rng.NextDouble() * 100.0 - 50.0))
                  let s1Y = Array.init slotCount (fun _ -> float32 (rng.NextDouble() * 70.0 - 35.0))
                  let s2X = Array.init slotCount (fun _ -> float32 (rng.NextDouble() * 100.0 - 50.0))
                  let s2Y = Array.init slotCount (fun _ -> float32 (rng.NextDouble() * 70.0 - 35.0))
                  let w0, w1, w2 = 0.5, 0.3, 0.2
                  let outXY = Array.zeroCreate<float> (slotCount * 2)

                  Simd.blend3ClampedInterleaved2D64
                      slotCount
                      s0X
                      s0Y
                      w0
                      s1X
                      s1Y
                      w1
                      s2X
                      s2Y
                      w2
                      -52.5
                      52.5
                      3.5
                      -34.0
                      34.0
                      (Span outXY)

                  for k = 0 to slotCount - 1 do
                      let sx = ((0.0 + float s0X[k] * w0) + float s1X[k] * w1) + float s2X[k] * w2
                      let sy = ((0.0 + float s0Y[k] * w0) + float s1Y[k] * w1) + float s2Y[k] * w2
                      let ex = (max -52.5 (min 52.5 sx)) + 3.5
                      let ey = max -34.0 (min 34.0 sy)

                      Expect.equal
                          (BitConverter.DoubleToInt64Bits outXY[k * 2])
                          (BitConverter.DoubleToInt64Bits ex)
                          $"blend X k={k}"

                      Expect.equal
                          (BitConverter.DoubleToInt64Bits outXY[k * 2 + 1])
                          (BitConverter.DoubleToInt64Bits ey)
                          $"blend Y k={k}"

              let steps = 51
              let xs = Array.init steps (fun n -> float n * 0.4)
              let ys = Array.init steps (fun n -> float n * 0.15)
              let rSq = Array.init steps (fun n -> let r = 0.8 + float n * 0.22 in r * r)

              for _ = 1 to 50 do
                  let px = rng.NextDouble() * 30.0 - 5.0
                  let py = rng.NextDouble() * 20.0 - 10.0
                  let last = rng.Next(0, steps)
                  let actual = Simd.firstStepWithinReach64 0 last xs ys rSq px py
                  let mutable expected = -1
                  let mutable n = 0

                  while expected < 0 && n <= last do
                      let dx = px - xs[n]
                      let dy = py - ys[n]

                      if dx * dx + dy * dy <= rSq[n] then
                          expected <- n
                      else
                          n <- n + 1

                  Expect.equal actual expected $"firstStepWithinReach64 last={last}"
          }

          test "kernels do not allocate" {
              let xs, ys = padded [ for i in 0..21 -> float32 i, float32 (i % 5) ] 0f
              let reach = Array.create xs.Length 1f
              let masks = Array.zeroCreate<uint64> 22
              let candX = Array.create 16 1f
              let candY = Array.create 16 2f
              let outSq1 = Array.zeroCreate<float32> 16
              let outSq2 = Array.zeroCreate<float32> 16
              let outD1 = Array.zeroCreate<float> 16
              let outD2 = Array.zeroCreate<float> 16
              let obsX = Array.init 16 float
              let obsY = Array.init 16 (fun i -> float (i % 4))
              let segBx = Array.create 5 10.0
              let segBy = Array.create 5 2.0
              let blendOut = Array.zeroCreate<float> 36
              let rSq = Array.init 16 (fun n -> float (n * n))
              let mutable sink = 0f
              let mutable sinkI = 0

              let bytes =
                  Allocation.measure 2000 (fun () ->
                      sink <- sink + Simd.minDistSq32 22 xs ys 3 4f 1f
                      let struct (_, c2, _) = Simd.countWithinRadii32 22 xs ys 4f 1f 1f 4f 9f
                      sink <- sink + float32 c2
                      Simd.markPairMasks32 22 0.1f xs ys reach masks
                      Simd.minDistSqPairBatch32 11 xs ys 2 11 xs ys 10 candX candY outSq1 outSq2
                      Simd.minDistPairBatch32To64 11 xs ys 2 11 xs ys 10 candX candY outD1 outD2

                      sinkI <-
                          sinkI
                          + Simd.bestVoronoiCandidate32To64
                              11
                              xs
                              ys
                              2
                              11
                              xs
                              ys
                              10
                              candX
                              candY
                              obsX
                              4.0
                              0.125
                              0.0625
                              0.0095
                              0.0625
                              0.35
                              0.40
                              0.15
                              0.10

                      let near = Simd.distSqAndNearest32 11 xs ys -1 4f 1f outSq1
                      sinkI <- sinkI + near + int (Simd.maskLessThan32 11 outSq1 25f)

                      if Simd.anyPointNearSegment64 11 obsX obsY 0.0 0.0 10.0 2.0 104.0 0.12 0.90 2.56 then
                          sinkI <- sinkI + 1

                      sinkI <-
                          sinkI
                          + int (
                              Simd.anyPointNearSegmentsFromOrigin64
                                  11
                                  obsX
                                  obsY
                                  0.0
                                  0.0
                                  5
                                  segBx
                                  segBy
                                  4.0
                                  0.12
                                  0.90
                                  2.56
                          )

                      Simd.blend3ClampedInterleaved2D64
                          18
                          xs
                          ys
                          0.5
                          xs
                          ys
                          0.3
                          xs
                          ys
                          0.2
                          -52.5
                          52.5
                          1.0
                          -34.0
                          34.0
                          (Span blendOut)

                      sinkI <- sinkI + Simd.firstStepWithinReach64 0 15 obsX obsY rSq 5.0 2.0)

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
