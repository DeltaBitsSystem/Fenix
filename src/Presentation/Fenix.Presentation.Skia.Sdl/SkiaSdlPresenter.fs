namespace Fenix.Presentation.Skia.Sdl

open System
open SkiaSharp
open Fenix.Platform
open Fenix.Presentation
open Fenix.Render
open Fenix.Render.Skia

type SkiaSdlPresenter(window: IWindow) =
    let mutable surface: SKSurface option = None
    let mutable begun = false
    let recreate metrics =
        surface |> Option.iter (fun value -> value.Dispose())
        if metrics.PixelSize.Width > 0 && metrics.PixelSize.Height > 0 then
            surface <- Some(SKSurface.Create(SKImageInfo(metrics.PixelSize.Width, metrics.PixelSize.Height)))
        else surface <- None
    do recreate window.Metrics
    interface IPresenter with
        member _.BeginFrame(info) =
            if not begun then recreate info.Metrics
            match surface with
            | Some value -> begun <- true; Some(SkiaCanvas(value.Canvas) :> ICanvas)
            | None -> None
        member _.EndFrame() = if begun then surface |> Option.iter (fun value -> value.Canvas.Flush()); begun <- false
        member _.Dispose() = surface |> Option.iter (fun value -> value.Dispose()); surface <- None
