module Fenix.Elmish.Tests.RunWithWindowTests

open System
open System.Reactive.Subjects
open Expecto
open Fenix.Core
open Fenix.Platform
open Fenix.Render
open Fenix.Elmish

type FakeCanvas() =
    interface ICanvas with
        member _.Clear _ = ()
        member _.DrawRect(_: Rect, _: FillStyle option, _: StrokeStyle option) = ()
        member _.DrawRoundedRect(_: Rect, _: float32, _: FillStyle option, _: StrokeStyle option) = ()
        member _.DrawLine(_: Point, _: Point, _: StrokeStyle) = ()
        member _.DrawText(_: string, _: Point, _: TextStyle) = ()

        member _.MeasureText(_: string, _: TextStyle) =
            { Width = 100f
              Height = 20f
              Baseline = 16f }

        member _.DrawImage(_: ImageHandle, _: Rect) = ()
        member _.PushClip(_: Rect) = ()
        member _.PopClip() = ()
        member _.PushTransform(_: Matrix3x2) = ()
        member _.PopTransform() = ()
        member _.Save() = 0
        member _.RestoreTo(_: int) = ()
        member _.DrawRectGradient(_: Rect, _: LinearGradient, _: StrokeStyle option) = ()
        member _.DrawRoundedRectGradient(_: Rect, _: float32, _: LinearGradient, _: StrokeStyle option) = ()
        member _.DrawRectShadow(_: Rect, _: Shadow, _: FillStyle option, _: StrokeStyle option) = ()
        member _.DrawRoundedRectShadow(_: Rect, _: float32, _: Shadow, _: FillStyle option, _: StrokeStyle option) = ()

type FakeClipboard() =
    let mutable store: string option = None

    interface IClipboard with
        member _.GetText() = store
        member _.SetText(text) = store <- Some text
        member _.ContainsText() = store.IsSome

type FakeWindowHost() =
    let eventSubject = new Subject<InputEvent>()
    let mutable onFrameFn: (ICanvas -> unit) option = None
    let mutable renderCount = 0
    let clipboard = FakeClipboard() :> IClipboard

    member _.EventSubject = eventSubject
    member _.RenderCount = renderCount

    member _.TriggerRender() =
        match onFrameFn with
        | Some f ->
            renderCount <- renderCount + 1
            f (FakeCanvas() :> ICanvas)
        | None -> ()

    interface IWindowHost with
        member _.Size = { Width = 800f; Height = 600f }

        member _.Title
            with get () = "Fake"
            and set _ = ()

        member _.Events = eventSubject :> IObservable<InputEvent>
        member _.Clipboard = clipboard
        member _.RequestFrame _ = ()
        member _.OnRender(fn) = onFrameFn <- Some fn
        member _.Invalidate() = ()
        member _.Run() = ()
        member _.Close() = ()

let tests =
    testList
        "Program.runWithWindow"
        [ test "render is called with initial view" {
              let host = FakeWindowHost()
              let mutable viewCalls = 0

              let view model _dispatch =
                  viewCalls <- viewCalls + 1
                  model

              let program =
                  Program.mkProgram (fun () -> 0, Cmd.none) (fun msg model -> model + msg, Cmd.none) view

              Program.runWithWindow (host :> IWindowHost) (fun _ -> None) (fun v _ _ -> ignore v) program
              host.TriggerRender()
              Expect.equal viewCalls 1 "View should be called once initially"
          }
          test "mapped event triggers update and re-render" {
              let host = FakeWindowHost()
              let mutable lastModel = 0

              let view model _dispatch =
                  lastModel <- model
                  model

              let program =
                  Program.mkProgram (fun () -> 0, Cmd.none) (fun msg model -> model + msg, Cmd.none) view

              Program.runWithWindow (host :> IWindowHost) (fun _ -> Some 5) (fun v _ _ -> ignore v) program
              host.TriggerRender()

              host.EventSubject.OnNext(
                  KeyDown(
                      KeyA,
                      { Ctrl = false
                        Shift = false
                        Alt = false
                        Meta = false }
                  )
              )

              host.TriggerRender()
              Expect.equal lastModel 5 "Model should be updated"
          }
          test "unmapped event does not trigger update" {
              let host = FakeWindowHost()
              let mutable viewCalls = 0

              let view model _dispatch =
                  viewCalls <- viewCalls + 1
                  model

              let program =
                  Program.mkProgram (fun () -> 0, Cmd.none) (fun _ model -> model, Cmd.none) view

              Program.runWithWindow (host :> IWindowHost) (fun _ -> None) (fun v _ _ -> ignore v) program
              let afterInit = viewCalls

              host.EventSubject.OnNext(
                  KeyDown(
                      KeyA,
                      { Ctrl = false
                        Shift = false
                        Alt = false
                        Meta = false }
                  )
              )

              host.TriggerRender()
              Expect.equal viewCalls afterInit "Unmapped event should not trigger view recomputation"
          }
          test "dirty-flag skips view recomputation when model unchanged" {
              let host = FakeWindowHost()
              let mutable viewCalls = 0

              let view model _dispatch =
                  viewCalls <- viewCalls + 1
                  model

              let program =
                  Program.mkProgram
                      (fun () -> 0, Cmd.none)
                      (fun _ model -> model, Cmd.none) // never changes model
                      view

              Program.runWithWindow (host :> IWindowHost) (fun _ -> Some 1) (fun v _ _ -> ignore v) program
              let afterInit = viewCalls
              // Event mapped to Some msg, but update never changes model
              host.EventSubject.OnNext(
                  KeyDown(
                      KeyA,
                      { Ctrl = false
                        Shift = false
                        Alt = false
                        Meta = false }
                  )
              )

              host.TriggerRender()
              Expect.equal viewCalls afterInit "Model unchanged, dirty-flag should skip view recomputation"
          } ]
