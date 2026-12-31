module Fenix.Elmish.Tests.AllocationTests

open System
open Expecto
open Fenix.Core
open Fenix.Dsl
open Fenix.Dsl.Leaves
open Fenix.Dsl.Props
open Fenix.Layout
open Fenix.Platform.Headless
open Fenix.Platform
open Fenix.Presentation
open Fenix.Elmish
open Fenix.Elmish.Tests.Harness

let private allocated (action: unit -> 'T) =
    let before = GC.GetAllocatedBytesForCurrentThread()
    let result = action ()
    let bytes = GC.GetAllocatedBytesForCurrentThread() - before
    bytes, result

let private pill children =
    hstack
        [ background { Color = Color.Black }
          cornerRadius 6f
          paddingHorizontal 14f
          paddingVertical 7f
          gap 10f
          align Align.Center ]
        children

let private number (text: string) =
    Leaves.text text [ fontSize 22f; bold; foreground Color.White ]

let private score () =
    hstack [ gap 6f ] [ pill [ number "3" ]; pill [ number "1:20" ]; pill [ number "4" ] ]

let private kills () =
    vstack
        [ gap 6f ]
        [ for line in 1..5 do
              pill
                  [ number $"Player {line}"
                    Leaves.text "killed" []
                    number $"Player {line + 5}" ] ]

let private players () =
    vstack
        [ gap 2f ]
        [ for player in 1..10 do
              hstack
                  [ gap 12f; height 24f ]
                  [ Leaves.text $"Player {player}" [ grow 1f; bold ]
                    Leaves.text (string player) [ width 40f ]
                    Leaves.text "2" [ width 40f ] ] ]

let private state (value: int) =
    pill [ number (string value); number "90" ]

/// The shape of a game HUD, 73 elements, of which one shows a number that changes.
let private hud value =
    overlay [ widthFill; heightFill ] [ score (); kills (); players (); state value ]

let private memoizedHud value =
    overlay
        [ widthFill; heightFill ]
        [ View.memo "score" () score
          View.memo "kills" () kills
          View.memo "players" () players
          state value ]

/// Without optimizations every local function is an object.
let private rebuildLimit, partLimit =
#if DEBUG
    500_000L, 110_000L
#else
    420_000L, 90_000L
#endif

let private frameBytes (view: int -> Element) =
    use app = new HeadlessApplicationHost()
    let window = createWindow app
    let mutable last = 0L
    let samples = ResizeArray<int64>()

    use presenter =
        new FakePresenter(
            onEndFrame =
                fun () ->
                    if last > 0L then
                        samples.Add(GC.GetAllocatedBytesForCurrentThread() - last)

                    if samples.Count < 40 then
                        last <- GC.GetAllocatedBytesForCurrentThread()
                        window.PublishInput(keyEvent KeyA noModifiers)
        )

    let program =
        Program.mkProgram (fun () -> 0, Cmd.none) (fun (msg: int) model -> model + msg, Cmd.none) (fun model _ ->
            view model)

    Render.run window presenter Color.Black Theme.Default (fun _ -> Some 1) (fun model _ -> view model) program
    samples.Sort()
    samples[samples.Count / 2]

let private measure _ _ : TextMetrics =
    { Width = 100f
      Height = 20f
      Baseline = 16f }

let private screen: Size = { Width = 1280f; Height = 720f }

let private same (left: 'T) (right: 'T) = obj.ReferenceEquals(left, right)

let tests =
    testList
        "Allocation"
        [ test "passes that change nothing return the same tree" {
              let themed = Render.injectTheme Theme.Default (hud 1)

              let marks () =
                  themed
                  |> Render.markInteraction Set.empty Set.empty []
                  |> Render.markDrag None None None []
                  |> Render.markFocus None

              Expect.isTrue (same (marks ()) themed) "no mark, no copy"
              Expect.isTrue (same (Render.injectTheme Theme.Default themed) themed) "a themed tree stays"

              let store = ControlStateStore()
              let keyed = ControlState.resolve store themed
              Expect.isTrue (same keyed themed) "no element needs a key"
              marks () |> ignore
              let bytes, _ = allocated marks
              Expect.isLessThan bytes 10_000L "a copy of the tree would take over 100 KB"
          }

          test "a mark copies only the way down to its element" {
              let themed = Render.injectTheme Theme.Default (hud 1)

              let hovered = Render.markInteraction (Set.singleton [ 1; 2 ]) Set.empty [] themed

              Expect.isFalse (same hovered themed) "the root changed"
              Expect.isTrue (same hovered.Children[0] themed.Children[0]) "a sibling did not"
              Expect.isTrue (same hovered.Children[1].Children[1] themed.Children[1].Children[1]) "nor a near one"

              Expect.isTrue
                  (hovered.Children[1].Children[2].Extra.ContainsKey ElementKeys.IsHovered)
                  "the element is marked"

              let cleared = Render.markInteraction Set.empty Set.empty [] hovered

              Expect.isFalse
                  (cleared.Children[1].Children[2].Extra.ContainsKey ElementKeys.IsHovered)
                  "and cleared afterwards"
          }

          test "a memoized view is built, themed and laid out once per input" {
              let store = ControlStateStore()
              let mutable built = 0

              let frame input theme =
                  let resolved =
                      vstack
                          []
                          [ View.memo "part" input (fun (value: int) ->
                                built <- built + 1
                                Leaves.text (string value) [ bold ]) ]
                      |> ControlState.resolve store

                  let themed = Render.injectTheme theme resolved
                  let node = ToLayout.toLayoutNode measure themed
                  LayoutCompute.compute screen node |> ignore
                  themed.Children[0], node.Children[0]

              let element, node = frame 1 Theme.Default
              let again, sameNode = frame 1 Theme.Default
              Expect.equal built 1 "the same input does not build again"
              Expect.isTrue (same element again) "the themed subtree is kept"
              Expect.isTrue (same node sameNode) "and so is its layout"

              let dark =
                  { Theme.Default with
                      BorderWidth = Theme.Default.BorderWidth + 1f }

              let restyled, _ = frame 1 dark
              Expect.equal built 1 "a theme does not build it again"
              Expect.isTrue (same restyled.Theme.Value dark) "but reaches it"

              let changed, _ = frame 2 dark
              Expect.equal built 2 "a new input does"
              Expect.equal changed.Text (Some "2") "with the new content"

              let _, before = frame 2 dark
              store.MeasureGeneration <- store.MeasureGeneration + 1
              let _, after = frame 2 dark
              Expect.isFalse (same before after) "a new scale measures the text again"
          }

          test "view state inside a memoized view still updates" {
              let store = ControlStateStore()
              let mutable change = ignore

              let frame () =
                  let root =
                      View.memo "part" 1 (fun _ ->
                          vstack
                              []
                              [ Stateful.create 0 (fun value set ->
                                    change <- set
                                    Leaves.text (string value) []) ])
                      |> ControlState.resolve store

                  root.Children[0].Text

              Expect.equal (frame ()) (Some "0") "the initial value"
              change 5
              Expect.equal (frame ()) (Some "5") "the new one, although the input is the same"
              Expect.equal (frame ()) (Some "5") "and it stays"
          }

          test "a memoized HUD pays only for the part that changes" {
              let whole = frameBytes hud
              let parts = frameBytes memoizedHud
              Expect.isLessThan whole rebuildLimit "a full rebuild"
              Expect.isLessThan parts partLimit "only the state of the player"
          } ]
