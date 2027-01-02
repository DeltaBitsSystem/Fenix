module Fenix.Elmish.Tests.TouchScrollTests

open System
open Expecto
open Fenix.Core
open Fenix.Layout
open Fenix.Dsl
open Fenix.Dsl.Props
open Fenix.Platform
open Fenix.Platform.Headless
open Fenix.Elmish
open Fenix.Elmish.Tests.Harness
open Fenix.Controls

let private touchEvent id pos changedButton buttons timestamp : InputEvent =
    Pointer
        { Id = id
          Kind = Touch
          Position = pos
          ChangedButton = changedButton
          Buttons = buttons
          Pressure = Some 1f
          WheelDelta = { X = 0f; Y = 0f }
          Modifiers = noModifiers
          Timestamp = timestamp }

let tests =
    testList
        "TouchScroll"
        [ test "moveTouch stays below slop until distance reaches TouchSlop" {
              let start = { X = 100f; Y = 200f }
              let t0 = TouchScroll.beginTouch 1L start 1_000_000_000L true
              let t1, delta1 = TouchScroll.moveTouch t0 { X = 100f; Y = 205f } 1_016_000_000L

              Expect.isFalse t1.IsScrolling "5px movement is below 8px touch slop"
              Expect.isNone delta1 "No scroll delta before crossing slop"

              let t2, delta2 = TouchScroll.moveTouch t1 { X = 100f; Y = 212f } 1_032_000_000L

              Expect.isTrue t2.IsScrolling "12px movement crosses touch slop"
              Expect.equal delta2 (Some 7f) "Delta is Y difference from previous touch position"
          }

          test "moveTouch never enters scrolling when HasScrollTarget is false" {
              let t0 = TouchScroll.beginTouch 1L { X = 10f; Y = 10f } 0L false
              let t1, delta = TouchScroll.moveTouch t0 { X = 10f; Y = 80f } 16_000_000L

              Expect.isFalse t1.IsScrolling "Cannot scroll without a scroll target"
              Expect.isNone delta "No scroll delta emitted"
          }

          test "endTouch starts fling above minimum velocity and decays to rest" {
              let t0 = TouchScroll.beginTouch 1L { X = 50f; Y = 300f } 0L true
              let t1, _ = TouchScroll.moveTouch t0 { X = 50f; Y = 250f } 16_000_000L
              let t2, _ = TouchScroll.moveTouch t1 { X = 50f; Y = 200f } 32_000_000L

              let fling = TouchScroll.endTouch t2
              Expect.isSome fling "Fast swipe should start fling"

              let mutable current = fling
              let mutable steps = 0
              let mutable totalDelta = 0f

              while current.IsSome && steps < 500 do
                  steps <- steps + 1
                  let delta, next = TouchScroll.stepFling 0.016f current.Value
                  totalDelta <- totalDelta + delta
                  current <- next

              Expect.isNone current "Fling should settle to rest"
              Expect.isTrue (totalDelta < -50f) "Upward swipe should produce negative scroll deltas"
              Expect.isGreaterThan steps 5 "Fling should span multiple frames"
          }

          test "Render.attach is non-blocking and disposes cleanly" {
              use app = new HeadlessApplicationHost()
              let window = createWindow app
              use presenter = new FakePresenter()

              let view (_: int) (_: int -> unit) = text "hello" []
              let program = Program.mkSimple (fun () -> 0) (fun msg model -> model + msg) view

              let session =
                  Render.attach window presenter Color.Black Theme.Default (fun _ -> None) program

              Expect.isTrue window.Scheduler.Pending "Attach requests an initial frame without blocking"
              (window :> IWindow).Scheduler.Run()
              Expect.equal presenter.BeginFrameCount 1 "Scheduler run renders the initial frame"

              session.Dispose()
              window.PublishInput(keyEvent KeyA noModifiers)
              Expect.isFalse window.Scheduler.Pending "Disposed session ignores further events"
          }

          test "SurfaceUnavailable pauses rendering and SurfaceAvailable resumes it" {
              use app = new HeadlessApplicationHost()
              let window = createWindow app
              use presenter = new FakePresenter()

              let view (_: int) (_: int -> unit) = text "surface" []
              let program = Program.mkSimple (fun () -> 0) (fun _ model -> model) view

              use _session =
                  Render.attach window presenter Color.Black Theme.Default (fun _ -> None) program

              (window :> IWindow).Scheduler.Run()
              Expect.equal presenter.BeginFrameCount 1 "Initial frame rendered"

              window.PublishWindow(SurfaceChanged SurfaceUnavailable)
              (window :> IWindow).RequestFrame()
              (window :> IWindow).Scheduler.Run()
              Expect.equal presenter.BeginFrameCount 1 "Unavailable surface skips BeginFrame"

              window.PublishWindow(SurfaceChanged SurfaceAvailable)
              (window :> IWindow).Scheduler.Run()
              Expect.equal presenter.BeginFrameCount 2 "SurfaceAvailable resumes rendering"
          }

          test "SafeArea insets offset root layout content while Edges.Zero does not" {
              use app = new HeadlessApplicationHost()
              let window = createWindow app
              let canvas = FakeCanvas()
              use presenter = new FakePresenter(canvas = canvas)

              let view (_: int) (_: int -> unit) =
                  vstack [ width 100f; height 50f; background { Color = Color.White } ] []

              let program = Program.mkSimple (fun () -> 0) (fun _ model -> model) view

              use _session =
                  Render.attach window presenter Color.Black Theme.Default (fun _ -> None) program

              (window :> IWindow).Scheduler.Run()
              let firstRect = canvas.Rects |> List.last
              Expect.equal firstRect.X 0f "Without safe area X starts at 0"
              Expect.equal firstRect.Y 0f "Without safe area Y starts at 0"

              let current = (window :> IWindow).Metrics

              window.SetMetrics
                  { current with
                      SafeArea =
                          { Top = 40f
                            Right = 16f
                            Bottom = 32f
                            Left = 16f } }

              (window :> IWindow).Scheduler.Run()
              let insetRect = canvas.Rects |> List.last
              Expect.equal insetRect.X 16f "SafeArea left inset shifts content X"
              Expect.equal insetRect.Y 40f "SafeArea top inset shifts content Y"
          }

          test "state a view keeps for itself makes the view again when it changes" {
              use app = new HeadlessApplicationHost()
              let window = createWindow app
              use presenter = new FakePresenter()
              let seen = ResizeArray<int>()

              let view (_: int) (_: int -> unit) =
                  Stateful.create 0 (fun count set ->
                      seen.Add count
                      button "Add" [ key "add"; width 200f; height 60f; onClick (fun () -> set (count + 1)) ])

              let program = Program.mkSimple (fun () -> 0) (fun _ model -> model) view

              use _session =
                  Render.attach window presenter Color.Black Theme.Default (fun _ -> None) program

              (window :> IWindow).Scheduler.Run()

              for _ in 1..2 do
                  window.PublishInput(pointerEvent { X = 20f; Y = 20f } (Some Primary) (set [ Primary ]))
                  window.PublishInput(pointerEvent { X = 20f; Y = 20f } (Some Primary) Set.empty)
                  Expect.isTrue window.Scheduler.Pending "the change asks for a frame"
                  (window :> IWindow).Scheduler.Run()

              Expect.equal (Seq.last seen) 2 "the view was made with the new state"
          }

          test "parts built late get the theme too, in pictures as in the window" {
              let red = Color.hex "#ff0000"

              let theme =
                  { Theme.Default with
                      Accent =
                          { Theme.Default.Accent with
                              Primary = red } }

              let list =
                  VirtualList.create 3 20f [] (fun _ ->
                      vstack [ themed (fun theme -> [ background { Color = theme.Accent.Primary } ]) ] [])

              let rec all (element: Element) =
                  element :: List.collect all element.Children

              let painted =
                  ElementTree.prepare theme list
                  |> all
                  |> List.choose _.Background
                  |> List.filter (fun brush -> brush.Color = red)

              Expect.hasLength painted 3 "the three rows have the accent of the theme"
          }

          test "a virtual list makes only the rows in sight, also after scrolling" {
              use app = new HeadlessApplicationHost()
              let window = createWindow app
              use presenter = new FakePresenter()
              let made = Collections.Generic.HashSet<int>()
              let mutable clicked = -1

              let view (_: int) (_: int -> unit) =
                  VirtualList.create 100_000 20f [ key "list"; widthFill; heightFill ] (fun index ->
                      made.Add index |> ignore

                      button
                          $"{index}"
                          [ key $"row.{index}"
                            widthFill
                            heightFill
                            onClick (fun () -> clicked <- index) ])

              let program = Program.mkSimple (fun () -> 0) (fun _ model -> model) view

              use _session =
                  Render.attach window presenter Color.Black Theme.Default (fun _ -> None) program

              let frames count =
                  for _ in 1..count do
                      (window :> IWindow).Scheduler.Run()

              frames 3
              Expect.isLessThan made.Count 100 "few rows of the many"
              Expect.isTrue (made.Contains 0) "the first ones"
              made.Clear()

              // The window is 600 high, so 30 rows are in sight.
              for _ in 1..40 do
                  window.PublishInput(wheelEvent { X = 100f; Y = 100f } 0f (-100f / ScrollContainer.wheelStep))
                  frames 2

              Expect.isTrue (Seq.forall made.Contains [ 200..229 ]) "the ones where it was scrolled to"
              Expect.isLessThan made.Count 300 "and none far from the way"

              window.PublishInput(pointerEvent { X = 100f; Y = 30f } (Some Primary) (set [ Primary ]))
              window.PublishInput(pointerEvent { X = 100f; Y = 30f } (Some Primary) Set.empty)
              Expect.equal clicked 201 "a click is on the row under it"
          }

          test "touch tap fires OnClick on release without setting sticky hover" {
              use app = new HeadlessApplicationHost()
              let window = createWindow app
              use presenter = new FakePresenter()
              let mutable clicks = 0
              let mutable hovers = 0

              let view (model: int) (dispatch: int -> unit) =
                  vstack
                      [ widthFill; heightFill ]
                      [ button
                            "Tap"
                            [ key "tap-btn"
                              width 200f
                              height 60f
                              onClick (fun () ->
                                  clicks <- clicks + 1
                                  dispatch 1)
                              onMouseEnter (fun () -> hovers <- hovers + 1) ] ]

              let program = Program.mkSimple (fun () -> 0) (fun msg model -> model + msg) view

              use _session =
                  Render.attach window presenter Color.Black Theme.Default (fun _ -> None) program

              (window :> IWindow).Scheduler.Run()

              window.PublishInput(touchEvent 1L { X = 40f; Y = 25f } (Some Primary) (Set.singleton Primary) 1_000_000L)
              (window :> IWindow).Scheduler.Run()
              Expect.equal clicks 0 "Tap does not fire on touch down"

              window.PublishInput(touchEvent 1L { X = 42f; Y = 26f } None (Set.singleton Primary) 8_000_000L)
              (window :> IWindow).Scheduler.Run()
              Expect.equal hovers 0 "Touch move must not trigger hover"

              window.PublishInput(touchEvent 1L { X = 42f; Y = 26f } (Some Primary) Set.empty 16_000_000L)
              (window :> IWindow).Scheduler.Run()
              Expect.equal clicks 1 "Tap fires OnClick on touch release"
          }

          test "touch drag scrolls ScrollContainer, suppresses click, and flings until rest" {
              use app = new HeadlessApplicationHost()
              let window = createWindow app
              use presenter = new FakePresenter()
              let mutable clicks = 0
              let scrollDeltas = ResizeArray<float32>()

              let view (_: int) (_: int -> unit) =
                  let items =
                      [ for i in 1..20 ->
                            vstack
                                [ key (sprintf "row-%d" i)
                                  height 60f
                                  onClick (fun () -> clicks <- clicks + 1) ]
                                [] ]

                  vstack
                      [ widthFill; heightFill; onScroll (fun delta -> scrollDeltas.Add delta) ]
                      [ vstack [ widthFill ] items ]

              let program = Program.mkSimple (fun () -> 0) (fun _ model -> model) view

              use _session =
                  Render.attach window presenter Color.Black Theme.Default (fun _ -> None) program

              (window :> IWindow).Scheduler.Run()
              let initialFrames = presenter.BeginFrameCount

              window.PublishInput(touchEvent 1L { X = 100f; Y = 300f } (Some Primary) (Set.singleton Primary) 0L)
              (window :> IWindow).Scheduler.Run()

              window.PublishInput(touchEvent 1L { X = 100f; Y = 260f } None (Set.singleton Primary) 16_000_000L)
              (window :> IWindow).Scheduler.Run()

              window.PublishInput(touchEvent 1L { X = 100f; Y = 210f } None (Set.singleton Primary) 32_000_000L)
              (window :> IWindow).Scheduler.Run()

              let dragCount = scrollDeltas.Count
              Expect.isGreaterThanOrEqual dragCount 2 "Touch drag dispatches scroll deltas"

              window.PublishInput(touchEvent 1L { X = 100f; Y = 210f } (Some Primary) Set.empty 40_000_000L)
              (window :> IWindow).Scheduler.Run()

              Expect.equal clicks 0 "Dragging must suppress OnClick on release"
              Expect.isGreaterThan scrollDeltas.Count dragCount "Fling continues dispatching scroll across frames"

              Expect.isGreaterThan
                  presenter.BeginFrameCount
                  (initialFrames + 3)
                  "Fling renders multiple deceleration frames"

              Expect.isFalse window.Scheduler.Pending "Fling settles back to idle"
          }

          test "touch cancel clears press without firing OnClick" {
              use app = new HeadlessApplicationHost()
              let window = createWindow app
              use presenter = new FakePresenter()
              let mutable clicks = 0

              let view (_: int) (_: int -> unit) =
                  button
                      "Cancel"
                      [ key "cancel-btn"
                        width 200f
                        height 60f
                        onClick (fun () -> clicks <- clicks + 1) ]

              let program = Program.mkSimple (fun () -> 0) (fun _ model -> model) view

              use _session =
                  Render.attach window presenter Color.Black Theme.Default (fun _ -> None) program

              (window :> IWindow).Scheduler.Run()

              window.PublishInput(touchEvent 1L { X = 40f; Y = 25f } (Some Primary) (Set.singleton Primary) 0L)
              (window :> IWindow).Scheduler.Run()

              window.PublishInput(touchEvent 1L { X = 40f; Y = 25f } None Set.empty 16_000_000L)
              (window :> IWindow).Scheduler.Run()

              Expect.equal clicks 0 "Touch cancel must not fire OnClick"
          }

          test "tapping a scrolled ScrollContainer hits the visually scrolled item" {
              use app = new HeadlessApplicationHost()
              let window = createWindow app
              use presenter = new FakePresenter()
              let mutable selected = 0
              let theme = Theme.Default

              let view (_: int) (_: int -> unit) =
                  let items =
                      [ for i in 1..20 ->
                            hstack
                                [ key (sprintf "scroll-item-%d" i)
                                  widthFill
                                  height 100f
                                  shrink 0f
                                  onClick (fun () -> selected <- i) ]
                                [] ]

                  ScrollContainer.create
                      [ key "scroll-hit-test"; direction Direction.Column; widthFill; heightFill ]
                      items

              let program = Program.mkSimple (fun () -> 0) (fun _ model -> model) view

              use _session =
                  Render.attach window presenter Color.Black theme (fun _ -> None) program

              (window :> IWindow).Scheduler.Run()

              window.PublishInput(wheelEvent { X = 100f; Y = 100f } 0f (-300f / ScrollContainer.wheelStep))
              (window :> IWindow).Scheduler.Run()

              window.PublishInput(touchEvent 1L { X = 100f; Y = 50f } (Some Primary) (Set.singleton Primary) 0L)
              (window :> IWindow).Scheduler.Run()

              window.PublishInput(touchEvent 1L { X = 100f; Y = 50f } (Some Primary) Set.empty 16_000_000L)
              (window :> IWindow).Scheduler.Run()

              Expect.equal selected 4 "Scrolling 300px down puts item #4 at Y=50"
          }

          test "tapping a TextInput focuses it and starts the text input service" {
              use app = new HeadlessApplicationHost()
              let window = createWindow app
              use presenter = new FakePresenter()
              let theme = Theme.Default

              let view (value: string) (dispatch: string -> unit) =
                  vstack
                      [ widthFill; heightFill ]
                      [ TextInput.create
                            value
                            "placeholder"
                            [ key "touch-input"; width 300f; height 48f; shrink 0f ]
                            dispatch ]

              let program = Program.mkSimple (fun () -> "") (fun next _ -> next) view

              use _session =
                  Render.attach window presenter Color.Black theme (fun _ -> None) program

              (window :> IWindow).Scheduler.Run()

              window.PublishInput(touchEvent 1L { X = 40f; Y = 20f } (Some Primary) (Set.singleton Primary) 0L)
              (window :> IWindow).Scheduler.Run()

              window.PublishInput(touchEvent 1L { X = 40f; Y = 20f } (Some Primary) Set.empty 16_000_000L)
              (window :> IWindow).Scheduler.Run()

              Expect.isTrue window.TextInputService.IsStarted "Tapping a TextInput must start IME text input"
          }

          test "tapping a flinging list stops fling without clicking an item" {
              use app = new HeadlessApplicationHost()
              let window = createWindow app
              use presenter = new FakePresenter()
              let mutable clicks = 0
              let theme = Theme.Default

              let view (_: int) (_: int -> unit) =
                  let items =
                      [ for i in 1..20 ->
                            hstack
                                [ key (sprintf "fling-item-%d" i)
                                  widthFill
                                  height 80f
                                  shrink 0f
                                  onClick (fun () -> clicks <- clicks + 1) ]
                                [] ]

                  ScrollContainer.create [ key "fling-catch"; direction Direction.Column; widthFill; heightFill ] items

              let program = Program.mkSimple (fun () -> 0) (fun _ model -> model) view

              use _session =
                  Render.attach window presenter Color.Black theme (fun _ -> None) program

              (window :> IWindow).Scheduler.Run()

              window.PublishInput(touchEvent 1L { X = 100f; Y = 400f } (Some Primary) (Set.singleton Primary) 0L)
              window.PublishInput(touchEvent 1L { X = 100f; Y = 320f } None (Set.singleton Primary) 16_000_000L)
              window.PublishInput(touchEvent 1L { X = 100f; Y = 220f } None (Set.singleton Primary) 32_000_000L)
              window.PublishInput(touchEvent 1L { X = 100f; Y = 220f } (Some Primary) Set.empty 40_000_000L)

              window.Scheduler.Fire()

              window.PublishInput(
                  touchEvent 2L { X = 100f; Y = 220f } (Some Primary) (Set.singleton Primary) 60_000_000L
              )

              window.PublishInput(touchEvent 2L { X = 100f; Y = 220f } (Some Primary) Set.empty 76_000_000L)
              (window :> IWindow).Scheduler.Run()

              Expect.equal clicks 0 "Catching a flinging list must not accidentally click an item"
          } ]
