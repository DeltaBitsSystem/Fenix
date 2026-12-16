module Fenix.Elmish.Tests.Harness

open System
open Fenix.Core
open Fenix.Dsl
open Fenix.Platform
open Fenix.Platform.Headless
open Fenix.Presentation
open Fenix.Render

type FakeCanvas(?onClear: unit -> unit, ?onSceneViewport: string * Rect * float32 -> unit) =
    let rects = ResizeArray<Rect>()
    let mutable measureCalls = 0
    let mutable clearCalls = 0

    member _.Rects = rects |> Seq.toList
    member _.MeasureCalls = measureCalls
    member _.ClearCalls = clearCalls

    interface ICanvas with
        member _.Clear _ =
            clearCalls <- clearCalls + 1
            onClear |> Option.iter (fun callback -> callback ())

        member _.DrawRect(rect, _, _) = rects.Add rect

        member _.DrawRoundedRect(rect, _, _, _) = rects.Add rect
        member _.DrawLine(_, _, _) = ()
        member _.DrawText(_, _, _) = ()

        member _.MeasureText(_, _) =
            measureCalls <- measureCalls + 1

            { Width = 100f
              Height = 20f
              Baseline = 16f }

        member _.DrawImage(_, _) = ()
        member _.PushClip _ = ()
        member _.PopClip() = ()
        member _.PushTransform _ = ()
        member _.PopTransform() = ()
        member _.Save() = 0
        member _.RestoreTo _ = ()
        member _.DrawRectGradient(_, _, _) = ()
        member _.DrawRoundedRectGradient(_, _, _, _) = ()
        member _.DrawRectShadow(_, _, _, _) = ()
        member _.DrawRoundedRectShadow(_, _, _, _, _) = ()
        member _.DrawPath(_, _, _) = ()
        member _.PushLayer _ = ()
        member _.PopLayer() = ()
        member _.DrawImage(_, _, _) = ()

    interface ISceneViewportCanvas with
        member _.DrawSceneViewport(key, rect, radius) =
            onSceneViewport |> Option.iter (fun callback -> callback (key, rect, radius))

type FakePresenter
    (?canvas: FakeCanvas, ?beginPolicy: FrameInfo -> bool, ?onBeginFrame: FrameInfo -> unit, ?onEndFrame: unit -> unit)
    =
    let fakeCanvas = defaultArg canvas (FakeCanvas())
    let canvas = fakeCanvas :> ICanvas
    let frames = ResizeArray<FrameInfo>()
    let mutable beginFrameCount = 0
    let mutable endFrameCount = 0
    let mutable disposeCount = 0

    member _.BeginFrameCount = beginFrameCount
    member _.EndFrameCount = endFrameCount
    member _.DisposeCount = disposeCount
    member _.FrameInfos = frames |> Seq.toList
    member _.Canvas = fakeCanvas

    interface IPresenter with
        member _.BeginFrame(info) =
            beginFrameCount <- beginFrameCount + 1
            frames.Add info
            onBeginFrame |> Option.iter (fun callback -> callback info)

            match beginPolicy with
            | Some policy -> if policy info then Some canvas else None
            | None -> Some canvas

        member _.EndFrame() =
            endFrameCount <- endFrameCount + 1
            onEndFrame |> Option.iter (fun callback -> callback ())

        member _.Dispose() = disposeCount <- disposeCount + 1

let noModifiers =
    { Ctrl = false
      Shift = false
      Alt = false
      Meta = false }

let keyEvent key modifiers =
    Key
        { Key = key
          NativeCode = 0
          IsRepeat = false
          Modifiers = modifiers
          Timestamp = 0L }

let pointerEvent position changedButton buttons : InputEvent =
    Pointer
        { Id = 1L
          Kind = Mouse
          Position = position
          ChangedButton = changedButton
          Buttons = buttons
          Pressure = None
          WheelDelta = { X = 0f; Y = 0f }
          Modifiers = noModifiers
          Timestamp = 0L }

let wheelEvent position deltaX deltaY : InputEvent =
    Pointer
        { Id = 1L
          Kind = Mouse
          Position = position
          ChangedButton = None
          Buttons = Set.empty
          Pressure = None
          WheelDelta = { X = deltaX; Y = deltaY }
          Modifiers = noModifiers
          Timestamp = 0L }

let createWindow (app: HeadlessApplicationHost) =
    (app :> IApplicationHost).CreateWindow("test", { Width = 800f; Height = 600f }) :?> HeadlessWindow

let once (action: unit -> unit) : unit -> unit =
    let mutable performed = false

    fun () ->
        if not performed then
            performed <- true
            action ()
