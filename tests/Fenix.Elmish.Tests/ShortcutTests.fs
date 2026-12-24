module Fenix.Elmish.Tests.ShortcutTests

open Expecto
open Fenix.Core
open Fenix.Dsl
open Fenix.Dsl.Props
open Fenix.Platform
open Fenix.Platform.Headless
open Fenix.Elmish
open Fenix.Elmish.Tests.Harness

let private ctrl = { noModifiers with Ctrl = true }

/// Runs the view, sends the events after its first frame and returns what was reported, in order.
let private pressed (events: InputEvent list) (view: (string -> unit) -> Element) =
    use app = new HeadlessApplicationHost()
    let window = createWindow app
    let reported = ResizeArray<string>()

    use presenter =
        new FakePresenter(onEndFrame = once (fun () -> events |> List.iter window.PublishInput))

    let program =
        Program.mkProgram (fun () -> (), Cmd.none) (fun () () -> (), Cmd.none) (fun () _ -> view reported.Add)

    Render.run window presenter Color.Black Theme.Default (fun _ -> None) program.View program
    List.ofSeq reported

let tests =
    testList
        "Shortcuts"
        [ test "a chord clicks its element wherever the focus is, and Enter on a focused button does not run too" {
              let reports =
                  pressed [ keyEvent Tab noModifiers; keyEvent Enter ctrl ] (fun report ->
                      vstack
                          []
                          [ button "other" [ onClick (fun () -> report "other") ]
                            button "go" [ shortcut (KeyChord.ctrl Enter); onClick (fun () -> report "go") ] ])

              Expect.equal reports [ "go" ] "only the element that owns the chord"
          }
          test "a disabled element, other modifiers and a repeated key do nothing" {
              let held =
                  match keyEvent KeyS ctrl with
                  | Key event -> Key { event with IsRepeat = true }
                  | other -> other

              let reports =
                  pressed
                      [ keyEvent KeyD ctrl
                        keyEvent KeyS noModifiers
                        keyEvent KeyS { ctrl with Shift = true }
                        held ]
                      (fun report ->
                          vstack
                              []
                              [ button
                                    "off"
                                    [ shortcut (KeyChord.ctrl KeyD)
                                      enabled false
                                      onClick (fun () -> report "off") ]
                                button "save" [ shortcut (KeyChord.ctrl KeyS); onClick (fun () -> report "save") ] ])

              Expect.isEmpty reports "none of them is the chord of an enabled element"
          }
          test "a chord focuses a text field, which then keeps the plain keys but not the ones with Ctrl" {
              let reports =
                  pressed
                      [ keyEvent KeyG noModifiers
                        keyEvent KeyF ctrl
                        TextCommitted "x"
                        keyEvent KeyG noModifiers
                        keyEvent KeyS ctrl ]
                      (fun report ->
                          vstack
                              []
                              [ textInput
                                    ""
                                    [ key "search"
                                      shortcut (KeyChord.ctrl KeyF)
                                      onFocus ignore
                                      onTextCommitted (fun text -> report ("typed " + text)) ]
                                button "g" [ shortcut (KeyChord.plain KeyG); onClick (fun () -> report "g") ]
                                button "save" [ shortcut (KeyChord.ctrl KeyS); onClick (fun () -> report "save") ] ])

              Expect.equal reports [ "g"; "typed x"; "save" ] "G works before the field has the focus and not after"
          }
          test "nothing behind a modal answers" {
              let reports =
                  pressed [ keyEvent KeyS ctrl; keyEvent KeyY ctrl ] (fun report ->
                      overlay
                          []
                          [ button "save" [ shortcut (KeyChord.ctrl KeyS); onClick (fun () -> report "save") ]
                            { vstack
                                  []
                                  [ button "yes" [ shortcut (KeyChord.ctrl KeyY); onClick (fun () -> report "yes") ] ] with
                                Extra = Map.ofList [ Fenix.Controls.Dialog.ModalKey, box true ] } ])

              Expect.equal reports [ "yes" ] "only the modal's own action"
          }
          test "the tooltip names the chord" {
              let element =
                  button "Save" [ tooltip "Save the career"; shortcut (KeyChord.ctrl KeyS) ]

              Expect.equal (Tooltip.textOf [ element ]) (Some "Save the career (Ctrl+S)") "text and chord"

              Expect.equal
                  (Tooltip.textOf [ button "1" [ shortcut (KeyChord.alt Digit1) ] ])
                  (Some "Alt+1")
                  "the chord alone"
          } ]
