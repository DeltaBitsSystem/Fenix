#nowarn "9" "51"

namespace Fenix.Gpu

open System
open System.Collections.Generic
open Microsoft.FSharp.NativeInterop

type private TimerSlotState =
    | Idle
    | Recording
    | Resolved
    | Mapping
    | Mapped
    | Failed

[<Sealed>]
type private TimerSlot(readback: GpuBuffer, maxPasses: int) =
    member val State = Idle with get, set
    member val Count = 0 with get, set
    member val Names: string array = Array.zeroCreate maxPasses
    member _.Readback = readback

/// Measures GPU time per pass with timestamp queries, without ever blocking the frame. Each frame records into
/// one of several slots; a slot's results are read back asynchronously a few frames later, so `Latest` lags the
/// frame being encoded. Use `BeginFrame` once per frame, `Pass` for each pass, then `Resolve` before submission.
[<Sealed>]
type GpuPassTimer private (gpu: GpuDevice, queries: GpuQuerySet, resolve: GpuBuffer, maxPasses: int, slotCount: int) =
    let slotBytes = ((uint64 (maxPasses * 2 * sizeof<uint64>) + 255UL) / 256UL) * 256UL

    let slots =
        Array.init slotCount (fun index ->
            TimerSlot(
                gpu.CreateBuffer(
                    $"pass timer readback {index}",
                    BufferUsage.MapRead ||| BufferUsage.CopyDst,
                    slotBytes
                ),
                maxPasses
            ))

    let callbacks =
        slots
        |> Array.map (fun slot ->
            Wgpu.BufferMapCallback(fun status _ _ _ ->
                slot.State <-
                    if status = Wgpu.MapAsyncStatus.Success then
                        Mapped
                    else
                        Failed))

    let ticks: uint64 array = Array.zeroCreate (maxPasses * 2)
    let latest = Dictionary<string, float>()
    let mutable latestTotal: float voption = ValueNone
    let mutable current = -1
    let nanosecondsPerTick = float gpu.TimestampPeriod
    let mutable disposed = false

    let requestMap (slot: TimerSlot) (index: int) =
        slot.State <- Mapping

        let mutable mapping = Wgpu.BufferMapCallbackInfo()
        mapping.Mode <- Wgpu.CallbackMode.AllowSpontaneous
        mapping.Callback <- Native.callback callbacks[index]

        Wgpu.bufferMapAsync (slot.Readback.Handle, Wgpu.MapMode.Read, 0un, unativeint slotBytes, mapping)
        |> ignore

    let collect (slot: TimerSlot) =
        let pointer =
            Wgpu.bufferGetConstMappedRange (slot.Readback.Handle, 0un, unativeint slotBytes)

        if pointer <> 0n then
            ReadOnlySpan<uint64>(NativePtr.toVoidPtr (NativePtr.ofNativeInt<uint64> pointer), slot.Count * 2)
                .CopyTo(Span<uint64>(ticks))

            latest.Clear()
            let mutable total = 0.0

            for pass = 0 to slot.Count - 1 do
                let start = ticks[pass * 2]
                let finish = ticks[pass * 2 + 1]

                // A pass the driver skipped leaves zeros; it reports no time rather than a negative one.
                if finish >= start && start <> 0UL then
                    let ms = float (finish - start) * nanosecondsPerTick / 1.0e6
                    total <- total + ms
                    let name = slot.Names[pass]

                    let mutable previous = 0.0
                    latest.TryGetValue(name, &previous) |> ignore
                    latest[name] <- previous + ms

            latestTotal <- if latest.Count > 0 then ValueSome total else ValueNone

        Wgpu.bufferUnmap slot.Readback.Handle
        slot.State <- Idle

    /// None when the adapter has no timestamp queries; callers then report CPU time only.
    static member TryCreate(gpu: GpuDevice, maxPasses: int) : GpuPassTimer option =
        if not gpu.Capabilities.Timestamps || maxPasses < 1 then
            None
        else
            let slotCount = 4
            let queries = gpu.CreateTimestampQueries("pass timer", maxPasses * 2 * slotCount)
            let slotBytes = ((uint64 (maxPasses * 2 * sizeof<uint64>) + 255UL) / 256UL) * 256UL

            let resolve =
                gpu.CreateBuffer(
                    "pass timer resolve",
                    BufferUsage.QueryResolve ||| BufferUsage.CopySrc,
                    slotBytes * uint64 slotCount
                )

            Some(new GpuPassTimer(gpu, queries, resolve, maxPasses, slotCount))

    member _.NanosecondsPerTick = nanosecondsPerTick

    /// Starts recording a frame and collects any slot whose readback has arrived. A frame whose slot is still in
    /// flight goes untimed: `Pass` returns ValueNone for it.
    member _.BeginFrame() =
        if not disposed then
            gpu.Poll false

            for index = 0 to slots.Length - 1 do
                let slot = slots[index]

                match slot.State with
                | Resolved when index <> current -> requestMap slot index
                | Mapped -> collect slot
                | Failed -> slot.State <- Idle
                | _ -> ()

            current <- (current + 1) % slots.Length
            let slot = slots[current]

            match slot.State with
            | Idle
            | Recording ->
                slot.State <- Recording
                slot.Count <- 0
            | _ -> ()

    /// Query indices for the next pass named `name`; pass them to `BeginRenderPass` or `BeginComputePass`.
    member _.Pass(name: string) : PassTimestamps voption =
        if disposed || current < 0 then
            ValueNone
        else
            let slot = slots[current]

            if slot.State <> Recording || slot.Count >= maxPasses then
                ValueNone
            else
                let first = uint32 ((current * maxPasses + slot.Count) * 2)
                slot.Names[slot.Count] <- name
                slot.Count <- slot.Count + 1

                ValueSome
                    { Queries = queries
                      Begin = first
                      End = first + 1u }

    /// Records the copy of this frame's timestamps into its readback buffer; call once, after the last pass.
    member _.Resolve(encoder: GpuEncoder) =
        if not disposed && current >= 0 then
            let slot = slots[current]

            if slot.State = Recording && slot.Count > 0 then
                let offset = uint64 current * slotBytes
                let size = uint64 (slot.Count * 2 * sizeof<uint64>)

                encoder.ResolveQueries(
                    queries,
                    current * maxPasses * 2,
                    slot.Count * 2,
                    resolve,
                    offset,
                    slot.Readback,
                    size
                )

                slot.State <- Resolved

    /// GPU milliseconds of the most recently read-back frame for `name`.
    member _.Latest(name: string) : float voption =
        let mutable value = 0.0

        if latest.TryGetValue(name, &value) then
            ValueSome value
        else
            ValueNone

    member _.LatestTotal = latestTotal

    interface IPassTimestampSource with
        member this.Pass name = this.Pass name

    interface IDisposable with
        member _.Dispose() =
            if not disposed then
                disposed <- true

                for slot in slots do
                    if slot.State = Mapped then
                        Wgpu.bufferUnmap slot.Readback.Handle

                    (slot.Readback :> IDisposable).Dispose()

                // Drain pending map callbacks for destroyed readback buffers while `callbacks` is still alive.
                gpu.Poll true
                (resolve :> IDisposable).Dispose()
                (queries :> IDisposable).Dispose()
                GC.KeepAlive callbacks
