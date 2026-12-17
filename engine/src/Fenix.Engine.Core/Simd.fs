namespace Fenix.Engine.Core

open System
open System.Numerics
open System.Runtime.InteropServices
open System.Runtime.Intrinsics

/// AVX2 / Vector256<float32> data-parallel kernels over padded SoA arrays.
/// Every kernel falls back cleanly to scalar when Vector256 is not hardware accelerated.
module Simd =

    let inline padCount8 (n: int) = ((max 1 n + 7) / 8) * 8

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
        if count < 0 || count > 64 then
            invalidArg (nameof count) $"A 64-bit pair mask holds at most 64 bodies, got {count}."

        let padded = padCount8 count

        if startX.Length < padded || startY.Length < padded || reachCache.Length < padded then
            invalidArg (nameof startX) $"Inputs must be padded to {padded} elements."

        if pairCandidates.Length < count then
            invalidArg (nameof pairCandidates) $"The mask array needs {count} entries."

        if Vector256.IsHardwareAccelerated && count > 0 then
            let mutable xRef = &MemoryMarshal.GetArrayDataReference(startX)
            let mutable yRef = &MemoryMarshal.GetArrayDataReference(startY)
            let mutable rRef = &MemoryMarshal.GetArrayDataReference(reachCache)

            let allValid =
                if count >= 64 then
                    UInt64.MaxValue
                else
                    (1UL <<< count) - 1UL

            for a = 0 to count - 1 do
                let ax = Vector256.Create(startX[a])
                let ay = Vector256.Create(startY[a])
                let ra = Vector256.Create(reachCache[a] + margin)
                let mutable mask = 0UL
                let mutable b = ((a + 1) / 8) * 8

                while b < count do
                    let bx = Vector256.LoadUnsafe(&xRef, unativeint b)
                    let by = Vector256.LoadUnsafe(&yRef, unativeint b)
                    let rb = Vector256.LoadUnsafe(&rRef, unativeint b)
                    let dx = bx - ax
                    let dy = by - ay
                    let d2 = dx * dx + dy * dy
                    let bound = ra + rb
                    let cmp = Vector256.LessThanOrEqual(d2, bound * bound)
                    let bits = Vector256.ExtractMostSignificantBits(cmp)
                    mask <- mask ||| ((uint64 bits) <<< b)
                    b <- b + 8

                let lowerMask =
                    if a + 1 >= 64 then
                        UInt64.MaxValue
                    else
                        (1UL <<< (a + 1)) - 1UL

                pairCandidates[a] <- mask &&& allValid &&& (~~~lowerMask)
        else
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
