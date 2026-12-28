namespace Fenix.Engine.Core

open System
open System.Numerics
open System.Runtime.CompilerServices
open System.Runtime.InteropServices
open System.Runtime.Intrinsics
open System.Runtime.Intrinsics.X86

/// AVX2 / Vector256<float32> data-parallel kernels over padded SoA arrays.
/// Every kernel falls back cleanly to scalar when Vector256 is not hardware accelerated.
module Simd =

    let inline padCount4 (n: int) = ((max 1 n + 3) / 4) * 4

    let inline padCount8 (n: int) = ((max 1 n + 7) / 8) * 8

    [<MethodImpl(MethodImplOptions.NoInlining)>]
    let private throwInvalidPairArgs (count: int) (padded: int) (pairLen: int) =
        if count < 0 || count > 64 then
            invalidArg (nameof count) $"A 64-bit pair mask holds at most 64 bodies, got {count}."
        elif pairLen < count then
            invalidArg "pairCandidates" $"The mask array needs {count} entries."
        else
            invalidArg "startX" $"Inputs must be padded to {padded} elements."

    let inline private pairChunkBits
        (ax: Vector256<float32>)
        (ay: Vector256<float32>)
        (ra: Vector256<float32>)
        (bx: Vector256<float32>)
        (by: Vector256<float32>)
        (rb: Vector256<float32>)
        : uint64 =
        let dx = bx - ax
        let dy = by - ay
        let d2 = dx * dx + dy * dy
        let bound = ra + rb
        uint64 (Vector256.ExtractMostSignificantBits(Vector256.LessThanOrEqual(d2, bound * bound)))

    /// Broad-phase pairwise collision mask: sets bit `b > a` in `pairCandidates[a]`
    /// when `(startX[b]-startX[a])^2 + (startY[b]-startY[a])^2 <= (reachCache[a] + margin + reachCache[b])^2`.
    /// Returns `struct (outerMask, activeMask)`: `outerMask` has bit `a` set for every row with a candidate,
    /// `activeMask` has bits `a` and `b` set for every candidate pair.
    /// `startX`, `startY`, `reachCache` must be padded to a multiple of 8 >= `count`.
    let markPairMasks32Active
        (count: int)
        (margin: float32)
        (startX: float32[])
        (startY: float32[])
        (reachCache: float32[])
        (pairCandidates: uint64[])
        : struct (uint64 * uint64) =
        let padded = padCount8 count

        if
            count < 0
            || count > 64
            || startX.Length < padded
            || startY.Length < padded
            || reachCache.Length < padded
            || pairCandidates.Length < count
        then
            throwInvalidPairArgs count padded pairCandidates.Length

        if count = 0 then
            struct (0UL, 0UL)
        elif Vector256.IsHardwareAccelerated then
            let allValid =
                if count >= 64 then
                    UInt64.MaxValue
                else
                    (1UL <<< count) - 1UL

            let mutable outerMask = 0UL
            let mutable activeMask = 0UL

            // Up to 24 bodies fit in 3 AVX2 vectors per coordinate (9 YMM registers total), avoiding all
            // inner-loop memory reloads for typical team-sport entity counts.
            if count <= 24 then
                let x0 = Vector256.LoadUnsafe(&MemoryMarshal.GetArrayDataReference(startX), 0un)
                let y0 = Vector256.LoadUnsafe(&MemoryMarshal.GetArrayDataReference(startY), 0un)
                let r0 = Vector256.LoadUnsafe(&MemoryMarshal.GetArrayDataReference(reachCache), 0un)

                if count <= 8 then
                    for a = 0 to count - 1 do
                        let ax = Vector256.Create(startX[a])
                        let ay = Vector256.Create(startY[a])
                        let ra = Vector256.Create(reachCache[a] + margin)
                        let mask = pairChunkBits ax ay ra x0 y0 r0
                        let row = mask &&& allValid &&& ~~~((1UL <<< (a + 1)) - 1UL)
                        pairCandidates[a] <- row

                        if row <> 0UL then
                            let bit = 1UL <<< a
                            outerMask <- outerMask ||| bit
                            activeMask <- activeMask ||| bit ||| row
                elif count <= 16 then
                    let x1 = Vector256.LoadUnsafe(&MemoryMarshal.GetArrayDataReference(startX), 8un)
                    let y1 = Vector256.LoadUnsafe(&MemoryMarshal.GetArrayDataReference(startY), 8un)
                    let r1 = Vector256.LoadUnsafe(&MemoryMarshal.GetArrayDataReference(reachCache), 8un)

                    for a = 0 to 7 do
                        let ax = Vector256.Create(startX[a])
                        let ay = Vector256.Create(startY[a])
                        let ra = Vector256.Create(reachCache[a] + margin)

                        let mask =
                            pairChunkBits ax ay ra x0 y0 r0 ||| (pairChunkBits ax ay ra x1 y1 r1 <<< 8)

                        let row = mask &&& allValid &&& ~~~((1UL <<< (a + 1)) - 1UL)
                        pairCandidates[a] <- row

                        if row <> 0UL then
                            let bit = 1UL <<< a
                            outerMask <- outerMask ||| bit
                            activeMask <- activeMask ||| bit ||| row

                    for a = 8 to count - 1 do
                        let ax = Vector256.Create(startX[a])
                        let ay = Vector256.Create(startY[a])
                        let ra = Vector256.Create(reachCache[a] + margin)
                        let mask = pairChunkBits ax ay ra x1 y1 r1 <<< 8
                        let row = mask &&& allValid &&& ~~~((1UL <<< (a + 1)) - 1UL)
                        pairCandidates[a] <- row

                        if row <> 0UL then
                            let bit = 1UL <<< a
                            outerMask <- outerMask ||| bit
                            activeMask <- activeMask ||| bit ||| row
                else
                    let x1 = Vector256.LoadUnsafe(&MemoryMarshal.GetArrayDataReference(startX), 8un)
                    let y1 = Vector256.LoadUnsafe(&MemoryMarshal.GetArrayDataReference(startY), 8un)
                    let r1 = Vector256.LoadUnsafe(&MemoryMarshal.GetArrayDataReference(reachCache), 8un)
                    let x2 = Vector256.LoadUnsafe(&MemoryMarshal.GetArrayDataReference(startX), 16un)
                    let y2 = Vector256.LoadUnsafe(&MemoryMarshal.GetArrayDataReference(startY), 16un)

                    let r2 =
                        Vector256.LoadUnsafe(&MemoryMarshal.GetArrayDataReference(reachCache), 16un)

                    for a = 0 to 7 do
                        let ax = Vector256.Create(startX[a])
                        let ay = Vector256.Create(startY[a])
                        let ra = Vector256.Create(reachCache[a] + margin)

                        let mask =
                            pairChunkBits ax ay ra x0 y0 r0
                            ||| (pairChunkBits ax ay ra x1 y1 r1 <<< 8)
                            ||| (pairChunkBits ax ay ra x2 y2 r2 <<< 16)

                        let row = mask &&& allValid &&& ~~~((1UL <<< (a + 1)) - 1UL)
                        pairCandidates[a] <- row

                        if row <> 0UL then
                            let bit = 1UL <<< a
                            outerMask <- outerMask ||| bit
                            activeMask <- activeMask ||| bit ||| row

                    for a = 8 to 15 do
                        let ax = Vector256.Create(startX[a])
                        let ay = Vector256.Create(startY[a])
                        let ra = Vector256.Create(reachCache[a] + margin)

                        let mask =
                            (pairChunkBits ax ay ra x1 y1 r1 <<< 8)
                            ||| (pairChunkBits ax ay ra x2 y2 r2 <<< 16)

                        let row = mask &&& allValid &&& ~~~((1UL <<< (a + 1)) - 1UL)
                        pairCandidates[a] <- row

                        if row <> 0UL then
                            let bit = 1UL <<< a
                            outerMask <- outerMask ||| bit
                            activeMask <- activeMask ||| bit ||| row

                    for a = 16 to count - 1 do
                        let ax = Vector256.Create(startX[a])
                        let ay = Vector256.Create(startY[a])
                        let ra = Vector256.Create(reachCache[a] + margin)
                        let mask = pairChunkBits ax ay ra x2 y2 r2 <<< 16
                        let row = mask &&& allValid &&& ~~~((1UL <<< (a + 1)) - 1UL)
                        pairCandidates[a] <- row

                        if row <> 0UL then
                            let bit = 1UL <<< a
                            outerMask <- outerMask ||| bit
                            activeMask <- activeMask ||| bit ||| row
            else
                for a = 0 to count - 1 do
                    let ax = Vector256.Create(startX[a])
                    let ay = Vector256.Create(startY[a])
                    let ra = Vector256.Create(reachCache[a] + margin)
                    let mutable mask = 0UL
                    let mutable b = ((a + 1) / 8) * 8

                    while b < count do
                        let bx =
                            Vector256.LoadUnsafe(&MemoryMarshal.GetArrayDataReference(startX), unativeint b)

                        let by =
                            Vector256.LoadUnsafe(&MemoryMarshal.GetArrayDataReference(startY), unativeint b)

                        let rb =
                            Vector256.LoadUnsafe(&MemoryMarshal.GetArrayDataReference(reachCache), unativeint b)

                        mask <- mask ||| (pairChunkBits ax ay ra bx by rb <<< b)
                        b <- b + 8

                    let lowerMask =
                        if a + 1 >= 64 then
                            UInt64.MaxValue
                        else
                            (1UL <<< (a + 1)) - 1UL

                    let row = mask &&& allValid &&& (~~~lowerMask)
                    pairCandidates[a] <- row

                    if row <> 0UL then
                        let bit = 1UL <<< a
                        outerMask <- outerMask ||| bit
                        activeMask <- activeMask ||| bit ||| row

            struct (outerMask, activeMask)
        else
            let mutable outerMask = 0UL
            let mutable activeMask = 0UL

            for a = 0 to count - 1 do
                let ax = startX[a]
                let ay = startY[a]
                let ra = reachCache[a] + margin
                let mutable mask = 0UL

                for b = a + 1 to count - 1 do
                    let dx = startX[b] - ax
                    let dy = startY[b] - ay
                    let bound = ra + reachCache[b]

                    if dx * dx + dy * dy <= bound * bound then
                        mask <- mask ||| (1UL <<< b)

                pairCandidates[a] <- mask

                if mask <> 0UL then
                    let bit = 1UL <<< a
                    outerMask <- outerMask ||| bit
                    activeMask <- activeMask ||| bit ||| mask

            struct (outerMask, activeMask)

    /// Broad-phase pairwise collision mask: sets bit `b > a` in `pairCandidates[a]`
    /// when `(startX[b]-startX[a])^2 + (startY[b]-startY[a])^2 <= (reachCache[a] + margin + reachCache[b])^2`.
    /// `startX`, `startY`, `reachCache` must be padded to a multiple of 8 >= `count`.
    let markPairMasks32
        (count: int)
        (margin: float32)
        (startX: float32[])
        (startY: float32[])
        (reachCache: float32[])
        (pairCandidates: uint64[])
        : unit =
        markPairMasks32Active count margin startX startY reachCache pairCandidates
        |> ignore

    /// Minimum squared Euclidean distance from `(x, y)` to `(xs[0..count-1], ys[0..count-1])`,
    /// optionally excluding `excludeIndex` (pass -1 for none). `xs` and `ys` must be padded to a
    /// multiple of 8; padding values are ignored. The inputs are never written.
    let minDistSq32
        (count: int)
        (xs: float32[])
        (ys: float32[])
        (excludeIndex: int)
        (x: float32)
        (y: float32)
        : float32 =
        if count <= 0 then
            Single.MaxValue
        elif excludeIndex = 0 && count = 1 then
            Single.MaxValue
        elif Vector256.IsHardwareAccelerated then
            if xs.Length < padCount8 count || ys.Length < padCount8 count then
                invalidArg (nameof xs) $"Inputs must be padded to {padCount8 count} elements."

            let vx = Vector256.Create(x)
            let vy = Vector256.Create(y)
            let lanes = Vector256.Create(0, 1, 2, 3, 4, 5, 6, 7)
            let countVec = Vector256.Create(count)
            let excludeVec = Vector256.Create(excludeIndex)
            let maxVec = Vector256.Create(Single.MaxValue)
            let mutable minVec = maxVec
            let mutable xRef = &MemoryMarshal.GetArrayDataReference(xs)
            let mutable yRef = &MemoryMarshal.GetArrayDataReference(ys)
            let mutable i = 0

            while i < count do
                let dx = vx - Vector256.LoadUnsafe(&xRef, unativeint i)
                let dy = vy - Vector256.LoadUnsafe(&yRef, unativeint i)
                let d2 = dx * dx + dy * dy
                let index = Vector256.Create(i) + lanes

                let valid =
                    Vector256.AndNot(Vector256.LessThan(index, countVec), Vector256.Equals(index, excludeVec))

                minVec <- Vector256.Min(minVec, Vector256.ConditionalSelect(valid.AsSingle(), d2, maxVec))
                i <- i + 8

            let v128 = Vector128.Min(minVec.GetLower(), minVec.GetUpper())
            let mutable best = min (v128.GetElement(0)) (v128.GetElement(1))
            best <- min best (v128.GetElement(2))
            min best (v128.GetElement(3))
        else
            let mutable best = Single.MaxValue

            for i = 0 to count - 1 do
                if i <> excludeIndex then
                    let dx = x - xs[i]
                    let dy = y - ys[i]
                    let d2 = dx * dx + dy * dy

                    if d2 < best then
                        best <- d2

            best

    /// Counts points in `(xs[0..count-1], ys[0..count-1])` within `r1Sq`, `r2Sq`, and `r3Sq` of `(x, y)`.
    /// Returns `struct (anyWithinR1, countWithinR2, countWithinR3)`.
    /// `xs` and `ys` must be padded to a multiple of 8; padding values are ignored.
    let countWithinRadii32
        (count: int)
        (xs: float32[])
        (ys: float32[])
        (x: float32)
        (y: float32)
        (r1Sq: float32)
        (r2Sq: float32)
        (r3Sq: float32)
        : struct (bool * int * int) =
        if count <= 0 then
            struct (false, 0, 0)
        elif Vector256.IsHardwareAccelerated then
            if xs.Length < padCount8 count || ys.Length < padCount8 count then
                invalidArg (nameof xs) $"Inputs must be padded to {padCount8 count} elements."

            let vx = Vector256.Create(x)
            let vy = Vector256.Create(y)
            let vr1 = Vector256.Create(r1Sq)
            let vr2 = Vector256.Create(r2Sq)
            let vr3 = Vector256.Create(r3Sq)
            let mutable xRef = &MemoryMarshal.GetArrayDataReference(xs)
            let mutable yRef = &MemoryMarshal.GetArrayDataReference(ys)
            let mutable m1 = 0u
            let mutable c2 = 0
            let mutable c3 = 0
            let mutable i = 0

            while i < count do
                let dx = Vector256.LoadUnsafe(&xRef, unativeint i) - vx
                let dy = Vector256.LoadUnsafe(&yRef, unativeint i) - vy
                let d2 = dx * dx + dy * dy
                let rem = count - i

                let laneMask = if rem >= 8 then 0xFFu else (1u <<< rem) - 1u

                m1 <-
                    m1
                    ||| (Vector256.ExtractMostSignificantBits(Vector256.LessThanOrEqual(d2, vr1))
                         &&& laneMask)

                c2 <-
                    c2
                    + BitOperations.PopCount(
                        Vector256.ExtractMostSignificantBits(Vector256.LessThanOrEqual(d2, vr2))
                        &&& laneMask
                    )

                c3 <-
                    c3
                    + BitOperations.PopCount(
                        Vector256.ExtractMostSignificantBits(Vector256.LessThanOrEqual(d2, vr3))
                        &&& laneMask
                    )

                i <- i + 8

            struct (m1 <> 0u, c2, c3)
        else
            let mutable any1 = false
            let mutable c2 = 0
            let mutable c3 = 0

            for i = 0 to count - 1 do
                let dx = xs[i] - x
                let dy = ys[i] - y
                let d2 = dx * dx + dy * dy

                if d2 <= r1Sq then
                    any1 <- true

                if d2 <= r2Sq then
                    c2 <- c2 + 1

                if d2 <= r3Sq then
                    c3 <- c3 + 1

            struct (any1, c2, c3)

    /// 4-wide AVX2 double-precision anisotropic steering acceleration + travel + broad-phase sphere mask.
    /// Computes bit-for-bit IEEE-754 identical results to scalar float64 across all `count` bodies (arrays padded to multiple of 4).
    /// Returns a 64-bit mask of bodies whose conservative sphere envelope reaches `(ballX, ballY, ballZ)`.
    let solveBoundedSteering64
        (count: int)
        (dt: float)
        (dtBound: float)
        (stepAccel: float)
        (brakeTauShare: float)
        (brakeStepShare: float)
        (ballX: float)
        (ballY: float)
        (ballZ: float)
        (ballBaseBound: float)
        (posX: float[])
        (posY: float[])
        (posZ: float[])
        (velX: float[])
        (velY: float[])
        (velZ: float[])
        (targetX: float[])
        (targetY: float[])
        (tau: float[])
        (grip: float[])
        (commit: float[])
        (bodyReach: float[])
        (fullReach: float[])
        (accX: float[])
        (accY: float[])
        (travel: float[])
        (reachCache32: float32[])
        : uint64 =
        if count <= 0 then
            0UL
        elif Vector256.IsHardwareAccelerated && count <= 64 then
            let vDt = Vector256.Create(dt)
            let vDtBound = Vector256.Create(dtBound)
            let vStepAccel = Vector256.Create(stepAccel)
            let vBrakeTauShare = Vector256.Create(brakeTauShare)
            let vBrakeStepShare = Vector256.Create(brakeStepShare)
            let vBallX = Vector256.Create(ballX)
            let vBallY = Vector256.Create(ballY)
            let vBallZ = Vector256.Create(ballZ)
            let vBallBaseBound = Vector256.Create(ballBaseBound)
            let vZero = Vector256<float>.Zero
            let vOne = Vector256.Create(1.0)
            let vHalf = Vector256.Create(0.5)
            let vMinSpeed = Vector256.Create(1e-3)
            let vEps = Vector256.Create(1e-9)

            let mutable pxRef = &MemoryMarshal.GetArrayDataReference(posX)
            let mutable pyRef = &MemoryMarshal.GetArrayDataReference(posY)
            let mutable pzRef = &MemoryMarshal.GetArrayDataReference(posZ)
            let mutable vxRef = &MemoryMarshal.GetArrayDataReference(velX)
            let mutable vyRef = &MemoryMarshal.GetArrayDataReference(velY)
            let mutable vzRef = &MemoryMarshal.GetArrayDataReference(velZ)
            let mutable txRef = &MemoryMarshal.GetArrayDataReference(targetX)
            let mutable tyRef = &MemoryMarshal.GetArrayDataReference(targetY)
            let mutable tauRef = &MemoryMarshal.GetArrayDataReference(tau)
            let mutable gripRef = &MemoryMarshal.GetArrayDataReference(grip)
            let mutable commitRef = &MemoryMarshal.GetArrayDataReference(commit)
            let mutable brRef = &MemoryMarshal.GetArrayDataReference(bodyReach)
            let mutable frRef = &MemoryMarshal.GetArrayDataReference(fullReach)
            let mutable axRef = &MemoryMarshal.GetArrayDataReference(accX)
            let mutable ayRef = &MemoryMarshal.GetArrayDataReference(accY)
            let mutable trRef = &MemoryMarshal.GetArrayDataReference(travel)
            let mutable rc32Ref = &MemoryMarshal.GetArrayDataReference(reachCache32)

            let mutable ballMask = 0UL
            let mutable i = 0

            while i < count do
                let off = unativeint i
                let vx = Vector256.LoadUnsafe(&vxRef, off)
                let vy = Vector256.LoadUnsafe(&vyRef, off)
                let tx = Vector256.LoadUnsafe(&txRef, off)
                let ty = Vector256.LoadUnsafe(&tyRef, off)
                let c = Vector256.LoadUnsafe(&commitRef, off)
                let g = Vector256.LoadUnsafe(&gripRef, off) * c
                let t = Vector256.LoadUnsafe(&tauRef, off)

                let speed = Vector256.Sqrt(vx * vx + vy * vy)
                let dx = tx - vx
                let dy = ty - vy

                let brakeTau = t * vBrakeTauShare
                let step = vStepAccel * c
                let brakeStep = g * vBrakeStepShare

                // Low-speed branch (speed < 1e-3)
                let mag = Vector256.Sqrt(dx * dx + dy * dy)
                let lowApp = Vector256.Max(mag / t, step) * c
                let lowAcc = Vector256.Min(Vector256.Min(lowApp, g), mag / vDtBound)
                let magGt = Vector256.GreaterThan(mag, vEps)
                let safeMag = Vector256.ConditionalSelect(magGt, mag, vOne)
                let lowFactor = Vector256.ConditionalSelect(magGt, lowAcc / safeMag, vZero)
                let lowAx = dx * lowFactor
                let lowAy = dy * lowFactor
                let lowLen = Vector256.ConditionalSelect(magGt, lowAcc, vZero)

                // Running branch (speed >= 1e-3)
                let isRunning = Vector256.GreaterThanOrEqual(speed, vMinSpeed)
                let safeSpeed = Vector256.ConditionalSelect(isRunning, speed, vOne)
                let ux = vx / safeSpeed
                let uy = vy / safeSpeed
                let along = dx * ux + dy * uy
                let acrossX = dx - along * ux
                let acrossY = dy - along * uy
                let across = Vector256.Sqrt(acrossX * acrossX + acrossY * acrossY)

                let alongPos = Vector256.GreaterThanOrEqual(along, vZero)

                let alongPosVal =
                    Vector256.Min(Vector256.Max(along / t, step) * c, along / vDtBound)

                let alongNegVal =
                    Vector256.Max(-g, Vector256.Max(Vector256.Min(along / brakeTau, -brakeStep), along / vDtBound))

                let alongWanted = Vector256.ConditionalSelect(alongPos, alongPosVal, alongNegVal)

                let acrossWanted =
                    Vector256.Min(g, Vector256.Min(Vector256.Max(across / brakeTau, brakeStep), across / vDtBound))

                let total = Vector256.Sqrt(alongWanted * alongWanted + acrossWanted * acrossWanted)
                let overGrip = Vector256.GreaterThan(total, g)
                let safeTotal = Vector256.ConditionalSelect(overGrip, total, vOne)
                let share = Vector256.ConditionalSelect(overGrip, g / safeTotal, vOne)
                let alongAcc = alongWanted * share
                let acrossAcc = acrossWanted * share
                let acrossGt = Vector256.GreaterThan(across, vEps)
                let safeAcross = Vector256.ConditionalSelect(acrossGt, across, vOne)

                let acrossFactor =
                    Vector256.ConditionalSelect(acrossGt, acrossAcc / safeAcross, vZero)

                let runAx = alongAcc * ux + acrossX * acrossFactor
                let runAy = alongAcc * uy + acrossY * acrossFactor
                let runLen = total * share

                let ax = Vector256.ConditionalSelect(isRunning, runAx, lowAx)
                let ay = Vector256.ConditionalSelect(isRunning, runAy, lowAy)
                let aLen = Vector256.ConditionalSelect(isRunning, runLen, lowLen)

                ax.StoreUnsafe(&axRef, off)
                ay.StoreUnsafe(&ayRef, off)

                // Exact left-to-right associativity matching `speed * dt + 0.5 * aLen * dt * dt`.
                let bodyTravel = speed * vDt + ((vHalf * aLen) * vDt) * vDt
                bodyTravel.StoreUnsafe(&trRef, off)

                let rc64 = Vector256.LoadUnsafe(&brRef, off) + bodyTravel

                if Avx.IsSupported then
                    Avx.ConvertToVector128Single(rc64).StoreUnsafe(&rc32Ref, off)
                else
                    reachCache32[i] <- float32 (rc64.GetElement 0)
                    reachCache32[i + 1] <- float32 (rc64.GetElement 1)
                    reachCache32[i + 2] <- float32 (rc64.GetElement 2)
                    reachCache32[i + 3] <- float32 (rc64.GetElement 3)

                let px = Vector256.LoadUnsafe(&pxRef, off)
                let py = Vector256.LoadUnsafe(&pyRef, off)
                let pz = Vector256.LoadUnsafe(&pzRef, off)
                let vz = Vector256.LoadUnsafe(&vzRef, off)
                let fr = Vector256.LoadUnsafe(&frRef, off)
                let dxB = vBallX - px
                let dyB = vBallY - py
                let dzB = vBallZ - pz
                let bound = ((fr + vBallBaseBound) + bodyTravel) + Vector256.Abs(vz) * vDt
                let distSq = (dxB * dxB + dyB * dyB) + dzB * dzB

                let bits =
                    uint64 (Vector256.ExtractMostSignificantBits(Vector256.LessThanOrEqual(distSq, bound * bound)))

                ballMask <- ballMask ||| (bits <<< i)
                i <- i + 4

            let allValid =
                if count >= 64 then
                    UInt64.MaxValue
                else
                    (1UL <<< count) - 1UL

            ballMask &&& allValid
        else
            let mutable ballMask = 0UL

            for i = 0 to count - 1 do
                let vx = velX[i]
                let vy = velY[i]
                let tx = targetX[i]
                let ty = targetY[i]
                let c = commit[i]
                let g = grip[i] * c
                let t = tau[i]
                let speed = sqrt (vx * vx + vy * vy)
                let dx = tx - vx
                let dy = ty - vy
                let brakeTau = t * brakeTauShare
                let step = stepAccel * c
                let brakeStep = g * brakeStepShare

                let ax, ay, aLen =
                    if speed < 1e-3 then
                        let mag = sqrt (dx * dx + dy * dy)
                        let lowApp = max (mag / t) step * c
                        let lowAcc = min (min lowApp g) (mag / dtBound)
                        let factor = if mag > 1e-9 then lowAcc / mag else 0.0
                        dx * factor, dy * factor, (if mag > 1e-9 then lowAcc else 0.0)
                    else
                        let ux = vx / speed
                        let uy = vy / speed
                        let along = dx * ux + dy * uy
                        let acrossX = dx - along * ux
                        let acrossY = dy - along * uy
                        let across = sqrt (acrossX * acrossX + acrossY * acrossY)

                        let alongWanted =
                            if along >= 0.0 then
                                min (max (along / t) step * c) (along / dtBound)
                            else
                                max -g (max (min (along / brakeTau) -brakeStep) (along / dtBound))

                        let acrossWanted =
                            min g (min (max (across / brakeTau) brakeStep) (across / dtBound))

                        let total = sqrt (alongWanted * alongWanted + acrossWanted * acrossWanted)
                        let share = if total > g then g / total else 1.0
                        let alongAcc = alongWanted * share
                        let acrossAcc = acrossWanted * share
                        let acrossFactor = if across > 1e-9 then acrossAcc / across else 0.0
                        alongAcc * ux + acrossX * acrossFactor, alongAcc * uy + acrossY * acrossFactor, total * share

                accX[i] <- ax
                accY[i] <- ay
                let bodyTravel = speed * dt + 0.5 * aLen * dt * dt
                travel[i] <- bodyTravel
                reachCache32[i] <- float32 (bodyReach[i] + bodyTravel)

                let dxB = ballX - posX[i]
                let dyB = ballY - posY[i]
                let dzB = ballZ - posZ[i]
                let bound = fullReach[i] + ballBaseBound + bodyTravel + abs velZ[i] * dt

                if dxB * dxB + dyB * dyB + dzB * dzB <= bound * bound then
                    ballMask <- ballMask ||| (1UL <<< i)

            ballMask

    /// 4-wide AVX2 double-precision constant-acceleration 2D integration with clamped bounds, travel distance and speed.
    /// Writes `outX`, `outY`, `outVx`, `outVy`, `outTravel`, `outSpeed` bit-for-bit identically to scalar float64.
    let integrateKinematics2D64
        (count: int)
        (dt: float)
        (halfLen: float)
        (halfWid: float)
        (startX: float[])
        (startY: float[])
        (velX: float[])
        (velY: float[])
        (accX: float[])
        (accY: float[])
        (outX: float[])
        (outY: float[])
        (outVx: float[])
        (outVy: float[])
        (outTravel: float[])
        (outSpeed: float[])
        : unit =
        if count <= 0 then
            ()
        elif Vector256.IsHardwareAccelerated then
            let vDt = Vector256.Create(dt)
            let vHalf = Vector256.Create(0.5)
            let vHalfLen = Vector256.Create(halfLen)
            let vNegHalfLen = Vector256.Create(-halfLen)
            let vHalfWid = Vector256.Create(halfWid)
            let vNegHalfWid = Vector256.Create(-halfWid)

            let mutable sxRef = &MemoryMarshal.GetArrayDataReference(startX)
            let mutable syRef = &MemoryMarshal.GetArrayDataReference(startY)
            let mutable vxRef = &MemoryMarshal.GetArrayDataReference(velX)
            let mutable vyRef = &MemoryMarshal.GetArrayDataReference(velY)
            let mutable axRef = &MemoryMarshal.GetArrayDataReference(accX)
            let mutable ayRef = &MemoryMarshal.GetArrayDataReference(accY)
            let mutable oxRef = &MemoryMarshal.GetArrayDataReference(outX)
            let mutable oyRef = &MemoryMarshal.GetArrayDataReference(outY)
            let mutable ovxRef = &MemoryMarshal.GetArrayDataReference(outVx)
            let mutable ovyRef = &MemoryMarshal.GetArrayDataReference(outVy)
            let mutable otrRef = &MemoryMarshal.GetArrayDataReference(outTravel)
            let mutable ospRef = &MemoryMarshal.GetArrayDataReference(outSpeed)

            let mutable i = 0

            while i < count do
                let off = unativeint i
                let x0 = Vector256.LoadUnsafe(&sxRef, off)
                let y0 = Vector256.LoadUnsafe(&syRef, off)
                let vx0 = Vector256.LoadUnsafe(&vxRef, off)
                let vy0 = Vector256.LoadUnsafe(&vyRef, off)
                let ax = Vector256.LoadUnsafe(&axRef, off)
                let ay = Vector256.LoadUnsafe(&ayRef, off)

                let rawX = x0 + vx0 * vDt + ((vHalf * ax) * vDt) * vDt
                let rawY = y0 + vy0 * vDt + ((vHalf * ay) * vDt) * vDt
                let sx = Vector256.Max(vNegHalfLen, Vector256.Min(vHalfLen, rawX))
                let sy = Vector256.Max(vNegHalfWid, Vector256.Min(vHalfWid, rawY))
                let svx = vx0 + ax * vDt
                let svy = vy0 + ay * vDt
                let dxT = sx - x0
                let dyT = sy - y0
                let tr = Vector256.Sqrt(dxT * dxT + dyT * dyT)
                let sp = Vector256.Sqrt(svx * svx + svy * svy)

                sx.StoreUnsafe(&oxRef, off)
                sy.StoreUnsafe(&oyRef, off)
                svx.StoreUnsafe(&ovxRef, off)
                svy.StoreUnsafe(&ovyRef, off)
                tr.StoreUnsafe(&otrRef, off)
                sp.StoreUnsafe(&ospRef, off)
                i <- i + 4
        else
            for i = 0 to count - 1 do
                let x0 = startX[i]
                let y0 = startY[i]
                let vx0 = velX[i]
                let vy0 = velY[i]
                let ax = accX[i]
                let ay = accY[i]
                let rawX = x0 + vx0 * dt + 0.5 * ax * dt * dt
                let rawY = y0 + vy0 * dt + 0.5 * ay * dt * dt
                let sx = max -halfLen (min halfLen rawX)
                let sy = max -halfWid (min halfWid rawY)
                let svx = vx0 + ax * dt
                let svy = vy0 + ay * dt
                let dxT = sx - x0
                let dyT = sy - y0
                outX[i] <- sx
                outY[i] <- sy
                outVx[i] <- svx
                outVy[i] <- svy
                outTravel[i] <- sqrt (dxT * dxT + dyT * dyT)
                outSpeed[i] <- sqrt (svx * svx + svy * svy)

    let inline private horizontalMin32 (v: Vector256<float32>) : float32 =
        let v128 = Vector128.Min(v.GetLower(), v.GetUpper())
        let a = min (v128.GetElement 0) (v128.GetElement 1)
        let b = min (v128.GetElement 2) (v128.GetElement 3)
        min a b

    /// Transposed AVX2 batch minimum squared distance from each of `candCount` query points `(candX, candY)`
    /// to two point sets `(tmX, tmY)` (excluding `excludedTmIdx`) and `(oppX, oppY)`.
    /// Processes 8 candidates per YMM register (1–2 vectors for `candCount <= 16`) with zero horizontal reductions,
    /// zero validity masks and zero YMM spills. Requires padded candidate/output arrays (`>= 8` or `>= 16`) for SIMD.
    let minDistSqPairBatch32
        (tmCount: int)
        (tmX: float32[])
        (tmY: float32[])
        (excludedTmIdx: int)
        (oppCount: int)
        (oppX: float32[])
        (oppY: float32[])
        (candCount: int)
        (candX: float32[])
        (candY: float32[])
        (outTmMinSq: float32[])
        (outOppMinSq: float32[])
        : unit =
        if candCount <= 0 then
            ()
        elif
            Vector256.IsHardwareAccelerated
            && candCount <= 8
            && candX.Length >= 8
            && candY.Length >= 8
            && outTmMinSq.Length >= 8
            && outOppMinSq.Length >= 8
        then
            let cx0 = Vector256.LoadUnsafe(&MemoryMarshal.GetArrayDataReference(candX), 0un)
            let cy0 = Vector256.LoadUnsafe(&MemoryMarshal.GetArrayDataReference(candY), 0un)
            let mutable minTm0 = Vector256.Create(Single.MaxValue)

            for j = 0 to tmCount - 1 do
                if j <> excludedTmIdx then
                    let dx = cx0 - Vector256.Create(tmX[j])
                    let dy = cy0 - Vector256.Create(tmY[j])
                    minTm0 <- Vector256.Min(minTm0, dx * dx + dy * dy)

            minTm0.StoreUnsafe(&MemoryMarshal.GetArrayDataReference(outTmMinSq), 0un)

            let mutable minOpp0 = Vector256.Create(Single.MaxValue)

            for j = 0 to oppCount - 1 do
                let dx = cx0 - Vector256.Create(oppX[j])
                let dy = cy0 - Vector256.Create(oppY[j])
                minOpp0 <- Vector256.Min(minOpp0, dx * dx + dy * dy)

            minOpp0.StoreUnsafe(&MemoryMarshal.GetArrayDataReference(outOppMinSq), 0un)
        elif
            Vector256.IsHardwareAccelerated
            && candCount <= 16
            && candX.Length >= 16
            && candY.Length >= 16
            && outTmMinSq.Length >= 16
            && outOppMinSq.Length >= 16
        then
            let cx0 = Vector256.LoadUnsafe(&MemoryMarshal.GetArrayDataReference(candX), 0un)
            let cy0 = Vector256.LoadUnsafe(&MemoryMarshal.GetArrayDataReference(candY), 0un)
            let cx1 = Vector256.LoadUnsafe(&MemoryMarshal.GetArrayDataReference(candX), 8un)
            let cy1 = Vector256.LoadUnsafe(&MemoryMarshal.GetArrayDataReference(candY), 8un)
            let mutable minTm0 = Vector256.Create(Single.MaxValue)
            let mutable minTm1 = Vector256.Create(Single.MaxValue)

            for j = 0 to tmCount - 1 do
                if j <> excludedTmIdx then
                    let vx = Vector256.Create(tmX[j])
                    let vy = Vector256.Create(tmY[j])
                    let dx0 = cx0 - vx
                    let dy0 = cy0 - vy
                    minTm0 <- Vector256.Min(minTm0, dx0 * dx0 + dy0 * dy0)
                    let dx1 = cx1 - vx
                    let dy1 = cy1 - vy
                    minTm1 <- Vector256.Min(minTm1, dx1 * dx1 + dy1 * dy1)

            minTm0.StoreUnsafe(&MemoryMarshal.GetArrayDataReference(outTmMinSq), 0un)
            minTm1.StoreUnsafe(&MemoryMarshal.GetArrayDataReference(outTmMinSq), 8un)

            let mutable minOpp0 = Vector256.Create(Single.MaxValue)
            let mutable minOpp1 = Vector256.Create(Single.MaxValue)

            for j = 0 to oppCount - 1 do
                let vx = Vector256.Create(oppX[j])
                let vy = Vector256.Create(oppY[j])
                let dx0 = cx0 - vx
                let dy0 = cy0 - vy
                minOpp0 <- Vector256.Min(minOpp0, dx0 * dx0 + dy0 * dy0)
                let dx1 = cx1 - vx
                let dy1 = cy1 - vy
                minOpp1 <- Vector256.Min(minOpp1, dx1 * dx1 + dy1 * dy1)

            minOpp0.StoreUnsafe(&MemoryMarshal.GetArrayDataReference(outOppMinSq), 0un)
            minOpp1.StoreUnsafe(&MemoryMarshal.GetArrayDataReference(outOppMinSq), 8un)
        else
            for k = 0 to candCount - 1 do
                outTmMinSq[k] <- minDistSq32 tmCount tmX tmY excludedTmIdx candX[k] candY[k]
                outOppMinSq[k] <- minDistSq32 oppCount oppX oppY -1 candX[k] candY[k]

    let inline private storeSqrtF32ToF64 (v: Vector256<float32>) (outArr: float[]) (offset: unativeint) =
        let maxF32AsF64 = Vector256.Create(float Single.MaxValue)
        let maxF64 = Vector256.Create(Double.MaxValue)
        let lo = Avx.ConvertToVector256Double(v.GetLower())
        let hi = Avx.ConvertToVector256Double(v.GetUpper())

        let loOut =
            Vector256.ConditionalSelect(Vector256.Equals(lo, maxF32AsF64), maxF64, Vector256.Sqrt(lo))

        let hiOut =
            Vector256.ConditionalSelect(Vector256.Equals(hi, maxF32AsF64), maxF64, Vector256.Sqrt(hi))

        let mutable outRef = &MemoryMarshal.GetArrayDataReference(outArr)
        loOut.StoreUnsafe(&outRef, offset)
        hiOut.StoreUnsafe(&outRef, offset + 4un)

    /// Transposed AVX2 batch minimum Euclidean distance (float64) from each of `candCount` query points
    /// `(candX, candY)` to two point sets `(tmX, tmY)` (excluding `excludedTmIdx`) and `(oppX, oppY)`.
    /// Computes squared distances in float32 and widens + `vsqrtpd` directly from YMM registers into `float[]`,
    /// mapping `Single.MaxValue` to `Double.MaxValue` bit-for-bit identically to `sqrt (float minDistSq32)`.
    let minDistPairBatch32To64
        (tmCount: int)
        (tmX: float32[])
        (tmY: float32[])
        (excludedTmIdx: int)
        (oppCount: int)
        (oppX: float32[])
        (oppY: float32[])
        (candCount: int)
        (candX: float32[])
        (candY: float32[])
        (outTmDist: float[])
        (outOppDist: float[])
        : unit =
        if candCount <= 0 then
            ()
        elif
            Vector256.IsHardwareAccelerated
            && Avx.IsSupported
            && candCount <= 8
            && candX.Length >= 8
            && candY.Length >= 8
            && outTmDist.Length >= 8
            && outOppDist.Length >= 8
        then
            let cx0 = Vector256.LoadUnsafe(&MemoryMarshal.GetArrayDataReference(candX), 0un)
            let cy0 = Vector256.LoadUnsafe(&MemoryMarshal.GetArrayDataReference(candY), 0un)
            let mutable minTm0 = Vector256.Create(Single.MaxValue)

            for j = 0 to tmCount - 1 do
                if j <> excludedTmIdx then
                    let dx = cx0 - Vector256.Create(tmX[j])
                    let dy = cy0 - Vector256.Create(tmY[j])
                    minTm0 <- Vector256.Min(minTm0, dx * dx + dy * dy)

            storeSqrtF32ToF64 minTm0 outTmDist 0un

            let mutable minOpp0 = Vector256.Create(Single.MaxValue)

            for j = 0 to oppCount - 1 do
                let dx = cx0 - Vector256.Create(oppX[j])
                let dy = cy0 - Vector256.Create(oppY[j])
                minOpp0 <- Vector256.Min(minOpp0, dx * dx + dy * dy)

            storeSqrtF32ToF64 minOpp0 outOppDist 0un
        elif
            Vector256.IsHardwareAccelerated
            && Avx.IsSupported
            && candCount <= 16
            && candX.Length >= 16
            && candY.Length >= 16
            && outTmDist.Length >= 16
            && outOppDist.Length >= 16
        then
            let cx0 = Vector256.LoadUnsafe(&MemoryMarshal.GetArrayDataReference(candX), 0un)
            let cy0 = Vector256.LoadUnsafe(&MemoryMarshal.GetArrayDataReference(candY), 0un)
            let cx1 = Vector256.LoadUnsafe(&MemoryMarshal.GetArrayDataReference(candX), 8un)
            let cy1 = Vector256.LoadUnsafe(&MemoryMarshal.GetArrayDataReference(candY), 8un)
            let mutable minTm0 = Vector256.Create(Single.MaxValue)
            let mutable minTm1 = Vector256.Create(Single.MaxValue)

            for j = 0 to tmCount - 1 do
                if j <> excludedTmIdx then
                    let vx = Vector256.Create(tmX[j])
                    let vy = Vector256.Create(tmY[j])
                    let dx0 = cx0 - vx
                    let dy0 = cy0 - vy
                    minTm0 <- Vector256.Min(minTm0, dx0 * dx0 + dy0 * dy0)
                    let dx1 = cx1 - vx
                    let dy1 = cy1 - vy
                    minTm1 <- Vector256.Min(minTm1, dx1 * dx1 + dy1 * dy1)

            storeSqrtF32ToF64 minTm0 outTmDist 0un
            storeSqrtF32ToF64 minTm1 outTmDist 8un

            let mutable minOpp0 = Vector256.Create(Single.MaxValue)
            let mutable minOpp1 = Vector256.Create(Single.MaxValue)

            for j = 0 to oppCount - 1 do
                let vx = Vector256.Create(oppX[j])
                let vy = Vector256.Create(oppY[j])
                let dx0 = cx0 - vx
                let dy0 = cy0 - vy
                minOpp0 <- Vector256.Min(minOpp0, dx0 * dx0 + dy0 * dy0)
                let dx1 = cx1 - vx
                let dy1 = cy1 - vy
                minOpp1 <- Vector256.Min(minOpp1, dx1 * dx1 + dy1 * dy1)

            storeSqrtF32ToF64 minOpp0 outOppDist 0un
            storeSqrtF32ToF64 minOpp1 outOppDist 8un
        else
            for k = 0 to candCount - 1 do
                let dTmSq = minDistSq32 tmCount tmX tmY excludedTmIdx candX[k] candY[k]

                outTmDist[k] <-
                    if dTmSq = Single.MaxValue then
                        Double.MaxValue
                    else
                        sqrt (float dTmSq)

                let dOppSq = minDistSq32 oppCount oppX oppY -1 candX[k] candY[k]

                outOppDist[k] <-
                    if dOppSq = Single.MaxValue then
                        Double.MaxValue
                    else
                        sqrt (float dOppSq)

    let inline private clampVec64 (lo: Vector256<float>) (hi: Vector256<float>) (v: Vector256<float>) =
        Vector256.Min(hi, Vector256.Max(lo, v))

    /// Fused AVX2 Voronoi candidate selector: computes min distances to `(tmX, tmY)` (excluding `excludedTmIdx`)
    /// and `(oppX, oppY)` for `candCount <= 16` candidates in YMM registers, widens + `vsqrtpd` without memory
    /// round-trips, evaluates the 4-term clamped linear score 4-wide in float64, and returns the winning index
    /// (lowest index on ties). Bit-for-bit IEEE-754 identical to scalar scoring.
    let bestVoronoiCandidate32To64
        (tmCount: int)
        (tmX: float32[])
        (tmY: float32[])
        (excludedTmIdx: int)
        (oppCount: int)
        (oppX: float32[])
        (oppY: float32[])
        (candCount: int)
        (candX32: float32[])
        (candY32: float32[])
        (candX64: float[])
        (minTmDist: float)
        (invSpreadDenom: float)
        (invAvoidDenom: float)
        (invProgressDenom: float)
        (invOpenDenom: float)
        (tmW: float)
        (oppW: float)
        (progW: float)
        (openW: float)
        : int =
        if candCount <= 1 then
            0
        elif
            Vector256.IsHardwareAccelerated
            && Avx.IsSupported
            && candCount <= 16
            && candX32.Length >= 16
            && candY32.Length >= 16
            && candX64.Length >= 16
        then
            let twoVecs = candCount > 8
            let cx0 = Vector256.LoadUnsafe(&MemoryMarshal.GetArrayDataReference(candX32), 0un)
            let cy0 = Vector256.LoadUnsafe(&MemoryMarshal.GetArrayDataReference(candY32), 0un)

            let cx1 =
                if twoVecs then
                    Vector256.LoadUnsafe(&MemoryMarshal.GetArrayDataReference(candX32), 8un)
                else
                    Vector256<float32>.Zero

            let cy1 =
                if twoVecs then
                    Vector256.LoadUnsafe(&MemoryMarshal.GetArrayDataReference(candY32), 8un)
                else
                    Vector256<float32>.Zero

            let mutable minTm0 = Vector256.Create(Single.MaxValue)
            let mutable minTm1 = Vector256.Create(Single.MaxValue)

            for j = 0 to tmCount - 1 do
                if j <> excludedTmIdx then
                    let vx = Vector256.Create(tmX[j])
                    let vy = Vector256.Create(tmY[j])
                    let dx0 = cx0 - vx
                    let dy0 = cy0 - vy
                    minTm0 <- Vector256.Min(minTm0, dx0 * dx0 + dy0 * dy0)

                    if twoVecs then
                        let dx1 = cx1 - vx
                        let dy1 = cy1 - vy
                        minTm1 <- Vector256.Min(minTm1, dx1 * dx1 + dy1 * dy1)

            let mutable minOpp0 = Vector256.Create(Single.MaxValue)
            let mutable minOpp1 = Vector256.Create(Single.MaxValue)

            for j = 0 to oppCount - 1 do
                let vx = Vector256.Create(oppX[j])
                let vy = Vector256.Create(oppY[j])
                let dx0 = cx0 - vx
                let dy0 = cy0 - vy
                minOpp0 <- Vector256.Min(minOpp0, dx0 * dx0 + dy0 * dy0)

                if twoVecs then
                    let dx1 = cx1 - vx
                    let dy1 = cy1 - vy
                    minOpp1 <- Vector256.Min(minOpp1, dx1 * dx1 + dy1 * dy1)

            let hasOpps = oppCount > 0
            let vMaxF32 = Vector256.Create(float Single.MaxValue)
            let vMaxF64 = Vector256.Create(Double.MaxValue)
            let vZero = Vector256<float>.Zero
            let vOne = Vector256.Create(1.0)
            let vNegOne = Vector256.Create(-1.0)
            let vHalf = Vector256.Create(0.5)
            let vMinTm = Vector256.Create(minTmDist)
            let vInvSpread = Vector256.Create(invSpreadDenom)
            let vInvAvoid = Vector256.Create(invAvoidDenom)
            let vInvProg = Vector256.Create(invProgressDenom)
            let vInvOpen = Vector256.Create(invOpenDenom)
            let vTmW = Vector256.Create(tmW)
            let vOppW = Vector256.Create(oppW)
            let vProgW = Vector256.Create(progW)
            let vOpenW = Vector256.Create(openW)

            let mutable bestIdx = 0
            let mutable bestScore = Double.NegativeInfinity

            // One loop instead of local inline functions: those are heap objects in an unoptimised build.
            for chunk = 0 to (candCount - 1) / 4 do
                let baseIdx = chunk * 4
                let minTm = if chunk < 2 then minTm0 else minTm1
                let minOpp = if chunk < 2 then minOpp0 else minOpp1
                let upper = chunk &&& 1 = 1

                let tm64 =
                    Avx.ConvertToVector256Double(if upper then minTm.GetUpper() else minTm.GetLower())

                let dOur =
                    Vector256.ConditionalSelect(Vector256.Equals(tm64, vMaxF32), vMaxF64, Vector256.Sqrt(tm64))

                let opp64 =
                    Avx.ConvertToVector256Double(if upper then minOpp.GetUpper() else minOpp.GetLower())

                let dOpp =
                    Vector256.ConditionalSelect(Vector256.Equals(opp64, vMaxF32), vMaxF64, Vector256.Sqrt(opp64))

                let spread = clampVec64 vZero vOne ((dOur - vMinTm) * vInvSpread)

                let avoid =
                    if hasOpps then
                        clampVec64 vZero vOne (dOpp * vInvAvoid)
                    else
                        vOne

                let x64 =
                    Vector256.LoadUnsafe(&MemoryMarshal.GetArrayDataReference(candX64), unativeint baseIdx)

                let progress = clampVec64 vZero vOne (vHalf + x64 * vInvProg)
                let openness = clampVec64 vNegOne vOne ((dOpp - dOur) * vInvOpen)

                let scores =
                    ((vTmW * spread + vOppW * avoid) + vProgW * progress) + vOpenW * openness

                let limit = min 4 (candCount - baseIdx)
                let s0 = scores.GetElement 0

                if s0 > bestScore then
                    bestScore <- s0
                    bestIdx <- baseIdx

                if limit > 1 then
                    let s1 = scores.GetElement 1

                    if s1 > bestScore then
                        bestScore <- s1
                        bestIdx <- baseIdx + 1

                if limit > 2 then
                    let s2 = scores.GetElement 2

                    if s2 > bestScore then
                        bestScore <- s2
                        bestIdx <- baseIdx + 2

                if limit > 3 then
                    let s3 = scores.GetElement 3

                    if s3 > bestScore then
                        bestScore <- s3
                        bestIdx <- baseIdx + 3

            bestIdx
        else
            let hasOpps = oppCount > 0
            let mutable bestIdx = 0
            let mutable bestScore = Double.NegativeInfinity

            for k = 0 to candCount - 1 do
                let dOurSq = minDistSq32 tmCount tmX tmY excludedTmIdx candX32[k] candY32[k]

                let dOur =
                    if dOurSq = Single.MaxValue then
                        Double.MaxValue
                    else
                        sqrt (float dOurSq)

                let spread = max 0.0 (min 1.0 ((dOur - minTmDist) * invSpreadDenom))
                let dOppSq = minDistSq32 oppCount oppX oppY -1 candX32[k] candY32[k]

                let dOpp =
                    if dOppSq = Single.MaxValue then
                        Double.MaxValue
                    else
                        sqrt (float dOppSq)

                let avoid =
                    if hasOpps then
                        max 0.0 (min 1.0 (dOpp * invAvoidDenom))
                    else
                        1.0

                let progress = max 0.0 (min 1.0 (0.5 + candX64[k] * invProgressDenom))
                let openness = max -1.0 (min 1.0 ((dOpp - dOur) * invOpenDenom))
                let score = ((tmW * spread + oppW * avoid) + progW * progress) + openW * openness

                if score > bestScore then
                    bestScore <- score
                    bestIdx <- k

            bestIdx

    /// Computes squared distances from `(qx, qy)` to `(xs[0..count-1], ys[0..count-1])` into `outDistSq`
    /// (setting `Single.MaxValue` for `excludeIndex` and padded lanes) and returns the lowest index with minimum distance
    /// (or -1 if none). `xs`, `ys` and `outDistSq` must be padded to a multiple of 8 >= `count`.
    let distSqAndNearest32
        (count: int)
        (xs: float32[])
        (ys: float32[])
        (excludeIndex: int)
        (qx: float32)
        (qy: float32)
        (outDistSq: float32[])
        : int =
        if count <= 0 || (count = 1 && excludeIndex = 0) then
            -1
        elif Vector256.IsHardwareAccelerated && count <= 16 then
            let maxVec = Vector256.Create(Single.MaxValue)
            let vqx = Vector256.Create(qx)
            let vqy = Vector256.Create(qy)
            let countVec = Vector256.Create(count)
            let exclVec = Vector256.Create(excludeIndex)
            let lanes0 = Vector256.Create(0, 1, 2, 3, 4, 5, 6, 7)

            let valid0 =
                Vector256.AndNot(Vector256.LessThan(lanes0, countVec), Vector256.Equals(lanes0, exclVec)).AsSingle()

            let dx0 = vqx - Vector256.LoadUnsafe(&MemoryMarshal.GetArrayDataReference(xs), 0un)
            let dy0 = vqy - Vector256.LoadUnsafe(&MemoryMarshal.GetArrayDataReference(ys), 0un)
            let d0 = Vector256.ConditionalSelect(valid0, dx0 * dx0 + dy0 * dy0, maxVec)
            d0.StoreUnsafe(&MemoryMarshal.GetArrayDataReference(outDistSq), 0un)

            if count <= 8 then
                let minVal = horizontalMin32 d0

                if minVal = Single.MaxValue then
                    -1
                else
                    let eq =
                        Vector256.ExtractMostSignificantBits(Vector256.Equals(d0, Vector256.Create(minVal)))

                    BitOperations.TrailingZeroCount(eq)
            else
                let lanes1 = Vector256.Create(8, 9, 10, 11, 12, 13, 14, 15)

                let valid1 =
                    Vector256.AndNot(Vector256.LessThan(lanes1, countVec), Vector256.Equals(lanes1, exclVec)).AsSingle()

                let dx1 = vqx - Vector256.LoadUnsafe(&MemoryMarshal.GetArrayDataReference(xs), 8un)
                let dy1 = vqy - Vector256.LoadUnsafe(&MemoryMarshal.GetArrayDataReference(ys), 8un)
                let d1 = Vector256.ConditionalSelect(valid1, dx1 * dx1 + dy1 * dy1, maxVec)
                d1.StoreUnsafe(&MemoryMarshal.GetArrayDataReference(outDistSq), 8un)

                let minVal = horizontalMin32 (Vector256.Min(d0, d1))

                if minVal = Single.MaxValue then
                    -1
                else
                    let vMin = Vector256.Create(minVal)
                    let eq0 = Vector256.ExtractMostSignificantBits(Vector256.Equals(d0, vMin))
                    let eq1 = Vector256.ExtractMostSignificantBits(Vector256.Equals(d1, vMin))
                    BitOperations.TrailingZeroCount(eq0 ||| (eq1 <<< 8))
        else
            let mutable bestIdx = -1
            let mutable bestSq = Single.MaxValue

            for i = 0 to count - 1 do
                if i = excludeIndex then
                    outDistSq[i] <- Single.MaxValue
                else
                    let dx = qx - xs[i]
                    let dy = qy - ys[i]
                    let d2 = dx * dx + dy * dy
                    outDistSq[i] <- d2

                    if d2 < bestSq then
                        bestSq <- d2
                        bestIdx <- i

            bestIdx

    /// Returns a 32-bit bitmask of indices `0 .. count-1` whose entry in `distSq` is strictly less than `boundSq`.
    /// `distSq` must be padded to a multiple of 8 >= `count` (with `Single.MaxValue` on excluded/padded lanes).
    let maskLessThan32 (count: int) (distSq: float32[]) (boundSq: float32) : uint32 =
        if count <= 0 then
            0u
        elif Vector256.IsHardwareAccelerated && count <= 16 then
            let vBound = Vector256.Create(boundSq)
            let d0 = Vector256.LoadUnsafe(&MemoryMarshal.GetArrayDataReference(distSq), 0un)
            let m0 = Vector256.ExtractMostSignificantBits(Vector256.LessThan(d0, vBound))

            let raw =
                if count <= 8 then
                    m0
                else
                    let d1 = Vector256.LoadUnsafe(&MemoryMarshal.GetArrayDataReference(distSq), 8un)

                    m0
                    ||| (Vector256.ExtractMostSignificantBits(Vector256.LessThan(d1, vBound)) <<< 8)

            raw &&& ((1u <<< count) - 1u)
        else
            let mutable mask = 0u

            for i = 0 to count - 1 do
                if distSq[i] < boundSq then
                    mask <- mask ||| (1u <<< i)

            mask

    /// 4-wide AVX2 double-precision point-to-segment corridor test: true when any `(px[i], py[i])` for `i < count`
    /// projects onto `(ax, ay) + t * (dx, dy)` with `tMin < t < tMax` and squared perpendicular distance `<= radiusSq`.
    /// Bit-for-bit IEEE-754 identical to scalar float64. `px` and `py` must be padded to a multiple of 4 >= `count`.
    let anyPointNearSegment64
        (count: int)
        (px: float[])
        (py: float[])
        (ax: float)
        (ay: float)
        (dx: float)
        (dy: float)
        (len2: float)
        (tMin: float)
        (tMax: float)
        (radiusSq: float)
        : bool =
        if count <= 0 then
            false
        elif Vector256.IsHardwareAccelerated then
            let vAx = Vector256.Create(ax)
            let vAy = Vector256.Create(ay)
            let vDx = Vector256.Create(dx)
            let vDy = Vector256.Create(dy)
            let vLen2 = Vector256.Create(len2)
            let vTMin = Vector256.Create(tMin)
            let vTMax = Vector256.Create(tMax)
            let vRadSq = Vector256.Create(radiusSq)
            let mutable pxRef = &MemoryMarshal.GetArrayDataReference(px)
            let mutable pyRef = &MemoryMarshal.GetArrayDataReference(py)
            let mutable found = false
            let mutable i = 0

            while not found && i < count do
                let off = unativeint i
                let ox = Vector256.LoadUnsafe(&pxRef, off) - vAx
                let oy = Vector256.LoadUnsafe(&pyRef, off) - vAy
                let t = (ox * vDx + oy * vDy) / vLen2

                let inRange =
                    Vector256.BitwiseAnd(Vector256.GreaterThan(t, vTMin), Vector256.LessThan(t, vTMax))

                if Vector256.ExtractMostSignificantBits(inRange) <> 0u then
                    let ex = ox - t * vDx
                    let ey = oy - t * vDy
                    let distSq = ex * ex + ey * ey
                    let hit = Vector256.BitwiseAnd(inRange, Vector256.LessThanOrEqual(distSq, vRadSq))
                    let rem = count - i
                    let validMask = if rem >= 4 then 0xFu else (1u <<< rem) - 1u

                    if (Vector256.ExtractMostSignificantBits(hit) &&& validMask) <> 0u then
                        found <- true

                i <- i + 4

            found
        else
            let mutable found = false
            let mutable i = 0

            while not found && i < count do
                let ox = px[i] - ax
                let oy = py[i] - ay
                let t = (ox * dx + oy * dy) / len2

                if t > tMin && t < tMax then
                    let ex = ox - t * dx
                    let ey = oy - t * dy

                    if ex * ex + ey * ey <= radiusSq then
                        found <- true

                i <- i + 1

            found

    // At module level because a local inline closure is a heap object in an unoptimised build.
    let inline private hitChunk
        (vTMin: Vector256<float>)
        (vTMax: Vector256<float>)
        (vRadSq: Vector256<float>)
        (ox: Vector256<float>)
        (oy: Vector256<float>)
        (vDx: Vector256<float>)
        (vDy: Vector256<float>)
        (vLen2: Vector256<float>)
        (validMask: uint32)
        =
        let t = (ox * vDx + oy * vDy) / vLen2

        let inRange =
            Vector256.BitwiseAnd(Vector256.GreaterThan(t, vTMin), Vector256.LessThan(t, vTMax))

        if (Vector256.ExtractMostSignificantBits(inRange) &&& validMask) <> 0u then
            let ex = ox - t * vDx
            let ey = oy - t * vDy

            let hit =
                Vector256.BitwiseAnd(inRange, Vector256.LessThanOrEqual(ex * ex + ey * ey, vRadSq))

            (Vector256.ExtractMostSignificantBits(hit) &&& validMask) <> 0u
        else
            false

    /// Batched 4-wide AVX2 double-precision corridor test from a single origin `(ax, ay)` to `segCount <= 32` endpoints
    /// `(bx[k], by[k])`. Preloads `(obsX - ax, obsY - ay)` into YMM registers once when `obsCount <= 12` and returns
    /// a bitmask where bit `k` is set iff segment `k` has `len2 >= minLen2` and any obstacle lies inside `(tMin, tMax)`
    /// within `radiusSq`. Bit-for-bit IEEE-754 identical to scalar `anyPointNearSegment64`.
    let anyPointNearSegmentsFromOrigin64
        (obsCount: int)
        (obsX: float[])
        (obsY: float[])
        (ax: float)
        (ay: float)
        (segCount: int)
        (bx: float[])
        (by: float[])
        (minLen2: float)
        (tMin: float)
        (tMax: float)
        (radiusSq: float)
        : uint32 =
        if obsCount <= 0 || segCount <= 0 then
            0u
        elif
            Vector256.IsHardwareAccelerated
            && obsCount <= 12
            && obsX.Length >= 12
            && obsY.Length >= 12
        then
            let vAx = Vector256.Create(ax)
            let vAy = Vector256.Create(ay)
            let vTMin = Vector256.Create(tMin)
            let vTMax = Vector256.Create(tMax)
            let vRadSq = Vector256.Create(radiusSq)
            let mutable pxRef = &MemoryMarshal.GetArrayDataReference(obsX)
            let mutable pyRef = &MemoryMarshal.GetArrayDataReference(obsY)

            let ox0 = Vector256.LoadUnsafe(&pxRef, 0un) - vAx
            let oy0 = Vector256.LoadUnsafe(&pyRef, 0un) - vAy
            let m0 = if obsCount >= 4 then 0xFu else (1u <<< obsCount) - 1u

            let has1 = obsCount > 4

            let ox1 =
                if has1 then
                    Vector256.LoadUnsafe(&pxRef, 4un) - vAx
                else
                    Vector256<float>.Zero

            let oy1 =
                if has1 then
                    Vector256.LoadUnsafe(&pyRef, 4un) - vAy
                else
                    Vector256<float>.Zero

            let m1 =
                if obsCount >= 8 then 0xFu
                elif has1 then (1u <<< (obsCount - 4)) - 1u
                else 0u

            let has2 = obsCount > 8

            let ox2 =
                if has2 then
                    Vector256.LoadUnsafe(&pxRef, 8un) - vAx
                else
                    Vector256<float>.Zero

            let oy2 =
                if has2 then
                    Vector256.LoadUnsafe(&pyRef, 8un) - vAy
                else
                    Vector256<float>.Zero

            let m2 =
                if obsCount >= 12 then 0xFu
                elif has2 then (1u <<< (obsCount - 8)) - 1u
                else 0u

            let mutable mask = 0u

            for k = 0 to segCount - 1 do
                let dx = bx[k] - ax
                let dy = by[k] - ay
                let len2 = dx * dx + dy * dy

                if len2 >= minLen2 then
                    let vDx = Vector256.Create(dx)
                    let vDy = Vector256.Create(dy)
                    let vLen2 = Vector256.Create(len2)

                    let blocked =
                        hitChunk vTMin vTMax vRadSq ox0 oy0 vDx vDy vLen2 m0
                        || (has1 && hitChunk vTMin vTMax vRadSq ox1 oy1 vDx vDy vLen2 m1)
                        || (has2 && hitChunk vTMin vTMax vRadSq ox2 oy2 vDx vDy vLen2 m2)

                    if blocked then
                        mask <- mask ||| (1u <<< k)

            mask
        else
            let mutable mask = 0u

            for k = 0 to segCount - 1 do
                let dx = bx[k] - ax
                let dy = by[k] - ay
                let len2 = dx * dx + dy * dy

                if
                    len2 >= minLen2
                    && anyPointNearSegment64 obsCount obsX obsY ax ay dx dy len2 tMin tMax radiusSq
                then
                    mask <- mask ||| (1u <<< k)

            mask

    /// 4-wide AVX2 double-precision 3-way weighted blend of float32 `(s0, s1, s2)` channels with clamp and optional
    /// post-clamp X offset, written as interleaved `(x, y)` pairs into `outXY` (length >= `2 * count`).
    /// Preserves exact `((0.0 + float s0 * w0) + float s1 * w1) + float s2 * w2` IEEE-754 summation order.
    let blend3ClampedInterleaved2D64
        (count: int)
        (s0X: float32[])
        (s0Y: float32[])
        (w0: float)
        (s1X: float32[])
        (s1Y: float32[])
        (w1: float)
        (s2X: float32[])
        (s2Y: float32[])
        (w2: float)
        (minX: float)
        (maxX: float)
        (addX: float)
        (minY: float)
        (maxY: float)
        (outXY: Span<float>)
        : unit =
        let mutable i = 0

        if Vector256.IsHardwareAccelerated && Avx.IsSupported && count >= 4 then
            let vw0 = Vector256.Create(w0)
            let vw1 = Vector256.Create(w1)
            let vw2 = Vector256.Create(w2)
            let vMinX = Vector256.Create(minX)
            let vMaxX = Vector256.Create(maxX)
            let vAddX = Vector256.Create(addX)
            let vMinY = Vector256.Create(minY)
            let vMaxY = Vector256.Create(maxY)
            let vZero = Vector256<float>.Zero
            let mutable r0X = &MemoryMarshal.GetArrayDataReference(s0X)
            let mutable r0Y = &MemoryMarshal.GetArrayDataReference(s0Y)
            let mutable r1X = &MemoryMarshal.GetArrayDataReference(s1X)
            let mutable r1Y = &MemoryMarshal.GetArrayDataReference(s1Y)
            let mutable r2X = &MemoryMarshal.GetArrayDataReference(s2X)
            let mutable r2Y = &MemoryMarshal.GetArrayDataReference(s2Y)
            let mutable rOut = &MemoryMarshal.GetReference(outXY)

            while i + 4 <= count do
                let off = unativeint i
                let x0 = Avx.ConvertToVector256Double(Vector128.LoadUnsafe(&r0X, off))
                let x1 = Avx.ConvertToVector256Double(Vector128.LoadUnsafe(&r1X, off))
                let x2 = Avx.ConvertToVector256Double(Vector128.LoadUnsafe(&r2X, off))
                let sx = ((vZero + x0 * vw0) + x1 * vw1) + x2 * vw2
                let cx = Vector256.Min(vMaxX, Vector256.Max(vMinX, sx)) + vAddX

                let y0 = Avx.ConvertToVector256Double(Vector128.LoadUnsafe(&r0Y, off))
                let y1 = Avx.ConvertToVector256Double(Vector128.LoadUnsafe(&r1Y, off))
                let y2 = Avx.ConvertToVector256Double(Vector128.LoadUnsafe(&r2Y, off))
                let sy = ((vZero + y0 * vw0) + y1 * vw1) + y2 * vw2
                let cy = Vector256.Min(vMaxY, Vector256.Max(vMinY, sy))

                let lo = Avx.UnpackLow(cx, cy)
                let hi = Avx.UnpackHigh(cx, cy)
                let p01 = Avx.Permute2x128(lo, hi, 0x20uy)
                let p23 = Avx.Permute2x128(lo, hi, 0x31uy)
                let outOff = unativeint (i * 2)
                p01.StoreUnsafe(&rOut, outOff)
                p23.StoreUnsafe(&rOut, outOff + 4un)
                i <- i + 4

        while i < count do
            let sx = ((0.0 + float s0X[i] * w0) + float s1X[i] * w1) + float s2X[i] * w2
            let sy = ((0.0 + float s0Y[i] * w0) + float s1Y[i] * w1) + float s2Y[i] * w2

            let cx =
                (if sx < minX then minX
                 elif sx > maxX then maxX
                 else sx)
                + addX

            let cy =
                if sy < minY then minY
                elif sy > maxY then maxY
                else sy

            let outIdx = i * 2
            outXY[outIdx] <- cx
            outXY[outIdx + 1] <- cy
            i <- i + 1

    /// 4-wide AVX2 double-precision scan for the smallest index `n` in `[startStep .. endStepInclusive]`
    /// satisfying `(px - xs[n])^2 + (py - ys[n])^2 <= reachesSq[n]`, or `-1` if none matches.
    /// Bit-for-bit IEEE-754 identical to scalar step-by-step search.
    let firstStepWithinReach64
        (startStep: int)
        (endStepInclusive: int)
        (xs: float[])
        (ys: float[])
        (reachesSq: float[])
        (px: float)
        (py: float)
        : int =
        let mutable n = startStep
        let mutable found = -1

        if Vector256.IsHardwareAccelerated && n + 3 <= endStepInclusive then
            let vPx = Vector256.Create(px)
            let vPy = Vector256.Create(py)
            let mutable xRef = &MemoryMarshal.GetArrayDataReference(xs)
            let mutable yRef = &MemoryMarshal.GetArrayDataReference(ys)
            let mutable rRef = &MemoryMarshal.GetArrayDataReference(reachesSq)

            while found < 0 && n + 3 <= endStepInclusive do
                let off = unativeint n
                let dx = vPx - Vector256.LoadUnsafe(&xRef, off)
                let dy = vPy - Vector256.LoadUnsafe(&yRef, off)
                let rSq = Vector256.LoadUnsafe(&rRef, off)

                let bits =
                    Vector256.ExtractMostSignificantBits(Vector256.LessThanOrEqual(dx * dx + dy * dy, rSq))

                if bits <> 0u then
                    found <- n + BitOperations.TrailingZeroCount(bits)
                else
                    n <- n + 4

        while found < 0 && n <= endStepInclusive do
            let dx = px - xs[n]
            let dy = py - ys[n]

            if dx * dx + dy * dy <= reachesSq[n] then
                found <- n
            else
                n <- n + 1

        found
