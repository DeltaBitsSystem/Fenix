namespace Fenix.Engine.Core

open System
open System.Runtime.InteropServices
open System.Runtime.Intrinsics

/// Two-level AABB-pruned nearest-neighbor feature index with 8-float SIMD-padded rows.
/// Exact equivalence to a full masked L2 scan, allocation-free at query time.
type MotionFeatureIndex =
    { Dimensions: int
      PaddedStride: int
      ChunkSize: int
      GroupSize: int
      Values: float32[]
      Candidates: int[]
      ChunkMin: float32[]
      ChunkMax: float32[]
      GroupMin: float32[]
      GroupMax: float32[] }

module MotionFeatureIndex =

    let private pad8 (n: int) = ((max 1 n + 7) / 8) * 8

    /// Packs `values` (row-major, `dimensions` floats per frame) into 8-float padded rows
    /// and builds tight 2-level AABB bounds over `candidates`.
    let create
        (dimensions: int)
        (values: float32[])
        (candidates: int[])
        (chunkSize: int)
        (groupSize: int)
        : MotionFeatureIndex =
        if dimensions <= 0 then
            invalidArg (nameof dimensions) "dimensions must be positive."

        if values.Length % dimensions <> 0 then
            invalidArg (nameof values) "values length must be a multiple of dimensions."

        let stride = pad8 dimensions
        let frameCount = values.Length / dimensions
        let paddedValues = Array.zeroCreate<float32> (frameCount * stride)

        for frame = 0 to frameCount - 1 do
            let src = frame * dimensions
            let dst = frame * stride

            for dim = 0 to dimensions - 1 do
                paddedValues[dst + dim] <- values[src + dim]

        let chunks =
            if candidates.Length = 0 then
                0
            else
                (candidates.Length + chunkSize - 1) / chunkSize

        let groups =
            if chunks = 0 then
                0
            else
                (chunks + groupSize - 1) / groupSize

        let chunkMin = Array.create (chunks * stride) Single.PositiveInfinity
        let chunkMax = Array.create (chunks * stride) Single.NegativeInfinity
        let groupMin = Array.create (groups * stride) Single.PositiveInfinity
        let groupMax = Array.create (groups * stride) Single.NegativeInfinity

        for chunk = 0 to chunks - 1 do
            let first = chunk * chunkSize
            let last = min candidates.Length (first + chunkSize) - 1
            let cBase = chunk * stride

            for index = first to last do
                let row = candidates[index] * stride

                for dim = 0 to dimensions - 1 do
                    let v = paddedValues[row + dim]

                    if v < chunkMin[cBase + dim] then
                        chunkMin[cBase + dim] <- v

                    if v > chunkMax[cBase + dim] then
                        chunkMax[cBase + dim] <- v

            for dim = dimensions to stride - 1 do
                chunkMin[cBase + dim] <- 0.0f
                chunkMax[cBase + dim] <- 0.0f

            let group = chunk / groupSize
            let gBase = group * stride

            for dim = 0 to stride - 1 do
                if chunkMin[cBase + dim] < groupMin[gBase + dim] then
                    groupMin[gBase + dim] <- chunkMin[cBase + dim]

                if chunkMax[cBase + dim] > groupMax[gBase + dim] then
                    groupMax[gBase + dim] <- chunkMax[cBase + dim]

        { Dimensions = dimensions
          PaddedStride = stride
          ChunkSize = chunkSize
          GroupSize = groupSize
          Values = paddedValues
          Candidates = candidates
          ChunkMin = chunkMin
          ChunkMax = chunkMax
          GroupMin = groupMin
          GroupMax = groupMax }

    let private boundScalar
        (lower: float32[])
        (upper: float32[])
        (block: int)
        (stride: int)
        (d: int)
        (query: float32[])
        (mask: float32[])
        (limit: float32)
        =
        let mutable total = 0.0f
        let mutable dim = 0
        let bBase = block * stride

        while dim < d && total < limit do
            let q = query[dim]
            let lo = lower[bBase + dim]
            let hi = upper[bBase + dim]

            let gap =
                if q < lo then lo - q
                elif q > hi then q - hi
                else 0.0f

            total <- total + mask[dim] * gap * gap
            dim <- dim + 1

        total

    let private boundSimd
        (lower: float32[])
        (upper: float32[])
        (block: int)
        (stride: int)
        (query: float32[])
        (mask: float32[])
        =
        let mutable loRef = &MemoryMarshal.GetArrayDataReference(lower)
        let mutable hiRef = &MemoryMarshal.GetArrayDataReference(upper)
        let mutable qRef = &MemoryMarshal.GetArrayDataReference(query)
        let mutable mRef = &MemoryMarshal.GetArrayDataReference(mask)
        let bBase = block * stride
        let mutable acc = Vector256<float32>.Zero
        let zeros = Vector256<float32>.Zero
        let mutable dim = 0

        while dim < stride do
            let q = Vector256.LoadUnsafe(&qRef, unativeint dim)
            let lo = Vector256.LoadUnsafe(&loRef, unativeint (bBase + dim))
            let hi = Vector256.LoadUnsafe(&hiRef, unativeint (bBase + dim))
            let m = Vector256.LoadUnsafe(&mRef, unativeint dim)
            let below = Vector256.Max(zeros, lo - q)
            let above = Vector256.Max(zeros, q - hi)
            let gap = below + above
            acc <- acc + m * gap * gap
            dim <- dim + 8

        Vector256.Sum(acc)

    let private costSimd (values: float32[]) (row: int) (stride: int) (query: float32[]) (mask: float32[]) =
        let mutable vRef = &MemoryMarshal.GetArrayDataReference(values)
        let mutable qRef = &MemoryMarshal.GetArrayDataReference(query)
        let mutable mRef = &MemoryMarshal.GetArrayDataReference(mask)
        let mutable acc = Vector256<float32>.Zero
        let mutable dim = 0

        while dim < stride do
            let q = Vector256.LoadUnsafe(&qRef, unativeint dim)
            let v = Vector256.LoadUnsafe(&vRef, unativeint (row + dim))
            let m = Vector256.LoadUnsafe(&mRef, unativeint dim)
            let delta = q - v
            acc <- acc + m * delta * delta
            dim <- dim + 8

        Vector256.Sum(acc)

    /// Exact nearest candidate under the masked L2 cost among those cheaper than `limit` (`-1` when none).
    /// `queryPadded` and `maskPadded` must have length >= `index.PaddedStride` with tail lanes zeroed.
    let search (index: MotionFeatureIndex) (queryPadded: float32[]) (maskPadded: float32[]) (limit: float32) =
        let stride = index.PaddedStride
        let d = index.Dimensions
        let chunks = index.ChunkMin.Length / stride
        let groups = index.GroupMin.Length / stride
        let mutable best = -1
        let mutable bestCost = limit

        if Vector256.IsHardwareAccelerated then
            for group = 0 to groups - 1 do
                if boundSimd index.GroupMin index.GroupMax group stride queryPadded maskPadded < bestCost then
                    let lastChunk = min chunks ((group + 1) * index.GroupSize) - 1

                    for chunk = group * index.GroupSize to lastChunk do
                        if boundSimd index.ChunkMin index.ChunkMax chunk stride queryPadded maskPadded < bestCost then
                            let last = min index.Candidates.Length ((chunk + 1) * index.ChunkSize) - 1

                            for i = chunk * index.ChunkSize to last do
                                let frame = index.Candidates[i]
                                let c = costSimd index.Values (frame * stride) stride queryPadded maskPadded

                                if c < bestCost then
                                    bestCost <- c
                                    best <- frame
        else
            for group = 0 to groups - 1 do
                if
                    boundScalar index.GroupMin index.GroupMax group stride d queryPadded maskPadded bestCost < bestCost
                then
                    let lastChunk = min chunks ((group + 1) * index.GroupSize) - 1

                    for chunk = group * index.GroupSize to lastChunk do
                        if
                            boundScalar index.ChunkMin index.ChunkMax chunk stride d queryPadded maskPadded bestCost < bestCost
                        then
                            let last = min index.Candidates.Length ((chunk + 1) * index.ChunkSize) - 1

                            for i = chunk * index.ChunkSize to last do
                                let frame = index.Candidates[i]
                                let row = frame * stride
                                let mutable c = 0.0f
                                let mutable dim = 0

                                while dim < d && c < bestCost do
                                    let delta = queryPadded[dim] - index.Values[row + dim]
                                    c <- c + maskPadded[dim] * delta * delta
                                    dim <- dim + 1

                                if c < bestCost then
                                    bestCost <- c
                                    best <- frame

        struct (best, bestCost)

    /// Masked L2 cost for a single frame in `index`.
    let cost (index: MotionFeatureIndex) (queryPadded: float32[]) (maskPadded: float32[]) (frame: int) : float32 =
        let stride = index.PaddedStride
        let row = frame * stride

        if Vector256.IsHardwareAccelerated then
            costSimd index.Values row stride queryPadded maskPadded
        else
            let mutable total = 0.0f

            for dim = 0 to index.Dimensions - 1 do
                let delta = queryPadded[dim] - index.Values[row + dim]
                total <- total + maskPadded[dim] * delta * delta

            total
