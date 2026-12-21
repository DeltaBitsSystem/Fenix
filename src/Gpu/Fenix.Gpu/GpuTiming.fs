#nowarn "9" "51"

namespace Fenix.Gpu

open System
open System.Collections.Generic
open System.Diagnostics
open System.Threading
open Microsoft.FSharp.NativeInterop
open Silk.NET.WebGPU

/// Timing of one named pass; a name recorded several times in one frame reports the sum.
type PassTiming =
    {
        Name: string
        /// None when the adapter has no timestamp queries or the readback has not arrived yet.
        GpuMs: float option
        CpuMs: float
    }

type FrameTiming =
    {
        FrameIndex: int64
        Width: int
        Height: int
        /// Interval between presented frames, including pacing; not a GPU measurement.
        FrameIntervalMs: float
        CpuFrameMs: float
        GpuTotalMs: float option
        Passes: PassTiming array
    }

type FrameTimingAverage =
    { Frames: int
      Fps: float
      FrameIntervalMs: float
      CpuFrameMs: float
      GpuTotalMs: float option
      Passes: PassTiming array }

module FrameTiming =
    let private meanOf (values: float array) =
        if values.Length = 0 then
            None
        else
            Some(Array.average values)

    /// Pass order follows first appearance, so reports keep the frame's own order.
    let average (frames: FrameTiming array) : FrameTimingAverage option =
        if frames.Length = 0 then
            None
        else
            let intervalMs = frames |> Array.averageBy _.FrameIntervalMs

            let names =
                frames
                |> Array.collect (fun frame -> frame.Passes |> Array.map _.Name)
                |> Array.distinct

            let passes =
                names
                |> Array.map (fun name ->
                    let samples =
                        frames
                        |> Array.choose (fun frame -> frame.Passes |> Array.tryFind (fun pass -> pass.Name = name))

                    { Name = name
                      CpuMs = samples |> Array.map _.CpuMs |> meanOf |> Option.defaultValue 0.0
                      GpuMs = samples |> Array.choose _.GpuMs |> meanOf })

            Some
                { Frames = frames.Length
                  Fps = if intervalMs > 0.0 then 1000.0 / intervalMs else 0.0
                  FrameIntervalMs = intervalMs
                  CpuFrameMs = frames |> Array.averageBy _.CpuFrameMs
                  GpuTotalMs = frames |> Array.choose _.GpuTotalMs |> meanOf
                  Passes = passes }

/// Thread-safe window of the most recent frames: the renderer adds, harnesses and HUDs read without blocking it.
[<Sealed>]
type FrameTimingWindow(capacity: int) =
    let gate = obj ()
    let samples = Queue<FrameTiming>()
    let mutable latest: FrameTiming option = None

    new() = FrameTimingWindow 1000

    member _.Add(frame: FrameTiming) =
        lock gate (fun () ->
            if samples.Count >= capacity then
                samples.Dequeue() |> ignore

            samples.Enqueue frame
            latest <- Some frame)

    member _.Reset() = lock gate (fun () -> samples.Clear())
    member _.Count = lock gate (fun () -> samples.Count)
    member _.Latest = lock gate (fun () -> latest)
    member _.Frames = lock gate (fun () -> samples.ToArray())
    member this.Average() = FrameTiming.average this.Frames

/// Frames per second over presented-frame intervals, refreshed every half second so a readout stays legible.
[<Sealed>]
type FrameRateMeter() =
    let mutable last: float option = None
    let mutable sampleMs = 0.0
    let mutable sampleFrames = 0
    let mutable reading: (float * float) option = None

    /// Frames per second and milliseconds per frame, once two frames have been presented.
    member _.Reading = reading

    /// Records a presentation at `nowMs` and returns the interval since the previous one. A gap over two seconds
    /// (a pause, a stall, a hidden window) restarts the reading instead of averaging it in.
    member _.Presented(nowMs: float) : float option =
        let interval = last |> Option.map (fun previous -> nowMs - previous)

        match interval with
        | Some elapsed when elapsed > 0.0 && elapsed < 2000.0 ->
            sampleMs <- sampleMs + elapsed
            sampleFrames <- sampleFrames + 1

            if sampleMs >= 500.0 || (reading.IsNone && sampleFrames >= 2) then
                let milliseconds = sampleMs / float sampleFrames
                reading <- Some(1000.0 / milliseconds, milliseconds)

                if sampleMs >= 500.0 then
                    sampleMs <- 0.0
                    sampleFrames <- 0
        | _ ->
            sampleMs <- 0.0
            sampleFrames <- 0
            reading <- None

        last <- Some nowMs
        interval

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
type GpuPassTimer
    private (gpu: GpuDevice, querySet: nativeptr<QuerySet>, resolve: GpuBuffer, maxPasses: int, slotCount: int) =
    let api = gpu.Api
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
            let callback =
                BufferMapCallback(fun status _ ->
                    slot.State <-
                        if status = BufferMapAsyncStatus.Success then
                            Mapped
                        else
                            Failed)

            callback, PfnBufferMapCallback.From callback)

    let ticks: uint64 array = Array.zeroCreate (maxPasses * 2)
    let latest = Dictionary<string, float>()
    let mutable latestTotal: float option = None
    let mutable current = -1
    let mutable nanosecondsPerTick = 1.0
    let mutable disposed = false

    let requestMap (slot: TimerSlot) (index: int) =
        slot.State <- Mapping

        api.BufferMapAsync(
            slot.Readback.Handle,
            MapMode.Read,
            0un,
            unativeint slotBytes,
            snd callbacks[index],
            NativePtr.toVoidPtr (NativePtr.nullPtr<byte>)
        )

    let collect (slot: TimerSlot) =
        let pointer =
            api.BufferGetConstMappedRange(slot.Readback.Handle, 0un, unativeint slotBytes)

        if NativePtr.toNativeInt (NativePtr.ofVoidPtr<byte> pointer) <> 0n then
            ReadOnlySpan<uint64>(pointer, slot.Count * 2).CopyTo(Span<uint64>(ticks))
            latest.Clear()
            let mutable total = 0.0

            for pass = 0 to slot.Count - 1 do
                let start, finish = ticks[pass * 2], ticks[pass * 2 + 1]

                // A pass the driver skipped leaves zeros; it reports no time rather than a negative one.
                if finish >= start && start <> 0UL then
                    let ms = float (finish - start) * nanosecondsPerTick / 1.0e6
                    total <- total + ms
                    let name = slot.Names[pass]

                    latest[name] <-
                        match latest.TryGetValue name with
                        | true, previous -> previous + ms
                        | _ -> ms

            latestTotal <- if latest.Count > 0 then Some total else None

        api.BufferUnmap slot.Readback.Handle
        slot.State <- Idle

    /// Timestamp ticks are adapter-specific and this runtime exposes no period, so it is measured once against
    /// the CPU clock across two submissions; the submission latency is the same on both sides and cancels.
    let calibrate () =
        let stamp () =
            let started = Stopwatch.GetTimestamp()
            use encoder = GpuEncoder.Create(gpu, "pass timer calibration")

            let pass =
                encoder.BeginComputePass(
                    ValueSome
                        { QuerySet = querySet
                          Begin = 0u
                          End = 1u }
                )

            pass.End()
            api.CommandEncoderResolveQuerySet(encoder.Handle, querySet, 0u, 2u, resolve.Handle, 0UL)
            encoder.Submit()
            started

        let read () =
            let bytes = Array.zeroCreate<byte> 16
            gpu.ReadBuffer(resolve, 0UL, Span bytes)
            BitConverter.ToUInt64(bytes, 0)

        // The first submission pays one-off driver setup, which would skew the first stamp late.
        stamp () |> ignore
        read () |> ignore
        let cpuA = stamp ()
        let tickA = read ()
        Thread.Sleep 30
        let cpuB = stamp ()
        let tickB = read ()
        let elapsedNs = Stopwatch.GetElapsedTime(cpuA, cpuB).TotalMilliseconds * 1.0e6

        if tickB > tickA && elapsedNs > 0.0 then
            nanosecondsPerTick <- elapsedNs / float (tickB - tickA)

    do calibrate ()

    /// None when the adapter has no timestamp queries; callers then report CPU time only.
    static member TryCreate(gpu: GpuDevice, maxPasses: int) : GpuPassTimer option =
        if not gpu.Capabilities.Timestamps || maxPasses < 1 then
            None
        else
            let slotCount = 4
            let api = gpu.Api
            let mutable descriptor = QuerySetDescriptor()
            descriptor.Type <- QueryType.Timestamp
            descriptor.Count <- uint32 (maxPasses * 2 * slotCount)
            let querySet = api.DeviceCreateQuerySet(gpu.Handle, &descriptor)

            if Native.isNull querySet then
                None
            else
                let slotBytes = ((uint64 (maxPasses * 2 * sizeof<uint64>) + 255UL) / 256UL) * 256UL

                let resolve =
                    gpu.CreateBuffer(
                        "pass timer resolve",
                        BufferUsage.QueryResolve ||| BufferUsage.CopySrc,
                        slotBytes * uint64 slotCount
                    )

                Some(new GpuPassTimer(gpu, querySet, resolve, maxPasses, slotCount))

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
                    { QuerySet = querySet
                      Begin = first
                      End = first + 1u }

    /// Records the copy of this frame's timestamps into its readback buffer; call once, after the last pass.
    member _.Resolve(encoder: GpuEncoder) =
        if not disposed && current >= 0 then
            let slot = slots[current]

            if slot.State = Recording && slot.Count > 0 then
                let offset = uint64 current * slotBytes
                let size = uint64 (slot.Count * 2 * sizeof<uint64>)

                api.CommandEncoderResolveQuerySet(
                    encoder.Handle,
                    querySet,
                    uint32 (current * maxPasses * 2),
                    uint32 (slot.Count * 2),
                    resolve.Handle,
                    offset
                )

                encoder.CopyBuffer(resolve, offset, slot.Readback, 0UL, size)
                slot.State <- Resolved

    /// GPU milliseconds of the most recently read-back frame for `name`.
    member _.Latest(name: string) : float option =
        match latest.TryGetValue name with
        | true, value -> Some value
        | _ -> None

    member _.LatestTotal = latestTotal

    interface IPassTimestampSource with
        member this.Pass name = this.Pass name

    interface IDisposable with
        member _.Dispose() =
            if not disposed then
                disposed <- true

                for slot in slots do
                    if slot.State = Mapped then
                        api.BufferUnmap slot.Readback.Handle

                    (slot.Readback :> IDisposable).Dispose()

                (resolve :> IDisposable).Dispose()
                api.QuerySetRelease querySet
                callbacks |> Array.iter (fun (_, pointer) -> pointer.Dispose())
