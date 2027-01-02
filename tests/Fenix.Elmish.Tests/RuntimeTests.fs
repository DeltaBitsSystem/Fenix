module Fenix.Elmish.Tests.RuntimeTests

open System.Threading
open Expecto
open Fenix.Core
open Fenix.Dsl
open Fenix.Dsl.Props
open Fenix.Platform
open Fenix.Platform.Headless
open Fenix.Presentation
open Fenix.Elmish
open Fenix.Elmish.Tests.Harness
open Fenix.Controls

let private metrics logicalWidth logicalHeight pixelWidth pixelHeight scale =
    { LogicalSize =
        { Width = logicalWidth
          Height = logicalHeight }
      PixelSize =
        { Width = pixelWidth
          Height = pixelHeight }
      ScaleFactor = scale
      SafeArea = Edges.Zero }

let tests =
    testList
        "Runtime"
        [ test "initial frame begins and ends exactly once" {
              use app = new HeadlessApplicationHost()
              let window = createWindow app
              use presenter = new FakePresenter()
              let mutable viewCalls = 0

              let view (model: int) (_: int -> unit) =
                  viewCalls <- viewCalls + 1
                  text "content" []

              let program =
                  Program.mkProgram (fun () -> 0, Cmd.none) (fun (msg: int) model -> model + msg, Cmd.none) view

              Render.run window presenter Color.Black Theme.Default (fun _ -> None) view program

              Expect.equal viewCalls 1 "View should be called once initially"
              Expect.equal presenter.BeginFrameCount 1 "Presenter should begin one frame"
              Expect.equal presenter.EndFrameCount 1 "Presenter should end one frame"
          }

          test "scheduler coalesces repeated requests into one frame" {
              use app = new HeadlessApplicationHost()
              let window = createWindow app
              let mutable frames = 0

              use _subscription =
                  (window :> IWindow).Scheduler.FrameRequested.Subscribe(fun _ -> frames <- frames + 1)

              (window :> IWindow).RequestFrame()
              (window :> IWindow).RequestFrame()
              (window :> IWindow).Scheduler.Run()

              Expect.equal frames 1 "Two requests should produce one frame"
              Expect.isFalse window.Scheduler.Pending "Pending state should clear when the frame fires"
          }

          test "idle scheduler does not fire frames" {
              use app = new HeadlessApplicationHost()
              let window = createWindow app
              let mutable frames = 0

              use _subscription =
                  (window :> IWindow).Scheduler.FrameRequested.Subscribe(fun _ -> frames <- frames + 1)

              (window :> IWindow).Scheduler.Run()
              Expect.equal frames 0 "No frame without a request"
          }

          test "model change requests a new frame and rebuilds the view" {
              use app = new HeadlessApplicationHost()
              let window = createWindow app
              let mutable viewCalls = 0
              let mutable lastModel = 0

              use presenter =
                  new FakePresenter(onEndFrame = once (fun () -> window.PublishInput(keyEvent KeyA noModifiers)))

              let view (model: int) (_: int -> unit) =
                  viewCalls <- viewCalls + 1
                  lastModel <- model
                  text "content" []

              let program =
                  Program.mkProgram (fun () -> 0, Cmd.none) (fun (msg: int) model -> model + msg, Cmd.none) view

              Render.run window presenter Color.Black Theme.Default (fun _ -> Some 1) view program

              Expect.equal lastModel 1 "Model should be updated"
              Expect.equal viewCalls 2 "View should be recomputed on the second frame"
              Expect.equal presenter.BeginFrameCount 2 "Model change should request exactly one more frame"
              Expect.equal presenter.EndFrameCount 2 "Every begun frame should end"
          }

          test "equal model does not rebuild the view or request frames" {
              use app = new HeadlessApplicationHost()
              let window = createWindow app
              let mutable viewCalls = 0

              use presenter =
                  new FakePresenter(onEndFrame = once (fun () -> window.PublishInput(keyEvent KeyA noModifiers)))

              let view (model: int) (_: int -> unit) =
                  viewCalls <- viewCalls + 1
                  text "content" []

              let program =
                  Program.mkProgram (fun () -> 0, Cmd.none) (fun (_: int) model -> model, Cmd.none) view

              Render.run window presenter Color.Black Theme.Default (fun _ -> Some 1) view program

              Expect.equal viewCalls 1 "Model unchanged, view should not be recomputed"
              Expect.equal presenter.BeginFrameCount 1 "No extra frame should be requested"
              Expect.isFalse window.Scheduler.Pending "Scheduler should be idle"
          }

          test "unmapped input does not dispatch" {
              use app = new HeadlessApplicationHost()
              let window = createWindow app
              let mutable viewCalls = 0

              use presenter =
                  new FakePresenter(onEndFrame = once (fun () -> window.PublishInput(keyEvent KeyA noModifiers)))

              let view (_: int) (_: int -> unit) =
                  viewCalls <- viewCalls + 1
                  text "content" []

              let program =
                  Program.mkProgram (fun () -> 0, Cmd.none) (fun (msg: int) model -> model + msg, Cmd.none) view

              Render.run window presenter Color.Black Theme.Default (fun _ -> None) view program

              Expect.equal viewCalls 1 "Unmapped event should not dispatch"
              Expect.equal presenter.BeginFrameCount 1 "Unmapped event should not request frames"
          }

          test "multiple synchronous messages coalesce into one pending frame" {
              use app = new HeadlessApplicationHost()
              let window = createWindow app
              let mutable viewCalls = 0
              let mutable lastModel = 0

              use presenter =
                  new FakePresenter(
                      onEndFrame =
                          once (fun () ->
                              window.PublishInput(keyEvent KeyA noModifiers)
                              window.PublishInput(keyEvent KeyA noModifiers))
                  )

              let view (model: int) (_: int -> unit) =
                  viewCalls <- viewCalls + 1
                  lastModel <- model
                  text "content" []

              let program =
                  Program.mkProgram (fun () -> 0, Cmd.none) (fun (msg: int) model -> model + msg, Cmd.none) view

              Render.run window presenter Color.Black Theme.Default (fun _ -> Some 1) view program

              Expect.equal lastModel 2 "Both messages should be applied"
              Expect.equal presenter.BeginFrameCount 2 "Two invalidations should coalesce into one frame"
              Expect.equal viewCalls 2 "View should recompute once for the coalesced frame"
          }

          test "layout uses logical size while the presenter receives pixel metrics" {
              use app = new HeadlessApplicationHost()
              let window = createWindow app

              window.SetMetrics(metrics 400f 300f 800 600 2f)

              use presenter = new FakePresenter()

              let view (_: int) (_: int -> unit) =
                  vstack [ background { Color = Color.Black } ] []

              let program =
                  Program.mkProgram (fun () -> 0, Cmd.none) (fun (msg: int) model -> model + msg, Cmd.none) view

              Render.run window presenter Color.Black Theme.Default (fun _ -> None) view program

              let frame = presenter.FrameInfos |> List.head
              Expect.equal frame.Metrics.PixelSize { Width = 800; Height = 600 } "Presenter gets pixel metrics"
              Expect.equal frame.Metrics.ScaleFactor 2f "Presenter gets the scale factor"

              let painted =
                  presenter.Canvas.Rects
                  |> List.exists (fun rect -> rect.Width = 400f && rect.Height = 300f)

              Expect.isTrue painted "Layout and paint should use logical coordinates"

              Expect.isFalse
                  (presenter.Canvas.Rects
                   |> List.exists (fun rect -> rect.Width = 800f && rect.Height = 600f))
                  "Logical layout must not use pixel size"
          }

          test "scale change requests a frame and presents the new metrics" {
              use app = new HeadlessApplicationHost()
              let window = createWindow app

              window.SetMetrics(metrics 400f 300f 400 300 1f)

              use presenter =
                  new FakePresenter(onEndFrame = once (fun () -> window.SetMetrics(metrics 400f 300f 800 600 2f)))

              let view (_: int) (_: int -> unit) =
                  vstack [ background { Color = Color.Black } ] []

              let program =
                  Program.mkProgram (fun () -> 0, Cmd.none) (fun (msg: int) model -> model + msg, Cmd.none) view

              Render.run window presenter Color.Black Theme.Default (fun _ -> None) view program

              Expect.equal presenter.BeginFrameCount 2 "Metrics change should request a frame"

              let second = presenter.FrameInfos |> List.item 1
              Expect.equal second.Metrics.ScaleFactor 2f "Second frame presents the new scale"

              Expect.isTrue
                  (presenter.Canvas.Rects
                   |> List.forall (fun rect -> rect.Width <= 400f && rect.Height <= 300f))
                  "Painting stays in logical coordinates after a scale change"
          }

          test "pointer clicks hit-test with logical coordinates and motion does not click" {
              use app = new HeadlessApplicationHost()
              let window = createWindow app
              let mutable firstClicks = 0
              let mutable secondClicks = 0

              use presenter =
                  new FakePresenter(
                      onEndFrame =
                          once (fun () ->
                              window.PublishInput(pointerEvent { X = 5f; Y = 5f } None Set.empty)

                              window.PublishInput(
                                  pointerEvent { X = 5f; Y = 25f } (Some Primary) (Set.singleton Primary)
                              )

                              window.PublishInput(pointerEvent { X = 5f; Y = 25f } (Some Primary) Set.empty))
                  )

              let view (_: int) (_: int -> unit) =
                  vstack
                      []
                      [ text
                            "first"
                            [ textStyle TextStyle.Default
                              key "first"
                              onClick (fun () -> firstClicks <- firstClicks + 1) ]
                        text
                            "second"
                            [ textStyle TextStyle.Default
                              key "second"
                              onClick (fun () -> secondClicks <- secondClicks + 1) ] ]

              let program =
                  Program.mkProgram (fun () -> 0, Cmd.none) (fun (msg: int) model -> model + msg, Cmd.none) view

              Render.run window presenter Color.Black Theme.Default (fun _ -> None) view program

              Expect.equal firstClicks 0 "Pointer motion must not dispatch clicks"
              Expect.equal secondClicks 1 "Press plus release should dispatch exactly one click"
          }

          test "text, key and composition events are routed distinctly" {
              use app = new HeadlessApplicationHost()
              let window = createWindow app
              let mutable focused = false
              let mutable textChanges = []
              let mutable keys = []
              let mutable compositions = 0

              use presenter =
                  new FakePresenter(
                      onEndFrame =
                          once (fun () ->
                              window.PublishInput(keyEvent Tab noModifiers)
                              window.PublishInput(TextCommitted "x")
                              window.PublishInput(keyEvent KeyA noModifiers)

                              window.PublishInput(
                                  CompositionChanged
                                      { Text = "に"
                                        SelectionStart = 0
                                        SelectionLength = 1
                                        ReplacementStart = 0
                                        ReplacementLength = 1 }
                              )

                              window.PublishInput CompositionEnded)
                  )

              let view (_: int) (_: int -> unit) =
                  text
                      "editor"
                      [ key "editor"
                        onFocus (fun () -> focused <- true)
                        onKeyDown (fun key _ -> keys <- key :: keys)
                        onTextChanged (fun value -> textChanges <- value :: textChanges) ]

              let program =
                  Program.mkProgram (fun () -> 0, Cmd.none) (fun (msg: int) model -> model + msg, Cmd.none) view

              let mapInput (evt: InputEvent) =
                  match evt with
                  | CompositionChanged _
                  | CompositionEnded ->
                      compositions <- compositions + 1

                      Some 0
                  | _ -> None

              Render.run window presenter Color.Black Theme.Default mapInput view program

              Expect.isTrue focused "Tab should focus the editor"
              Expect.equal textChanges [ "x" ] "Committed text reaches OnTextChanged"
              Expect.equal keys [ KeyA; Tab ] "Physical keys reach the focused element's OnKeyDown"
              Expect.equal compositions 2 "Composition events are delivered raw to the mapper"
          }

          test "clipboard shortcuts are not synthesized by the runtime" {
              use app = new HeadlessApplicationHost()
              let window = createWindow app
              let mutable focused = false
              let mutable seenKeys = []

              use presenter =
                  new FakePresenter(
                      onEndFrame =
                          once (fun () ->
                              window.PublishInput(keyEvent Tab noModifiers)

                              window.PublishInput(keyEvent KeyC { noModifiers with Ctrl = true }))
                  )

              let view (_: int) (_: int -> unit) =
                  text "editor" [ key "editor"; onFocus (fun () -> focused <- true) ]

              let program =
                  Program.mkProgram (fun () -> 0, Cmd.none) (fun (msg: int) model -> model + msg, Cmd.none) view

              let mapInput (evt: InputEvent) =
                  match evt with
                  | Key keyEvent -> seenKeys <- keyEvent :: seenKeys
                  | _ -> ()

                  None

              Render.run window presenter Color.Black Theme.Default mapInput view program

              let clipboard = (window :> IWindow).Clipboard
              let text = clipboard.GetText System.Threading.CancellationToken.None

              Expect.isTrue focused "Tab should focus the editor"

              Expect.equal text.Result None "Platform/runtime must not fabricate clipboard commands from key events"

              Expect.isTrue
                  (seenKeys
                   |> List.exists (fun keyEvent -> keyEvent.Key = KeyC && keyEvent.Modifiers.Ctrl))
                  "The raw Ctrl+C key event reaches the application"
          }

          test "close requests can be cancelled by application policy" {
              use app = new HeadlessApplicationHost()
              let window = createWindow app
              let mutable requests = 0

              use _subscription =
                  (window :> IWindow)
                      .WindowEvents.Subscribe(fun evt ->
                          match evt with
                          | CloseRequested request ->
                              requests <- requests + 1
                              request.Cancel()
                          | _ -> ())

              (window :> IWindow).Close()

              Expect.equal requests 1 "Close should publish one request"
              Expect.isFalse window.IsClosed "Cancelled close must not close the window"
          }

          test "uncancelled close marks the window closed exactly once" {
              use app = new HeadlessApplicationHost()
              let window = createWindow app
              let mutable requests = 0

              use _subscription =
                  (window :> IWindow)
                      .WindowEvents.Subscribe(fun evt ->
                          match evt with
                          | CloseRequested _ -> requests <- requests + 1
                          | _ -> ())

              (window :> IWindow).Close()
              (window :> IWindow).Close()

              Expect.equal requests 1 "Closed windows ignore further close requests"
              Expect.isTrue window.IsClosed "Uncancelled close should close the window"
          }

          test "zero-size frames skip painting and still pair correctly" {
              use app = new HeadlessApplicationHost()
              let window = createWindow app

              window.SetMetrics(metrics 0f 0f 0 0 1f)

              use presenter =
                  new FakePresenter(
                      beginPolicy = fun info -> info.Metrics.PixelSize.Width > 0 && info.Metrics.PixelSize.Height > 0
                  )

              let view (_: int) (_: int -> unit) = text "content" []

              let program =
                  Program.mkProgram (fun () -> 0, Cmd.none) (fun (msg: int) model -> model + msg, Cmd.none) view

              Render.run window presenter Color.Black Theme.Default (fun _ -> None) view program

              Expect.equal presenter.BeginFrameCount 1 "Presenter should be asked to begin"
              Expect.equal presenter.EndFrameCount 0 "Rejected frames must not end"
              Expect.equal presenter.Canvas.ClearCalls 0 "Rejected frames must not paint"
          }

          test "EndFrame runs when painting fails and the error propagates" {
              use app = new HeadlessApplicationHost()
              let window = createWindow app
              let canvas = new FakeCanvas(onClear = fun () -> failwith "paint exploded")
              use presenter = new FakePresenter(canvas)

              let view (_: int) (_: int -> unit) = text "content" []

              let program =
                  Program.mkProgram (fun () -> 0, Cmd.none) (fun (msg: int) model -> model + msg, Cmd.none) view

              let failure =
                  try
                      Render.run window presenter Color.Black Theme.Default (fun _ -> None) view program

                      None
                  with ex ->
                      Some ex

              Expect.isSome failure "Frame failure should propagate"

              Expect.isTrue (failure.Value.Message.Contains "paint exploded") "Original error should propagate"

              Expect.equal presenter.EndFrameCount 1 "EndFrame should run exactly once after a failure"
          }

          test "subscriptions are disposed when the loop ends" {
              use app = new HeadlessApplicationHost()
              let window = createWindow app
              use presenter = new FakePresenter()
              let mutable viewCalls = 0
              let mutable lastModel = 0

              let view (model: int) (_: int -> unit) =
                  viewCalls <- viewCalls + 1
                  lastModel <- model
                  text "content" []

              let program =
                  Program.mkProgram (fun () -> 0, Cmd.none) (fun (msg: int) model -> model + msg, Cmd.none) view

              Render.run window presenter Color.Black Theme.Default (fun _ -> Some 1) view program

              window.PublishInput(keyEvent KeyA noModifiers)
              (window :> IWindow).RequestFrame()
              (window :> IWindow).Scheduler.Run()

              Expect.equal viewCalls 1 "Input subscription should be disposed"
              Expect.equal lastModel 0 "Disposed subscriptions must not dispatch"
              Expect.equal presenter.BeginFrameCount 1 "Frame subscription should be disposed"
          }

          test "multiple windows render and update independently" {
              use app = new HeadlessApplicationHost()
              let windowA = createWindow app
              let windowB = createWindow app
              use presenterB = new FakePresenter()
              let mutable viewCallsA = 0
              let mutable viewCallsB = 0
              let mutable modelA = 0
              let mutable modelB = 0

              let viewA (model: int) (_: int -> unit) =
                  viewCallsA <- viewCallsA + 1
                  modelA <- model
                  text "a" []

              let viewB (model: int) (_: int -> unit) =
                  viewCallsB <- viewCallsB + 1
                  modelB <- model
                  text "b" []

              let programA =
                  Program.mkProgram (fun () -> 0, Cmd.none) (fun (msg: int) model -> model + msg, Cmd.none) viewA

              let programB =
                  Program.mkProgram (fun () -> 0, Cmd.none) (fun (msg: int) model -> model + msg, Cmd.none) viewB

              use presenterAWithInput =
                  new FakePresenter(onEndFrame = once (fun () -> windowA.PublishInput(keyEvent KeyA noModifiers)))

              Render.run windowA presenterAWithInput Color.Black Theme.Default (fun _ -> Some 1) viewA programA

              Render.run windowB presenterB Color.Black Theme.Default (fun _ -> Some 1) viewB programB

              Expect.equal modelA 1 "Window A applies its own input"
              Expect.equal presenterAWithInput.BeginFrameCount 2 "Window A renders its update"
              Expect.equal modelB 0 "Window B model is untouched"
              Expect.equal viewCallsB 1 "Window B renders once"
              Expect.equal presenterB.BeginFrameCount 1 "Window B has no extra frames"
          }

          test "secondary press focuses without clicking" {
              use app = new HeadlessApplicationHost()
              let window = createWindow app
              let mutable clicks = 0
              let mutable focused = false

              use presenter =
                  new FakePresenter(
                      onEndFrame =
                          once (fun () ->
                              window.PublishInput(
                                  pointerEvent { X = 5f; Y = 5f } (Some Secondary) (Set.singleton Secondary)
                              ))
                  )

              let view (_: int) (_: int -> unit) =
                  text
                      "target"
                      [ textStyle TextStyle.Default
                        key "target"
                        onClick (fun () -> clicks <- clicks + 1)
                        onFocus (fun () -> focused <- true) ]

              let program =
                  Program.mkProgram (fun () -> 0, Cmd.none) (fun (msg: int) model -> model + msg, Cmd.none) view

              Render.run window presenter Color.Black Theme.Default (fun _ -> None) view program

              Expect.equal clicks 0 "Secondary press must not click"
              Expect.isTrue focused "Secondary press should still focus"
          }

          test "hover enter and leave follow pointer motion" {
              use app = new HeadlessApplicationHost()
              let window = createWindow app
              let mutable firstEnters = 0
              let mutable firstLeaves = 0
              let mutable secondEnters = 0
              let mutable secondLeaves = 0

              use presenter =
                  new FakePresenter(
                      onEndFrame =
                          once (fun () ->
                              window.PublishInput(pointerEvent { X = 5f; Y = 5f } None Set.empty)
                              window.PublishInput(pointerEvent { X = 5f; Y = 25f } None Set.empty)
                              window.PublishInput(pointerEvent { X = 500f; Y = 500f } None Set.empty))
                  )

              let view (_: int) (_: int -> unit) =
                  vstack
                      []
                      [ text
                            "first"
                            [ textStyle TextStyle.Default
                              key "first"
                              onMouseEnter (fun () -> firstEnters <- firstEnters + 1)
                              onMouseLeave (fun () -> firstLeaves <- firstLeaves + 1) ]
                        text
                            "second"
                            [ textStyle TextStyle.Default
                              key "second"
                              onMouseEnter (fun () -> secondEnters <- secondEnters + 1)
                              onMouseLeave (fun () -> secondLeaves <- secondLeaves + 1) ] ]

              let program =
                  Program.mkProgram (fun () -> 0, Cmd.none) (fun (msg: int) model -> model + msg, Cmd.none) view

              Render.run window presenter Color.Black Theme.Default (fun _ -> None) view program

              Expect.equal firstEnters 1 "First element entered once"
              Expect.equal firstLeaves 1 "First element left once"
              Expect.equal secondEnters 1 "Second element entered once"
              Expect.equal secondLeaves 1 "Second element left when the pointer exits"
          }

          test "onWheel receives both axes and wins over an outer onScroll" {
              use app = new HeadlessApplicationHost()
              let window = createWindow app
              let mutable wheels = []
              let mutable scrolls = 0

              use presenter =
                  new FakePresenter(
                      onEndFrame = once (fun () -> window.PublishInput(wheelEvent { X = 5f; Y = 5f } 4f 2.5f))
                  )

              let view (_: int) (_: int -> unit) =
                  vstack
                      [ onScroll (fun _ -> scrolls <- scrolls + 1) ]
                      [ vstack
                            [ onWheel (fun pointer -> wheels <- pointer.WheelDelta :: wheels) ]
                            [ text "child" [ textStyle TextStyle.Default; key "child" ] ] ]

              let program =
                  Program.mkProgram (fun () -> 0, Cmd.none) (fun (msg: int) model -> model + msg, Cmd.none) view

              Render.run window presenter Color.Black Theme.Default (fun _ -> None) view program

              Expect.equal wheels [ { X = 4f; Y = 2.5f } ] "The whole delta arrives"
              Expect.equal scrolls 0 "The outer handler does not scroll as well"
          }

          test "wheel scrolls the nearest handler in the hit chain" {
              use app = new HeadlessApplicationHost()
              let window = createWindow app
              let mutable scrollDeltas = []

              use presenter =
                  new FakePresenter(
                      onEndFrame =
                          once (fun () ->
                              window.PublishInput(wheelEvent { X = 5f; Y = 5f } 0f 2.5f)
                              window.PublishInput(wheelEvent { X = 5f; Y = 5f } 4f 0f))
                  )

              let view (_: int) (_: int -> unit) =
                  vstack
                      [ onScroll (fun delta -> scrollDeltas <- delta :: scrollDeltas) ]
                      [ text "child" [ textStyle TextStyle.Default; key "child" ] ]

              let program =
                  Program.mkProgram (fun () -> 0, Cmd.none) (fun (msg: int) model -> model + msg, Cmd.none) view

              Render.run window presenter Color.Black Theme.Default (fun _ -> None) view program

              Expect.equal
                  scrollDeltas
                  [ 4f * ScrollContainer.wheelStep; 2.5f * ScrollContainer.wheelStep ]
                  "Vertical then horizontal notches reach the scroll handler as pixels"
          }

          test "clipboard shortcuts route through the focused element" {
              use app = new HeadlessApplicationHost()
              let window = createWindow app
              let mutable pasted = []
              let mutable seenKeys = []
              let mutable clipboardSnapshots = []

              let snapshot () =
                  clipboardSnapshots <-
                      (window :> IWindow).Clipboard.GetText(CancellationToken.None).Result
                      :: clipboardSnapshots

              use presenter =
                  new FakePresenter(
                      onEndFrame =
                          once (fun () ->
                              window.PublishInput(keyEvent Tab noModifiers)
                              window.PublishInput(keyEvent KeyC { noModifiers with Ctrl = true })
                              snapshot ()
                              window.PublishInput(keyEvent KeyX { noModifiers with Ctrl = true })
                              snapshot ()

                              (window :> IWindow).Clipboard.SetText("pasted", CancellationToken.None).AsTask().Wait()

                              window.PublishInput(keyEvent KeyV { noModifiers with Ctrl = true }))
                  )

              let view (_: int) (_: int -> unit) =
                  text
                      "editor"
                      [ textStyle TextStyle.Default
                        key "editor"
                        onFocus (fun () -> ())
                        onKeyDown (fun key _ -> seenKeys <- key :: seenKeys)
                        onCopy (fun () -> "copied")
                        onCut (fun () -> "cut")
                        onPaste (fun value -> pasted <- value :: pasted) ]

              let program =
                  Program.mkProgram (fun () -> 0, Cmd.none) (fun (msg: int) model -> model + msg, Cmd.none) view

              Render.run window presenter Color.Black Theme.Default (fun _ -> None) view program
              app.Drain()

              Expect.equal
                  (List.rev clipboardSnapshots)
                  [ Some "copied"; Some "cut" ]
                  "Copy and cut write the focused element payload"

              Expect.equal pasted [ "pasted" ] "Paste delivers clipboard text to the focused element"
              Expect.equal seenKeys [ Tab ] "Handled clipboard shortcuts are consumed before OnKeyDown"
          }

          test "clipboard shortcuts without handlers reach OnKeyDown and the mapper" {
              use app = new HeadlessApplicationHost()
              let window = createWindow app
              let mutable seenKeys = []
              let mutable mapped = []

              use presenter =
                  new FakePresenter(
                      onEndFrame =
                          once (fun () ->
                              window.PublishInput(keyEvent Tab noModifiers)
                              window.PublishInput(keyEvent KeyC { noModifiers with Ctrl = true }))
                  )

              let view (_: int) (_: int -> unit) =
                  text
                      "editor"
                      [ textStyle TextStyle.Default
                        key "editor"
                        onFocus (fun () -> ())
                        onKeyDown (fun key _ -> seenKeys <- key :: seenKeys) ]

              let program =
                  Program.mkProgram (fun () -> 0, Cmd.none) (fun (msg: int) model -> model + msg, Cmd.none) view

              let mapInput (evt: InputEvent) =
                  match evt with
                  | Key keyEvent -> mapped <- keyEvent.Key :: mapped
                  | _ -> ()

                  None

              Render.run window presenter Color.Black Theme.Default mapInput view program

              Expect.equal seenKeys [ KeyC; Tab ] "Unhandled shortcut still reaches OnKeyDown"
              Expect.equal mapped [ KeyC; Tab ] "Unhandled shortcut still reaches the mapper"
          }

          test "composition events reach the focused control" {
              use app = new HeadlessApplicationHost()
              let window = createWindow app
              let mutable compositions = []
              let mutable ended = 0

              use presenter =
                  new FakePresenter(
                      onEndFrame =
                          once (fun () ->
                              window.PublishInput(keyEvent Tab noModifiers)

                              window.PublishInput(
                                  CompositionChanged
                                      { Text = "に"
                                        SelectionStart = 0
                                        SelectionLength = 1
                                        ReplacementStart = 0
                                        ReplacementLength = 1 }
                              )

                              window.PublishInput CompositionEnded)
                  )

              let view (_: int) (_: int -> unit) =
                  text
                      "editor"
                      [ textStyle TextStyle.Default
                        key "editor"
                        onFocus (fun () -> ())
                        onCompositionChanged (fun composition -> compositions <- composition.Text :: compositions)
                        onCompositionEnded (fun () -> ended <- ended + 1) ]

              let program =
                  Program.mkProgram (fun () -> 0, Cmd.none) (fun (msg: int) model -> model + msg, Cmd.none) view

              Render.run window presenter Color.Black Theme.Default (fun _ -> None) view program

              Expect.equal compositions [ "に" ] "Composition updates reach the focused element"
              Expect.equal ended 1 "Composition end reaches the focused element"
          }

          test "focus is stable across repeated requests and model updates" {
              use app = new HeadlessApplicationHost()
              let window = createWindow app
              let mutable enters = 0
              let mutable leaves = 0
              let mutable clicks = 0

              use presenter =
                  new FakePresenter(
                      onEndFrame =
                          once (fun () ->
                              window.PublishInput(keyEvent Tab noModifiers)
                              window.PublishInput(keyEvent Tab noModifiers)

                              window.PublishInput(
                                  pointerEvent { X = 5f; Y = 5f } (Some Primary) (Set.singleton Primary)
                              )

                              window.PublishInput(pointerEvent { X = 5f; Y = 5f } (Some Primary) Set.empty)
                              window.PublishInput(keyEvent KeyA noModifiers))
                  )

              let view (_: int) (_: int -> unit) =
                  vstack
                      []
                      [ text
                            "target"
                            [ textStyle TextStyle.Default
                              key "target"
                              onFocus (fun () -> enters <- enters + 1)
                              onBlur (fun () -> leaves <- leaves + 1)
                              onClick (fun () -> clicks <- clicks + 1) ] ]

              let program =
                  Program.mkProgram (fun () -> 0, Cmd.none) (fun (msg: int) model -> model + msg, Cmd.none) view

              let mapInput (evt: InputEvent) =
                  match evt with
                  | Key keyEvent when keyEvent.Key = KeyA -> Some 1
                  | _ -> None

              Render.run window presenter Color.Black Theme.Default mapInput view program

              Expect.equal clicks 1 "Click fires once"
              Expect.equal enters 1 "Focus enters exactly once"
              Expect.equal leaves 0 "Focus never leaves while the element stays keyed"
              Expect.equal presenter.BeginFrameCount 2 "Focus repaint and model update coalesce into one extra frame"
          }

          test "pointer capture routes drag move and release to the pressed element" {
              use app = new HeadlessApplicationHost()
              let window = createWindow app
              let mutable downs = []
              let mutable moves = []
              let mutable ups = []
              let mutable clicks = 0

              use presenter =
                  new FakePresenter(
                      onEndFrame =
                          once (fun () ->
                              window.PublishInput(
                                  pointerEvent { X = 5f; Y = 5f } (Some Primary) (Set.singleton Primary)
                              )

                              window.PublishInput(pointerEvent { X = 200f; Y = 200f } None (Set.singleton Primary))
                              window.PublishInput(pointerEvent { X = 200f; Y = 200f } (Some Primary) Set.empty))
                  )

              let view (_: int) (_: int -> unit) =
                  vstack
                      []
                      [ text
                            "drag"
                            [ textStyle TextStyle.Default
                              key "drag"
                              width 100f
                              height 40f
                              onPointerDown (fun point -> downs <- point :: downs)
                              onPointerMove (fun point -> moves <- point :: moves)
                              onPointerUp (fun point -> ups <- point :: ups)
                              onClick (fun () -> clicks <- clicks + 1) ] ]

              let program =
                  Program.mkProgram (fun () -> 0, Cmd.none) (fun (msg: int) model -> model + msg, Cmd.none) view

              Render.run window presenter Color.Black Theme.Default (fun _ -> None) view program

              Expect.equal downs [ { X = 5f; Y = 5f } ] "Press reports the pointer position"
              Expect.equal moves [ { X = 200f; Y = 200f } ] "Moves reach the captured element outside its bounds"
              Expect.equal ups [ { X = 200f; Y = 200f } ] "Release reports the final position"
              Expect.equal clicks 1 "Press still dispatches the click"
          }

          test "delivered pointer events request a repaint" {
              use app = new HeadlessApplicationHost()
              let window = createWindow app

              use presenter =
                  new FakePresenter(
                      onEndFrame =
                          once (fun () ->
                              window.PublishInput(
                                  pointerEvent { X = 5f; Y = 5f } (Some Primary) (Set.singleton Primary)
                              )

                              window.PublishInput(pointerEvent { X = 50f; Y = 50f } None (Set.singleton Primary)))
                  )

              let view (_: int) (_: int -> unit) =
                  text
                      "drag"
                      [ textStyle TextStyle.Default
                        key "drag-repaint"
                        width 100f
                        height 40f
                        onPointerDown (fun _ -> ())
                        onPointerMove (fun _ -> ()) ]

              let program =
                  Program.mkProgram (fun () -> 0, Cmd.none) (fun (_: int) model -> model, Cmd.none) view

              Render.run window presenter Color.Black Theme.Default (fun _ -> None) view program

              Expect.equal
                  presenter.BeginFrameCount
                  2
                  "Press and move coalesce into one extra frame so internal control state is painted"
          }

          test "pointer hover applies the cursor declared by the deepest element" {
              use app = new HeadlessApplicationHost()
              let window = createWindow app

              use presenter =
                  new FakePresenter(
                      onEndFrame = once (fun () -> window.PublishInput(pointerEvent { X = 5f; Y = 5f } None Set.empty))
                  )

              let view (_: int) (_: int -> unit) =
                  vstack
                      []
                      [ text
                            "resize"
                            [ textStyle TextStyle.Default
                              key "resize"
                              width 100f
                              height 40f
                              cursor Cursor.ResizeHorizontal ] ]

              let program =
                  Program.mkProgram (fun () -> 0, Cmd.none) (fun (_: int) model -> model, Cmd.none) view

              Render.run window presenter Color.Black Theme.Default (fun _ -> None) view program

              Expect.equal window.CursorService.Cursor Cursor.ResizeHorizontal "Hover sets the element cursor"
          }

          test "paint injects hover and pressed markers for the pointer chain" {
              use app = new HeadlessApplicationHost()
              let window = createWindow app
              let mutable snapshots = []

              use presenter =
                  new FakePresenter(
                      onEndFrame =
                          once (fun () ->
                              window.PublishInput(pointerEvent { X = 5f; Y = 5f } None Set.empty)

                              window.PublishInput(
                                  pointerEvent { X = 5f; Y = 5f } (Some Primary) (Set.singleton Primary)
                              ))
                  )

              let view (_: int) (_: int -> unit) =
                  { text "probe" [ key "probe"; width 100f; height 40f; onPointerDown ignore ] with
                      RenderCallback =
                          Some(fun _ element _ _ ->
                              snapshots <-
                                  (element.Extra.ContainsKey ElementKeys.IsHovered,
                                   element.Extra.ContainsKey ElementKeys.IsPressed)
                                  :: snapshots) }

              let program =
                  Program.mkProgram (fun () -> 0, Cmd.none) (fun (_: int) model -> model, Cmd.none) view

              Render.run window presenter Color.Black Theme.Default (fun _ -> None) view program

              Expect.equal
                  (List.head snapshots)
                  (true, true)
                  "The pressed element is marked hovered and pressed during the requested repaint"
          }

          test "hover markers reach elements without a key" {
              use app = new HeadlessApplicationHost()
              let window = createWindow app
              let mutable snapshots = []

              use presenter =
                  new FakePresenter(
                      onEndFrame = once (fun () -> window.PublishInput(pointerEvent { X = 5f; Y = 5f } None Set.empty))
                  )

              let view (_: int) (_: int -> unit) =
                  { text "probe" [ width 100f; height 40f ] with
                      RenderCallback =
                          Some(fun _ element _ _ ->
                              snapshots <-
                                  (element.Extra.ContainsKey ElementKeys.IsHovered,
                                   element.Extra.ContainsKey ElementKeys.IsPressed)
                                  :: snapshots) }

              let program =
                  Program.mkProgram (fun () -> 0, Cmd.none) (fun (_: int) model -> model, Cmd.none) view

              Render.run window presenter Color.Black Theme.Default (fun _ -> None) view program

              Expect.equal
                  (List.head snapshots)
                  (true, false)
                  "Unkeyed elements receive hover markers through their layout path"
          }

          test "open modal traps Tab focus inside the dialog" {
              use app = new HeadlessApplicationHost()
              let window = createWindow app
              let mutable focused = []

              use presenter =
                  new FakePresenter(
                      onEndFrame =
                          once (fun () ->
                              window.PublishInput(keyEvent Tab noModifiers)
                              window.PublishInput(keyEvent Tab noModifiers))
                  )

              let focusableButton label keyName =
                  button
                      label
                      [ key keyName
                        width 80f
                        height 32f
                        onFocus (fun () -> focused <- keyName :: focused)
                        onClick ignore ]

              let view (_: int) (_: int -> unit) =
                  vstack
                      []
                      [ focusableButton "Outside" "outside"
                        Dialog.create

                            "T"
                            true
                            []
                            ignore
                            (vstack [] [ focusableButton "A" "inside.a"; focusableButton "B" "inside.b" ]) ]

              let program =
                  Program.mkProgram (fun () -> 0, Cmd.none) (fun (_: int) model -> model, Cmd.none) view

              Render.run window presenter Color.Black Theme.Default (fun _ -> None) view program

              Expect.equal focused [ "inside.b"; "inside.a" ] "Tab moves between dialog buttons"
              Expect.isFalse (List.contains "outside" focused) "Focus never escapes the modal"
          }

          test "Escape closes the open dialog through its modal root" {
              use app = new HeadlessApplicationHost()
              let window = createWindow app
              let mutable closed = false

              use presenter =
                  new FakePresenter(
                      onEndFrame =
                          once (fun () ->
                              window.PublishInput(keyEvent KeyA noModifiers)
                              window.PublishInput(keyEvent Escape noModifiers))
                  )

              let view (_: int) (_: int -> unit) =
                  Dialog.create

                      "T"
                      true
                      []
                      (fun () -> closed <- true)
                      (button "Ok" [ key "dialog.ok"; onClick ignore ])

              let program =
                  Program.mkProgram (fun () -> 0, Cmd.none) (fun (_: int) model -> model, Cmd.none) view

              Render.run window presenter Color.Black Theme.Default (fun _ -> None) view program

              Expect.isTrue closed "Escape closes the dialog; other keys do not"
          }

          test "dragging past the threshold drops the payload on the target under the pointer" {
              use app = new HeadlessApplicationHost()
              let window = createWindow app
              let mutable dropped: string list = []
              let mutable clicks = 0

              let press x y =
                  window.PublishInput(pointerEvent { X = x; Y = y } (Some Primary) (Set.singleton Primary))

              let move x y =
                  window.PublishInput(pointerEvent { X = x; Y = y } None (Set.singleton Primary))

              let release x y =
                  window.PublishInput(pointerEvent { X = x; Y = y } (Some Primary) Set.empty)

              use presenter =
                  new FakePresenter(
                      onEndFrame =
                          once (fun () ->
                              // A press and release in place is a click, never a drop.
                              press 5f 5f
                              release 5f 5f
                              // A move under the threshold must not start a drag.
                              press 5f 5f
                              move 6f 6f
                              release 6f 6f
                              press 5f 5f
                              move 5f 150f
                              release 5f 150f
                              // A payload of the wrong type passes the target by.
                              press 5f 305f
                              move 5f 150f
                              release 5f 150f)
                  )

              let view (_: int) (_: int -> unit) =
                  vstack
                      []
                      [ vstack
                            [ height 100f
                              key "source"
                              draggable (box "shirt-9")
                              dragPreview (vstack [ width 20f; height 20f ] [])
                              onClick (fun () -> clicks <- clicks + 1) ]
                            []
                        vstack
                            [ height 100f
                              key "target"
                              onDrop<string> (fun p -> dropped <- dropped @ [ p ]) ]
                            []
                        vstack [ height 100f; key "other"; draggable (box 42) ] [] ]

              let program =
                  Program.mkProgram (fun () -> 0, Cmd.none) (fun (msg: int) model -> model + msg, Cmd.none) view

              Render.run window presenter Color.Black Theme.Default (fun _ -> None) view program

              Expect.equal dropped [ "shirt-9" ] "Only the drag past the threshold drops, and only a matching payload"
              Expect.equal clicks 3 "Every press on the source still clicks"
          }

          test "drag callbacks, drag-over markers, Escape cancel, and keyboard Space drag work" {
              use app = new HeadlessApplicationHost()
              let window = createWindow app
              let mutable started = 0
              let mutable ended = []
              let mutable dropped = []
              let mutable dragOverStates = []
              let mutable dragSourceStates = []

              let press x y =
                  window.PublishInput(pointerEvent { X = x; Y = y } (Some Primary) (Set.singleton Primary))

              let move x y =
                  window.PublishInput(pointerEvent { X = x; Y = y } None (Set.singleton Primary))

              let release x y =
                  window.PublishInput(pointerEvent { X = x; Y = y } (Some Primary) Set.empty)

              let mutable frame = 0

              use presenter =
                  new FakePresenter(
                      onEndFrame =
                          fun () ->
                              frame <- frame + 1

                              match frame with
                              | 1 ->
                                  // Start pointer drag over matching target and inspect frame 2 before release
                                  press 5f 5f
                                  move 5f 150f
                              | 2 ->
                                  // Escape cancels active drag without dropping
                                  window.PublishInput(keyEvent Escape noModifiers)
                              | 3 ->
                                  // Drag and miss target -> onDragEnd false
                                  press 5f 5f
                                  move 5f 250f
                                  release 5f 250f
                                  // Keyboard drag: Tab to source, Space to pick, Tab to target, Space to drop
                                  window.PublishInput(keyEvent Tab noModifiers)
                                  window.PublishInput(keyEvent Space noModifiers)
                                  window.PublishInput(keyEvent Tab noModifiers)
                                  window.PublishInput(keyEvent Space noModifiers)
                              | _ -> ()
                  )

              let view (_: int) (_: int -> unit) =
                  vstack
                      []
                      [ { vstack
                              [ height 100f
                                key "src"
                                onFocus ignore
                                draggable (box "item-1")
                                onDragStart (fun () -> started <- started + 1)
                                onDragEnd (fun ok -> ended <- ended @ [ ok ]) ]
                              [] with
                            RenderCallback =
                                Some(fun _ element _ _ ->
                                    dragSourceStates <-
                                        element.Extra.ContainsKey ElementKeys.IsDragging :: dragSourceStates) }
                        { vstack
                              [ height 100f
                                key "dst"
                                onFocus ignore
                                dragOverBackground { Color = Color.White }
                                dragOverBorder { Width = 2f; Color = Color.Black }
                                onDrop<string> (fun p -> dropped <- dropped @ [ p ]) ]
                              [] with
                            RenderCallback =
                                Some(fun _ element _ _ ->
                                    dragOverStates <-
                                        element.Extra.ContainsKey ElementKeys.IsDragOver :: dragOverStates) }
                        vstack [ height 100f; key "empty" ] [] ]

              let program =
                  Program.mkProgram (fun () -> 0, Cmd.none) (fun (msg: int) model -> model + msg, Cmd.none) view

              Render.run window presenter Color.Black Theme.Default (fun _ -> None) view program

              Expect.equal started 3 "Start fires for cancel drag, missed drag, and keyboard drag"
              Expect.equal ended [ false; false; true ] "Escape and miss end false; keyboard drop ends true"
              Expect.equal dropped [ "item-1" ] "Escape does not drop; keyboard drop delivers payload once"

              Expect.isTrue
                  (List.contains true dragOverStates)
                  "Target receives IsDragOver while hovered by compatible drag"

              Expect.isTrue (List.contains true dragSourceStates) "Source receives IsDragging while drag is active"
          }

          test "Render.runWithLookup reports keyed element rects adjusted for scroll" {
              use app = new HeadlessApplicationHost()
              let window = createWindow app
              let mutable lookupOpt: ElementRectLookup option = None
              let mutable foundChild: Rect option = None
              let mutable foundMissing: Rect option = None

              use presenter =
                  new FakePresenter(
                      onEndFrame =
                          once (fun () ->
                              lookupOpt
                              |> Option.iter (fun lookup ->
                                  foundChild <- lookup.TryFind "child-item"
                                  foundMissing <- lookup.TryFind "no-such-key"))
                  )

              let view (_: int) (_: int -> unit) =
                  vstack
                      [ yield
                            fun e ->
                                { e with
                                    Extra = e.Extra.Add(ElementKeys.ScrollOffset, box { X = 0f; Y = 15f }) } ]
                      [ vstack [ key "child-item"; width 120f; height 40f ] [] ]

              let program =
                  Program.mkProgram (fun () -> 0, Cmd.none) (fun (msg: int) model -> model + msg, Cmd.none) view

              Render.runWithLookup
                  window
                  presenter
                  Color.Black
                  (fun _ -> Theme.Default)
                  (fun _ -> None)
                  view
                  (fun lookup -> lookupOpt <- Some lookup)
                  program

              Expect.isSome foundChild "Keyed element rect is resolved after layout"
              Expect.equal foundChild.Value.Y -15f "Rect Y is adjusted by parent scroll offset"
              Expect.equal foundChild.Value.Width 120f "Rect preserves element width"
              Expect.isNone foundMissing "Missing key returns None"
          }

          test "FramePacing.summarize handles empty, single, and unsorted intervals" {
              let empty = FramePacing.summarize [||]
              Expect.equal empty.SampleCount 0 "Empty report has zero samples"
              Expect.equal empty.MedianMs 0.0 "Empty report median is 0"

              let single = FramePacing.summarize [| 16.5 |]
              Expect.equal single.SampleCount 1 "Single report count"
              Expect.floatClose Accuracy.medium single.MedianMs 16.5 "Single median"
              Expect.floatClose Accuracy.medium single.P95Ms 16.5 "Single p95"
              Expect.floatClose Accuracy.medium single.MaxMs 16.5 "Single max"
              Expect.floatClose Accuracy.medium single.LastMs 16.5 "Single last"

              let unsorted = FramePacing.summarize [| 33.0; 16.0; 17.0; 15.0; 20.0 |]
              Expect.equal unsorted.SampleCount 5 "Sample count preserves length"
              Expect.floatClose Accuracy.medium unsorted.MedianMs 17.0 "Median of 5"
              Expect.floatClose Accuracy.medium unsorted.MaxMs 33.0 "Max is 33.0"
              Expect.floatClose Accuracy.medium unsorted.LastMs 20.0 "Last is final chronological entry"
              Expect.isGreaterThanOrEqual unsorted.P95Ms 20.0 "P95 picks top bucket"
          }

          test "sceneView is discovered with scroll-adjusted bounds and paints through ISceneViewportCanvas" {
              use app = new HeadlessApplicationHost()
              let window = createWindow app
              let mutable lookupOpt: ElementRectLookup option = None
              let mutable discovered = []
              let mutable painted = []
              let canvas = FakeCanvas(onSceneViewport = fun item -> painted <- item :: painted)

              use presenter =
                  new FakePresenter(
                      canvas = canvas,
                      onEndFrame =
                          once (fun () ->
                              lookupOpt
                              |> Option.iter (fun lookup -> discovered <- lookup.FindSceneViewports()))
                  )

              let view (_: int) (_: int -> unit) =
                  vstack
                      [ yield
                            fun e ->
                                { e with
                                    Extra = e.Extra.Add(ElementKeys.ScrollOffset, box { X = 0f; Y = 10f }) } ]
                      [ sceneView "preview" [ width 200f; height 120f; cornerRadius 8f ] ]

              let program =
                  Program.mkProgram (fun () -> 0, Cmd.none) (fun (msg: int) model -> model + msg, Cmd.none) view

              Render.runWithLookup
                  window
                  presenter
                  Color.Black
                  (fun _ -> Theme.Default)
                  (fun _ -> None)
                  view
                  (fun lookup -> lookupOpt <- Some lookup)
                  program

              Expect.equal discovered.Length 1 "Exactly one scene viewport is discovered"
              let vpKey, vpRect = List.head discovered
              Expect.equal vpKey "preview" "Viewport key matches"
              Expect.equal vpRect.Y -10f "Discovered viewport Y is scroll-adjusted"
              Expect.equal vpRect.Width 200f "Viewport width matches"
              Expect.equal vpRect.Height 120f "Viewport height matches"
              Expect.isFalse painted.IsEmpty "Paint invokes DrawSceneViewport on ISceneViewportCanvas"
              let paintKey, paintRect, paintRadius = List.head painted
              Expect.equal paintKey "preview" "Painted key matches"
              Expect.equal paintRect.Width 200f "Painted rect width matches"
              Expect.equal paintRadius 8f "Painted corner radius matches"
          } ]
