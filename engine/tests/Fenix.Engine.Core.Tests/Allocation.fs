module Fenix.Engine.Core.Tests.Allocation

open System

/// Bytes the current thread allocates while running `action` `iterations` times, after a warm-up
/// run that pays for JIT and static initialization.
let measure (iterations: int) (action: unit -> unit) =
    action ()
    action ()
    let before = GC.GetAllocatedBytesForCurrentThread()

    for _ in 1..iterations do
        action ()

    GC.GetAllocatedBytesForCurrentThread() - before
