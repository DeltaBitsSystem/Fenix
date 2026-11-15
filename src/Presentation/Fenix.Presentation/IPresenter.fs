namespace Fenix.Presentation

open System
open Fenix.Render

type IPresenter =
    inherit IDisposable
    abstract member BeginFrame: FrameInfo -> ICanvas option
    abstract member EndFrame: unit -> unit

/// Implemented by presenters that can write the next submitted frame to a PPM
/// file. Inspection calls PrepareCapture before EndFrame; the interactive path
/// can keep using its own request/capture scheduling.
type ICapturePresenter =
    abstract member PrepareCapture: path: string -> unit
