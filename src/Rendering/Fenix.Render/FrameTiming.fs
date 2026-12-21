namespace Fenix.Render

open System.Collections.Generic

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
