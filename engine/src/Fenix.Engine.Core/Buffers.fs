namespace Fenix.Engine.Core

open System
open System.Diagnostics

/// Fixed-capacity circular buffer with zero heap allocations after construction.
[<Sealed>]
type RingBuffer<'T>(capacity: int) =
    let cap = max 1 capacity
    let items = Array.zeroCreate<'T> cap
    let mutable writeIndex = 0
    let mutable count = 0

    member _.Capacity = cap
    member _.Count = count

    member _.Clear() =
        writeIndex <- 0
        count <- 0

    member _.Push(value: 'T) =
        items[writeIndex] <- value
        writeIndex <- (writeIndex + 1) % cap

        if count < cap then
            count <- count + 1

    member _.IsFull = count = cap

    /// `logicalIndex` 0 is the oldest item currently in the buffer.
    member _.Item
        with get (logicalIndex: int) =
            if logicalIndex < 0 || logicalIndex >= count then
                raise (
                    ArgumentOutOfRangeException(nameof logicalIndex, logicalIndex, $"The buffer holds {count} items.")
                )

            let start = if count < cap then 0 else writeIndex
            items[(start + logicalIndex) % cap]

    /// The most recently pushed item.
    member _.Newest =
        if count = 0 then
            invalidOp "The buffer is empty."

        items[(writeIndex + cap - 1) % cap]

    /// Copies the items oldest first into `destination`; returns how many were copied.
    member _.CopyTo(destination: Span<'T>) =
        let start = if count < cap then 0 else writeIndex
        let copied = min count destination.Length

        for index in 0 .. copied - 1 do
            destination[index] <- items[(start + index) % cap]

        copied

/// Zero-allocation phase timing accumulator using `Stopwatch.GetTimestamp()`.
[<Sealed>]
type PhaseProfiler(phaseCount: int) =
    let n = max 1 phaseCount
    let ticks = Array.zeroCreate<int64> n
    let counts = Array.zeroCreate<int64> n

    member _.PhaseCount = n

    member _.Reset() =
        Array.Clear(ticks, 0, n)
        Array.Clear(counts, 0, n)

    member _.Begin() : int64 = Stopwatch.GetTimestamp()

    member _.End(phaseIndex: int, startTimestamp: int64) =
        if phaseIndex < 0 || phaseIndex >= n then
            raise (ArgumentOutOfRangeException(nameof phaseIndex, phaseIndex, $"Phases run from 0 to {n - 1}."))

        let elapsed = Stopwatch.GetTimestamp() - startTimestamp
        ticks[phaseIndex] <- ticks[phaseIndex] + elapsed
        counts[phaseIndex] <- counts[phaseIndex] + 1L

    member _.TotalMilliseconds(phaseIndex: int) : float =
        float ticks[phaseIndex] * 1000.0 / float Stopwatch.Frequency

    member _.CallCount(phaseIndex: int) : int64 = counts[phaseIndex]
