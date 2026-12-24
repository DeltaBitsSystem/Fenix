namespace Fenix.Presentation

open System
open Fenix.Render

/// The pixels of one presented window frame: RGBA, eight bits a channel, top row first.
type CapturedFrame =
    { Width: int
      Height: int
      Rgba: byte array }

/// Summary of frame-to-frame present intervals in milliseconds.
type FramePacingReport =
    { SampleCount: int
      MedianMs: float
      P95Ms: float
      MaxMs: float
      LastMs: float }

    static member Empty =
        { SampleCount = 0
          MedianMs = 0.0
          P95Ms = 0.0
          MaxMs = 0.0
          LastMs = 0.0 }

/// Host GPU adapter and frame pacing diagnostics exposed by a presenter.
type PresenterDiagnostics =
    { AdapterName: string
      Backend: string
      DriverDescription: string
      Pacing: FramePacingReport }

    static member Empty =
        { AdapterName = ""
          Backend = ""
          DriverDescription = ""
          Pacing = FramePacingReport.Empty }

module FramePacing =
    /// Computes median, p95, max and last from ordered frame intervals in milliseconds.
    let summarize (intervalsMs: float array) : FramePacingReport =
        if intervalsMs.Length = 0 then
            FramePacingReport.Empty
        else
            let last = intervalsMs[intervalsMs.Length - 1]
            let sorted = Array.sort intervalsMs
            let count = sorted.Length

            let median =
                if count % 2 = 1 then
                    sorted[count / 2]
                else
                    (sorted[count / 2 - 1] + sorted[count / 2]) * 0.5

            let p95Index = min (count - 1) (max 0 (int (ceil (0.95 * float count)) - 1))

            { SampleCount = count
              MedianMs = median
              P95Ms = sorted[p95Index]
              MaxMs = sorted[count - 1]
              LastMs = last }

type IPresenter =
    inherit IDisposable
    abstract member BeginFrame: FrameInfo -> ICanvas option
    abstract member EndFrame: unit -> unit

/// Implemented by presenters that keep the last painted UI, so a scene can animate under a UI
/// that does not change without painting it again.
type IRetainedPresenter =
    /// Presents the scene's next frame under the UI of the last `EndFrame`. False when the UI has
    /// to be painted: something other than the scene asked for this frame, the window changed, or
    /// the UI blends with the scene behind it.
    abstract member TryPresentRetained: FrameInfo -> bool

/// Implemented by presenters that can write the next submitted frame to a PPM
/// file. Inspection calls PrepareCapture before EndFrame; the interactive path
/// can keep using its own request/capture scheduling.
type ICapturePresenter =
    abstract member PrepareCapture: path: string -> unit
