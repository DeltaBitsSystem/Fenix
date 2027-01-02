module Fenix.Elmish.Tests.InteractionTests

open Expecto
open Fenix.Core
open Fenix.Dsl
open Fenix.Dsl.Props
open Fenix.Platform
open Fenix.Platform.Headless
open Fenix.Presentation
open Fenix.Render
open Fenix.Elmish
open Fenix.Elmish.Tests.Harness
open Fenix.Controls

let theme = Theme.Default

let tests =
    testList
        "Interaction"
        [ test "leaf buttons are keyboard reachable and disabled actions cannot be clicked" {
              use app = new HeadlessApplicationHost()
              let window = createWindow app
              let mutable disabledClicks = 0
              let mutable enabledClicks = 0

              use presenter =
                  new FakePresenter(
                      onEndFrame =
                          once (fun () ->
                              window.PublishInput(
                                  pointerEvent { X = 5f; Y = 5f } (Some Primary) (Set.singleton Primary)
                              )

                              window.PublishInput(pointerEvent { X = 5f; Y = 5f } (Some Primary) Set.empty)
                              window.PublishInput(keyEvent Tab noModifiers)
                              window.PublishInput(keyEvent Enter noModifiers))
                  )

              let view () _ =
                  vstack
                      []
                      [ button
                            "disabled"
                            [ width 200f
                              height 32f
                              enabled false
                              onClick (fun () -> disabledClicks <- disabledClicks + 1) ]
                        button
                            "enabled"
                            [ width 200f
                              height 32f
                              onClick (fun () -> enabledClicks <- enabledClicks + 1) ] ]

              let program =
                  Program.mkProgram (fun () -> (), Cmd.none) (fun () () -> (), Cmd.none) view

              Render.run window presenter Color.Black theme (fun _ -> None) view program
              Expect.equal disabledClicks 0 "Disabled actions must not dispatch"
              Expect.equal enabledClicks 1 "Tab and Enter can activate ordinary DSL buttons"
          }
          test "a button click is consumed before app input mapping" {
              use app = new HeadlessApplicationHost()
              let window = createWindow app
              let mutable buttonClicks = 0
              let mutable leakedInputs = 0

              use presenter =
                  new FakePresenter(
                      onEndFrame =
                          once (fun () ->
                              window.PublishInput(
                                  pointerEvent { X = 5f; Y = 5f } (Some Primary) (Set.singleton Primary)
                              )

                              window.PublishInput(pointerEvent { X = 5f; Y = 5f } (Some Primary) Set.empty))
                  )

              let view () _ =
                  vstack
                      []
                      [ button "hit" [ width 200f; height 32f; onClick (fun () -> buttonClicks <- buttonClicks + 1) ] ]

              let program =
                  Program.mkProgram (fun () -> (), Cmd.none) (fun () () -> (), Cmd.none) view

              Render.run
                  window
                  presenter
                  Color.Black
                  theme
                  (fun _ ->
                      leakedInputs <- leakedInputs + 1
                      None)
                  view
                  program

              Expect.equal buttonClicks 1 "the button receives the click"

              Expect.equal leakedInputs 0 "a UI click must not also reach the application input mapping"
          }
          test "explicit focus requests apply once and do not steal later pointer focus" {
              use app = new HeadlessApplicationHost()
              let window = createWindow app
              let mutable latest = "", ""

              use presenter =
                  new FakePresenter(
                      onEndFrame =
                          once (fun () ->
                              window.PublishInput(TextCommitted "X")

                              window.PublishInput(
                                  pointerEvent { X = 5f; Y = 5f } (Some Primary) (Set.singleton Primary)
                              )

                              window.PublishInput(pointerEvent { X = 5f; Y = 5f } (Some Primary) Set.empty)
                              window.PublishInput(TextCommitted "Y"))
                  )

              let view (first, second) dispatch =
                  vstack
                      [ requestFocus "second" 1L ]
                      [ TextInput.create first "" [ key "first"; width 200f; height 32f ] (fun value ->
                            dispatch (value, second))
                        TextInput.create second "" [ key "second"; width 200f; height 32f ] (fun value ->
                            dispatch (first, value)) ]

              let update value _ =
                  latest <- value
                  value, Cmd.none

              let program = Program.mkProgram (fun () -> ("", ""), Cmd.none) update view
              Render.run window presenter Color.Black theme (fun _ -> None) view program
              Expect.equal latest ("Y", "X") "Requested focus must be useful without repeated stealing"
          }
          test "code editor keyboard and text bursts use the latest model before another frame" {
              use app = new HeadlessApplicationHost()
              let window = createWindow app
              let mutable latest = "abc"

              use presenter =
                  new FakePresenter(
                      onEndFrame =
                          once (fun () ->
                              window.PublishInput(
                                  pointerEvent { X = 5f; Y = 5f } (Some Primary) (Set.singleton Primary)
                              )

                              window.PublishInput(pointerEvent { X = 5f; Y = 5f } (Some Primary) Set.empty)
                              window.PublishInput(keyEvent End noModifiers)
                              window.PublishInput(TextCommitted "X")
                              window.PublishInput(TextCommitted "Y"))
                  )

              let view state dispatch =
                  CodeEditor.create state dispatch [ width 400f; height 200f ]

              let update state _ =
                  latest <- CodeEditorState.text state
                  state, Cmd.none

              let program =
                  Program.mkProgram (fun () -> CodeEditorState.ofText "abc", Cmd.none) update view

              Render.run window presenter Color.Black theme (fun _ -> None) view program
              Expect.equal latest "abcXY" "No cursor movement or keystroke may be lost between frames"
          }
          test "typing keeps focus on a TextInput across model updates" {
              use app = new HeadlessApplicationHost()
              let window = createWindow app
              let mutable changes = []

              use presenter =
                  new FakePresenter(
                      onEndFrame =
                          once (fun () ->
                              window.PublishInput(
                                  pointerEvent { X = 5f; Y = 5f } (Some Primary) (Set.singleton Primary)
                              )

                              window.PublishInput(pointerEvent { X = 5f; Y = 5f } (Some Primary) Set.empty)
                              window.PublishInput(TextCommitted "hello")
                              window.PublishInput(TextCommitted "!"))
                  )

              let view (text: string) (dispatch: string -> unit) =
                  vstack
                      []
                      [ TextInput.create text "Name" [ key "name"; width 200f; height 32f ] (fun value ->
                            changes <- value :: changes
                            dispatch value) ]

              let program =
                  Program.mkProgram (fun () -> "", Cmd.none) (fun (value: string) _ -> value, Cmd.none) view

              Render.run window presenter Color.Black theme (fun _ -> None) view program

              Expect.equal
                  (List.rev changes)
                  [ "hello"; "hello!" ]
                  "The same control keeps the text stream after the model update"
          }

          test "slider drag reports values through the model" {
              use app = new HeadlessApplicationHost()
              let window = createWindow app
              let mutable values = []

              use presenter =
                  new FakePresenter(
                      onEndFrame =
                          once (fun () ->
                              window.PublishInput(
                                  pointerEvent { X = 100f; Y = 10f } (Some Primary) (Set.singleton Primary)
                              )

                              window.PublishInput(pointerEvent { X = 150f; Y = 10f } None (Set.singleton Primary))
                              window.PublishInput(pointerEvent { X = 150f; Y = 10f } (Some Primary) Set.empty))
                  )

              let view (value: float32) (dispatch: float32 -> unit) =
                  vstack
                      []
                      [ Slider.create value 0f 100f [ key "slider"; width 200f; height 20f ] (fun next ->
                            values <- next :: values
                            dispatch next) ]

              let program =
                  Program.mkProgram (fun () -> 50f, Cmd.none) (fun (value: float32) _ -> value, Cmd.none) view

              Render.run window presenter Color.Black theme (fun _ -> None) view program

              let last = List.head values
              Expect.isTrue (last > 50f) "Dragging right increases the value"
              Expect.isTrue (abs (last - 75f) <= 10f) "The value follows the pointer over the track"
          }

          test "checkbox click toggles through the model" {
              use app = new HeadlessApplicationHost()
              let window = createWindow app
              let mutable toggles = []

              use presenter =
                  new FakePresenter(
                      onEndFrame =
                          once (fun () ->
                              window.PublishInput(
                                  pointerEvent { X = 5f; Y = 5f } (Some Primary) (Set.singleton Primary)
                              )

                              window.PublishInput(pointerEvent { X = 5f; Y = 5f } (Some Primary) Set.empty))
                  )

              let view (checked': bool) (dispatch: bool -> unit) =
                  vstack
                      []
                      [ Checkbox.create checked' "Enable" [ key "check"; width 200f; height 32f ] (fun value ->
                            toggles <- value :: toggles
                            dispatch value) ]

              let program =
                  Program.mkProgram (fun () -> false, Cmd.none) (fun (value: bool) _ -> value, Cmd.none) view

              Render.run window presenter Color.Black theme (fun _ -> None) view program

              Expect.equal (List.rev toggles) [ true ] "One press toggles the checkbox once"
          }

          test "combo keyboard selection commits the highlighted index" {
              use app = new HeadlessApplicationHost()
              let window = createWindow app
              let mutable picks = []

              use presenter =
                  new FakePresenter(
                      onEndFrame =
                          once (fun () ->
                              window.PublishInput(
                                  pointerEvent { X = 5f; Y = 5f } (Some Primary) (Set.singleton Primary)
                              )

                              window.PublishInput(pointerEvent { X = 5f; Y = 5f } (Some Primary) Set.empty)
                              window.PublishInput(keyEvent ArrowDown noModifiers)
                              window.PublishInput(keyEvent Enter noModifiers))
                  )

              let view (index: int) (dispatch: int -> unit) =
                  vstack
                      []
                      [ ComboBox.create
                            (ComboBox.indexed [ "One"; "Two"; "Three" ])
                            (Some index)
                            ""
                            [ key "combo"; width 200f; height 32f ]
                            (fun next ->
                                picks <- next :: picks
                                dispatch next) ]

              let program =
                  Program.mkProgram (fun () -> 0, Cmd.none) (fun (value: int) _ -> value, Cmd.none) view

              Render.run window presenter Color.Black theme (fun _ -> None) view program

              Expect.equal (List.head picks) 1 "Down then Enter selects the second item"
          }

          test "a list at the bottom of the window opens upwards and survives a page built again" {
              use app = new HeadlessApplicationHost()
              let window = createWindow app
              let mutable picks = []
              let mutable pressedBehind = 0

              let press point =
                  window.PublishInput(pointerEvent point (Some Primary) (Set.singleton Primary))
                  window.PublishInput(pointerEvent point (Some Primary) Set.empty)

              let mutable frame = 0
              let mutable rebuild = ignore

              use presenter =
                  new FakePresenter(
                      onEndFrame =
                          fun () ->
                              frame <- frame + 1

                              match frame with
                              | 1 ->
                                  press { X = 20f; Y = 580f }
                                  rebuild ()
                              | 2 ->
                                  // The list has three rows of 28 and ends where the box starts, at 568.
                                  press { X = 20f; Y = 568f - 28f * 1.5f }
                              | _ -> ()
                  )

              let view (built: int, index: int) (dispatch: int option -> unit) =
                  rebuild <- fun () -> dispatch None

                  vstack
                      []
                      [ vstack
                            [ widthFill
                              height 568f
                              onClick (fun () -> pressedBehind <- pressedBehind + 1) ]
                            [ text $"page {built}" [] ]
                        ComboBox.create
                            (ComboBox.indexed [ "One"; "Two"; "Three" ])
                            (Some index)
                            ""
                            [ width 200f; height 32f ]
                            (fun next ->
                                picks <- next :: picks
                                dispatch (Some next)) ]

              let program =
                  Program.mkProgram
                      (fun () -> (0, 0), Cmd.none)
                      (fun message (built, index) -> (built + 1, defaultArg message index), Cmd.none)
                      view

              Render.run window presenter Color.Black theme (fun _ -> None) view program

              Expect.equal picks [ 1 ] "The item over the box is chosen"
              Expect.equal pressedBehind 0 "The page under the list does not get the press"
          }

          test "a press outside an open list closes it, and Escape does too" {
              use app = new HeadlessApplicationHost()
              let window = createWindow app
              let mutable picks = 0
              let mutable leaked = 0

              let press point =
                  window.PublishInput(pointerEvent point (Some Primary) (Set.singleton Primary))
                  window.PublishInput(pointerEvent point (Some Primary) Set.empty)

              use presenter =
                  new FakePresenter(
                      onEndFrame =
                          once (fun () ->
                              press { X = 20f; Y = 10f }
                              press { X = 500f; Y = 300f }
                              press { X = 20f; Y = 74f }
                              press { X = 20f; Y = 10f }
                              window.PublishInput(keyEvent Escape noModifiers)
                              press { X = 20f; Y = 74f })
                  )

              let view () _ =
                  vstack
                      []
                      [ ComboBox.create
                            (ComboBox.indexed [ "One"; "Two"; "Three" ])
                            (Some 0)
                            ""
                            [ width 200f; height 32f ]
                            (fun _ -> picks <- picks + 1) ]

              let program =
                  Program.mkProgram (fun () -> (), Cmd.none) (fun () () -> (), Cmd.none) view

              let map event =
                  match event with
                  | Key _ -> leaked <- leaked + 1
                  | _ -> ()

                  None

              Render.run window presenter Color.Black theme map view program
              Expect.equal picks 0 "Nothing is chosen from a closed list"
              Expect.equal leaked 0 "The Escape that closes a list does nothing else"
          }

          test "a list inside a scrolled page opens where its box is seen" {
              use app = new HeadlessApplicationHost()
              let window = createWindow app
              let mutable picks = []

              let press point =
                  window.PublishInput(pointerEvent point (Some Primary) (Set.singleton Primary))
                  window.PublishInput(pointerEvent point (Some Primary) Set.empty)

              use presenter =
                  new FakePresenter(
                      onEndFrame =
                          once (fun () ->
                              // Five notches in one event, as a wheel that turns fast reports them.
                              window.PublishInput(wheelEvent { X = 20f; Y = 20f } 0f -5f)
                              press { X = 20f; Y = 130f }

                              press
                                  { X = 20f
                                    Y = 400f - 280f + 32f + 28f * 2.5f })
                  )

              let view () _ =
                  ScrollContainer.create
                      [ width 400f; height 500f ]
                      [ vstack
                            []
                            [ vstack [ height 400f ] []
                              ComboBox.create
                                  (ComboBox.indexed [ "One"; "Two"; "Three" ])
                                  (Some 0)
                                  ""
                                  [ width 200f; height 32f ]
                                  (fun next -> picks <- next :: picks)
                              vstack [ height 900f ] [] ] ]

              let program =
                  Program.mkProgram (fun () -> (), Cmd.none) (fun () () -> (), Cmd.none) view

              Render.run window presenter Color.Black theme (fun _ -> None) view program
              Expect.equal picks [ 2 ] "The third item"
          }

          test "tab header click changes the active tab through the runtime" {
              use app = new HeadlessApplicationHost()
              let window = createWindow app
              let mutable tabs = []

              use presenter =
                  new FakePresenter(
                      onEndFrame =
                          once (fun () ->
                              window.PublishInput(
                                  pointerEvent { X = 240f; Y = 18f } (Some Primary) (Set.singleton Primary)
                              )

                              window.PublishInput(pointerEvent { X = 240f; Y = 18f } (Some Primary) Set.empty))
                  )

              let view (active: int) (dispatch: int -> unit) =
                  vstack
                      []
                      [ TabControl.create
                            [ "One", text "one" []; "Two", text "two" [] ]
                            active
                            [ key "tabs"; width 320f; height 120f ]
                            (fun next ->
                                tabs <- next :: tabs
                                dispatch next) ]

              let program =
                  Program.mkProgram (fun () -> 0, Cmd.none) (fun (value: int) _ -> value, Cmd.none) view

              Render.run window presenter Color.Black theme (fun _ -> None) view program

              Expect.equal (List.rev tabs) [ 1 ] "The second header selects the second tab once"
          }

          test "tree toggle expands a collapsed node through the runtime" {
              use app = new HeadlessApplicationHost()
              let window = createWindow app
              let mutable toggles = []

              use presenter =
                  new FakePresenter(
                      onEndFrame =
                          once (fun () ->
                              window.PublishInput(
                                  pointerEvent { X = 12f; Y = 19f } (Some Primary) (Set.singleton Primary)
                              )

                              window.PublishInput(pointerEvent { X = 12f; Y = 19f } (Some Primary) Set.empty))
                  )

              let nodes =
                  [ { Label = "Root"
                      Children = [ { Label = "Child"; Children = [] } ] } ]

              let view (expanded: Set<string>) (dispatch: string -> unit) =
                  vstack
                      []
                      [ TreeView.create nodes expanded [ key "tree"; width 300f; height 200f ] (fun label ->
                            toggles <- label :: toggles
                            dispatch label) ]

              let program =
                  Program.mkProgram
                      (fun () -> Set.empty, Cmd.none)
                      (fun (label: string) (expanded: Set<string>) ->
                          if expanded.Contains label then
                              expanded.Remove label, Cmd.none
                          else
                              expanded.Add label, Cmd.none)
                      view

              Render.run window presenter Color.Black theme (fun _ -> None) view program

              Expect.equal (List.rev toggles) [ "Root" ] "The toggle area expands the root once"
          }

          test "tree row click selects a visible node through the runtime" {
              use app = new HeadlessApplicationHost()
              let window = createWindow app
              let mutable selections = []

              use presenter =
                  new FakePresenter(
                      onEndFrame =
                          once (fun () ->
                              window.PublishInput(
                                  pointerEvent { X = 60f; Y = 41f } (Some Primary) (Set.singleton Primary)
                              )

                              window.PublishInput(pointerEvent { X = 60f; Y = 41f } (Some Primary) Set.empty))
                  )

              let nodes =
                  [ { Label = "Root"
                      Children = [ { Label = "Child"; Children = [] } ] } ]

              let view (selected: string option) (dispatch: string -> unit) =
                  vstack
                      []
                      [ TreeView.create
                            nodes
                            (Set.singleton "Root")
                            [ key "tree-selection"
                              width 300f
                              height 200f
                              TreeView.onSelect (fun label ->
                                  selections <- label :: selections
                                  dispatch label) ]
                            ignore ]

              let program =
                  Program.mkProgram
                      (fun () -> None, Cmd.none)
                      (fun (label: string) (_: string option) -> Some label, Cmd.none)
                      view

              Render.run window presenter Color.Black theme (fun _ -> None) view program

              Expect.equal (List.rev selections) [ "Child" ] "Clicking the child row selects it"
          }

          test "list row click selects an item through the runtime" {
              use app = new HeadlessApplicationHost()
              let window = createWindow app
              let mutable selected = []

              use presenter =
                  new FakePresenter(
                      onEndFrame =
                          once (fun () ->
                              window.PublishInput(
                                  pointerEvent { X = 50f; Y = 48f } (Some Primary) (Set.singleton Primary)
                              )

                              window.PublishInput(pointerEvent { X = 50f; Y = 48f } (Some Primary) Set.empty))
                  )

              let view (index: int) (dispatch: int -> unit) =
                  vstack
                      []
                      [ ListView.create
                            [ "Alpha"; "Beta"; "Gamma" ]
                            index
                            [ key "list"; width 200f; height 200f ]
                            (fun next ->
                                selected <- next :: selected
                                dispatch next) ]

              let program =
                  Program.mkProgram (fun () -> -1, Cmd.none) (fun (value: int) _ -> value, Cmd.none) view

              Render.run window presenter Color.Black theme (fun _ -> None) view program

              Expect.equal (List.rev selected) [ 1 ] "The second row reports its index"
          }

          test "data grid cell click selects its row through the runtime" {
              use app = new HeadlessApplicationHost()
              let window = createWindow app
              let mutable rows = []

              use presenter =
                  new FakePresenter(
                      onEndFrame =
                          once (fun () ->
                              window.PublishInput(
                                  pointerEvent { X = 60f; Y = 46f } (Some Primary) (Set.singleton Primary)
                              )

                              window.PublishInput(pointerEvent { X = 60f; Y = 46f } (Some Primary) Set.empty))
                  )

              let columns =
                  [ { Header = "Name"
                      Width = 120f
                      accessor = fun row -> string row } ]

              let view (_: int) (_: int -> unit) =
                  vstack
                      []
                      [ DataGrid.create
                            columns
                            [ box "Alpha"; box "Beta" ]
                            [ key "grid"
                              width 300f
                              height 200f
                              DataGrid.onRowSelected (fun index -> rows <- index :: rows) ] ]

              let program =
                  Program.mkProgram (fun () -> -1, Cmd.none) (fun (_: int) model -> model, Cmd.none) view

              Render.run window presenter Color.Black theme (fun _ -> None) view program

              Expect.equal (List.rev rows) [ 0 ] "The first data row reports index zero"
          }

          test "splitter drag reports the new ratio through the runtime" {
              use app = new HeadlessApplicationHost()
              let window = createWindow app
              let mutable ratios = []

              use presenter =
                  new FakePresenter(
                      onEndFrame =
                          once (fun () ->
                              window.PublishInput(
                                  pointerEvent { X = 200f; Y = 50f } (Some Primary) (Set.singleton Primary)
                              )

                              window.PublishInput(pointerEvent { X = 300f; Y = 50f } None (Set.singleton Primary))
                              window.PublishInput(pointerEvent { X = 300f; Y = 50f } (Some Primary) Set.empty))
                  )

              let view (ratio: float32) (dispatch: float32 -> unit) =
                  vstack
                      []
                      [ Splitter.create
                            Horizontal
                            ratio
                            [ key "split"
                              width 400f
                              height 100f
                              onValueChanged (fun value ->
                                  ratios <- value :: ratios
                                  dispatch value) ]
                            (text "left" [])
                            (text "right" []) ]

              let program =
                  Program.mkProgram (fun () -> 0.5f, Cmd.none) (fun (value: float32) _ -> value, Cmd.none) view

              Render.run window presenter Color.Black theme (fun _ -> None) view program

              let last = List.head ratios
              Expect.isTrue (abs (last - 0.75f) <= 0.05f) "A hundred pixels over four hundred is about a quarter"
          }

          test "button click dispatches through the runtime" {
              use app = new HeadlessApplicationHost()
              let window = createWindow app
              let mutable clicks = 0

              use presenter =
                  new FakePresenter(
                      onEndFrame =
                          once (fun () ->
                              window.PublishInput(
                                  pointerEvent { X = 5f; Y = 5f } (Some Primary) (Set.singleton Primary)
                              )

                              window.PublishInput(pointerEvent { X = 5f; Y = 5f } (Some Primary) Set.empty))
                  )

              let view (count: int) (dispatch: unit -> unit) =
                  vstack
                      []
                      [ button
                            "Go"
                            [ key "go"
                              width 100f
                              height 32f
                              onClick (fun () ->
                                  clicks <- clicks + 1
                                  dispatch ()) ] ]

              let program =
                  Program.mkProgram (fun () -> 0, Cmd.none) (fun () (count: int) -> count + 1, Cmd.none) view

              Render.run window presenter Color.Black theme (fun _ -> None) view program

              Expect.equal clicks 1 "One press dispatches one click"
          }

          test "radio button click reports the selected state" {
              use app = new HeadlessApplicationHost()
              let window = createWindow app
              let mutable selections = []

              use presenter =
                  new FakePresenter(
                      onEndFrame =
                          once (fun () ->
                              window.PublishInput(
                                  pointerEvent { X = 5f; Y = 5f } (Some Primary) (Set.singleton Primary)
                              )

                              window.PublishInput(pointerEvent { X = 5f; Y = 5f } (Some Primary) Set.empty))
                  )

              let view (selected: bool) (dispatch: bool -> unit) =
                  vstack
                      []
                      [ RadioButton.create selected "Option" [ key "radio"; width 160f; height 32f ] (fun next ->
                            selections <- next :: selections
                            dispatch next) ]

              let program =
                  Program.mkProgram (fun () -> false, Cmd.none) (fun (value: bool) _ -> value, Cmd.none) view

              Render.run window presenter Color.Black theme (fun _ -> None) view program

              Expect.equal (List.rev selections) [ true ] "Clicking an unselected radio reports true"
          }

          test "code editor typing updates the buffer through the runtime" {
              use app = new HeadlessApplicationHost()
              let window = createWindow app
              let mutable texts = []

              use presenter =
                  new FakePresenter(
                      onEndFrame =
                          once (fun () ->
                              window.PublishInput(
                                  pointerEvent { X = 100f; Y = 40f } (Some Primary) (Set.singleton Primary)
                              )

                              window.PublishInput(pointerEvent { X = 100f; Y = 40f } (Some Primary) Set.empty)
                              window.PublishInput(TextCommitted "a"))
                  )

              let view (state: CodeEditorState) (dispatch: CodeEditorState -> unit) =
                  vstack
                      []
                      [ CodeEditor.create
                            state
                            (fun next ->
                                texts <- CodeEditorState.text next :: texts
                                dispatch next)
                            [ key "code"; width 400f; height 200f ] ]

              let program =
                  Program.mkProgram
                      (fun () -> CodeEditorState.ofText "", Cmd.none)
                      (fun (next: CodeEditorState) _ -> next, Cmd.none)
                      view

              Render.run window presenter Color.Black theme (fun _ -> None) view program

              Expect.equal (List.head texts) "a" "Typing inserts into the editor buffer"
          }

          test "document tabs close button reports the closed tab through the runtime" {
              use app = new HeadlessApplicationHost()
              let window = createWindow app
              let mutable closed = []

              use presenter =
                  new FakePresenter(
                      onEndFrame =
                          once (fun () ->
                              window.PublishInput(
                                  pointerEvent { X = 128f; Y = 18f } (Some Primary) (Set.singleton Primary)
                              )

                              window.PublishInput(pointerEvent { X = 128f; Y = 18f } (Some Primary) Set.empty))
                  )

              let tabs =
                  [ { Id = "a"
                      Title = "A"
                      IsDirty = false
                      IsCloseable = true }
                    { Id = "b"
                      Title = "B"
                      IsDirty = false
                      IsCloseable = true } ]

              let view (_: int) (dispatch: string -> unit) =
                  vstack
                      []
                      [ DocumentTabs.create
                            tabs
                            "a"
                            [ key "docs"; width 300f; height 36f ]
                            ignore
                            (fun id ->
                                closed <- id :: closed
                                dispatch id)
                            ignore ]

              let program =
                  Program.mkProgram (fun () -> 0, Cmd.none) (fun (_: string) model -> model + 1, Cmd.none) view

              Render.run window presenter Color.Black theme (fun _ -> None) view program

              Expect.equal (List.rev closed) [ "a" ] "The first close button reports its tab id"
          }

          test "raw key routing sends reserved-looking keys to the focused element" {
              use app = new HeadlessApplicationHost()
              let window = createWindow app
              let mutable keys = []
              let mutable committed = []
              let mutable clicked = 0
              let mutable copied = 0

              use presenter =
                  new FakePresenter(
                      onEndFrame =
                          once (fun () ->
                              window.PublishInput(keyEvent Tab noModifiers)
                              window.PublishInput(keyEvent KeyC { noModifiers with Ctrl = true })
                              window.PublishInput(keyEvent Enter noModifiers)
                              window.PublishInput(TextCommitted "x"))
                  )

              let view () _ =
                  vstack
                      [ requestFocus "raw" 1L ]
                      [ text
                            "raw"
                            [ key "raw"
                              width 200f
                              height 40f
                              keyRouting Raw
                              onFocus ignore
                              onBlur ignore
                              onKeyDown (fun key _ -> keys <- key :: keys)
                              onTextCommitted (fun value -> committed <- value :: committed)
                              onCopy (fun () ->
                                  copied <- copied + 1
                                  "wrong")
                              onClick (fun () -> clicked <- clicked + 1) ]
                        button "next" [ width 120f; height 32f; onClick (fun () -> clicked <- clicked + 1) ] ]

              let program =
                  Program.mkProgram (fun () -> (), Cmd.none) (fun () () -> (), Cmd.none) view

              Render.run window presenter Color.Black theme (fun _ -> None) view program

              Expect.equal (List.rev keys) [ Tab; KeyC; Enter ] "Tab, Ctrl+C and Enter reach OnKeyDown"
              Expect.equal committed [ "x" ] "Committed text reaches OnTextCommitted"
              Expect.equal clicked 0 "Raw routing does not activate OnClick or move focus"
              Expect.equal copied 0 "Raw routing does not use the global copy shortcut"
          }
          test "The input method hears where the focused element painted its caret" {
              use app = new HeadlessApplicationHost()
              let window = createWindow app
              use presenter = new FakePresenter()

              let area: Rect =
                  { X = 40f
                    Y = 30f
                    Width = 1f
                    Height = 18f }

              let view () _ =
                  vstack
                      [ requestFocus "page" 1L ]
                      [ text
                            "page"
                            [ key "page"
                              onFocus ignore
                              onTextCommitted ignore
                              caretPlace (fun () -> Some area) ] ]

              let program =
                  Program.mkProgram (fun () -> (), Cmd.none) (fun () () -> (), Cmd.none) view

              Render.run window presenter Color.Black theme (fun _ -> None) view program
              Expect.equal window.TextInputService.CaretPlace (Some area) "Its place"
          } ]
