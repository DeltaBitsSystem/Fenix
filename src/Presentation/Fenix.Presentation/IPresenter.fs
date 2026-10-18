namespace Fenix.Presentation

open System
open Fenix.Render

type IPresenter =
    inherit IDisposable
    abstract member BeginFrame: FrameInfo -> ICanvas option
    abstract member EndFrame: unit -> unit
