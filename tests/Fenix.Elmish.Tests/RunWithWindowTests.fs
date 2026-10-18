module Fenix.Elmish.Tests.RunWithWindowTests

open Expecto
open Fenix.Core
open Fenix.Dsl
open Fenix.Platform
open Fenix.Platform.Headless
open Fenix.Presentation
open Fenix.Render
open Fenix.Elmish

type FakeCanvas() =
    interface ICanvas with
        member _.Clear _ = ()
        member _.DrawRect(_, _, _) = ()
        member _.DrawRoundedRect(_, _, _, _) = ()
        member _.DrawLine(_, _, _) = ()
        member _.DrawText(_, _, _) = ()

        member _.MeasureText(_, _) =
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

type FakePresenter(?onBeginFrame: unit -> unit, ?onEndFrame: unit -> unit) =
    let mutable beginFrameCount = 0
    let mutable endFrameCount = 0
    let canvas = FakeCanvas() :> ICanvas

    member _.BeginFrameCount = beginFrameCount
    member _.EndFrameCount = endFrameCount

    interface IPresenter with
        member _.BeginFrame(_: FrameInfo) =
            beginFrameCount <- beginFrameCount + 1
            onBeginFrame |> Option.iter (fun callback -> callback ())
            Some canvas

        member _.EndFrame() =
            endFrameCount <- endFrameCount + 1
            onEndFrame |> Option.iter (fun callback -> callback ())

        member _.Dispose() = ()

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

let createWindow (app: HeadlessApplicationHost) =
    (app :> IApplicationHost).CreateWindow("test", { Width = 800f; Height = 600f }) :?> HeadlessWindow

let tests =
    testList
        "Program.runWithWindow"
        [ test "render is called with initial view" {
              use app = new HeadlessApplicationHost()
              let window = createWindow app
              use presenter = new FakePresenter()
              let mutable viewCalls = 0

              let view model _ =
                  viewCalls <- viewCalls + 1
                  text "content" []

              let program =
                  Program.mkProgram (fun () -> 0, Cmd.none) (fun msg model -> model + msg, Cmd.none) view

              Render.run window presenter Color.Black ExtendedTheme.Default (fun _ -> None) view program

              Expect.equal viewCalls 1 "View should be called once initially"
              Expect.equal presenter.BeginFrameCount 1 "Presenter should begin one frame"
              Expect.equal presenter.EndFrameCount 1 "Presenter should end one frame"
          }

          test "mapped event triggers update and re-render" {
              use app = new HeadlessApplicationHost()
              let window = createWindow app

              use presenter =
                  new FakePresenter(onBeginFrame = fun () -> window.PublishInput(keyEvent KeyA noModifiers))

              let mutable lastModel = 0

              let view model _ =
                  lastModel <- model
                  text "content" []

              let program =
                  Program.mkProgram (fun () -> 0, Cmd.none) (fun msg model -> model + msg, Cmd.none) view

              Render.run window presenter Color.Black ExtendedTheme.Default (fun _ -> Some 5) view program

              Expect.equal lastModel 5 "Model should be updated"
          }

          test "unmapped event does not trigger update" {
              use app = new HeadlessApplicationHost()
              let window = createWindow app

              use presenter =
                  new FakePresenter(onBeginFrame = fun () -> window.PublishInput(keyEvent KeyA noModifiers))

              let mutable viewCalls = 0

              let view model _ =
                  viewCalls <- viewCalls + 1
                  text "content" []

              let program =
                  Program.mkProgram (fun () -> 0, Cmd.none) (fun _ model -> model, Cmd.none) view

              Render.run window presenter Color.Black ExtendedTheme.Default (fun _ -> None) view program

              Expect.equal viewCalls 1 "Unmapped event should not trigger view recomputation"
          }

          test "dirty-flag skips view recomputation when model unchanged" {
              use app = new HeadlessApplicationHost()
              let window = createWindow app

              use presenter =
                  new FakePresenter(onBeginFrame = fun () -> window.PublishInput(keyEvent KeyA noModifiers))

              let mutable viewCalls = 0

              let view model _ =
                  viewCalls <- viewCalls + 1
                  text "content" []

              let program =
                  Program.mkProgram (fun () -> 0, Cmd.none) (fun _ model -> model, Cmd.none) view

              Render.run window presenter Color.Black ExtendedTheme.Default (fun _ -> Some 1) view program

              Expect.equal viewCalls 1 "Model unchanged, dirty-flag should skip view recomputation"
          } ]
