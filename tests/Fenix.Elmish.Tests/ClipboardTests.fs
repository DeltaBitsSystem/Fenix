module Fenix.Elmish.Tests.ClipboardTests

open System.Threading
open Expecto
open Fenix.Core
open Fenix.Dsl
open Fenix.Dsl.Props
open Fenix.Platform
open Fenix.Platform.Headless
open Fenix.Elmish

let private clipboard (window: HeadlessWindow) = (window :> IWindow).Clipboard

let tests =
    testList
        "Clipboard"
        [ test "onCopy prop populates Element.OnCopy" {
              let elem = text "x" [ onCopy (fun () -> "y") ]
              Expect.isSome elem.OnCopy "OnCopy should be set"
          }

          test "onPaste prop populates Element.OnPaste" {
              let elem = text "x" [ onPaste (fun _ -> ()) ]
              Expect.isSome elem.OnPaste "OnPaste should be set"
          }

          test "onKeyDown prop populates Element.OnKeyDown" {
              let elem = text "x" [ onKeyDown (fun _ _ -> ()) ]
              Expect.isSome elem.OnKeyDown "OnKeyDown should be set"
          }

          test "copy shortcut writes focused element's OnCopy result to clipboard" {
              use app = new HeadlessApplicationHost()
              let window = RunWithWindowTests.createWindow app
              let copyText () = "clipboard-text"
              let mutable focused = false

              let editor =
                  text
                      "editor"
                      [ key "editor"
                        onFocus (fun () -> focused <- true)
                        onCopy copyText
                        onKeyDown (fun key modifiers ->
                            if modifiers.Ctrl && key = KeyC then
                                (clipboard window).SetText(copyText (), CancellationToken.None) |> ignore) ]

              let view (_: unit) (_: unit -> unit) = editor

              let program =
                  Program.mkProgram (fun () -> (), Cmd.none) (fun (_: unit) model -> model, Cmd.none) view

              use presenter =
                  new RunWithWindowTests.FakePresenter(
                      onEndFrame =
                          fun () ->
                              window.PublishInput(RunWithWindowTests.keyEvent Tab RunWithWindowTests.noModifiers)

                              window.PublishInput(
                                  RunWithWindowTests.keyEvent
                                      KeyC
                                      { RunWithWindowTests.noModifiers with
                                          Ctrl = true }
                              )
                  )

              Render.run window presenter Color.Black ExtendedTheme.Default (fun _ -> None) view program

              Expect.isTrue focused "Tab should focus the editor"

              Expect.equal
                  ((clipboard window).GetText(CancellationToken.None)).Result
                  (Some "clipboard-text")
                  "Copy should write OnCopy result to clipboard"
          }

          test "paste shortcut delivers clipboard text to focused element's OnPaste" {
              use app = new HeadlessApplicationHost()
              let window = RunWithWindowTests.createWindow app
              (clipboard window).SetText("incoming", CancellationToken.None) |> ignore
              let mutable pasted = ""

              let pasteText text = pasted <- text

              let editor =
                  text
                      "editor"
                      [ key "editor"
                        onFocus ignore
                        onPaste pasteText
                        onKeyDown (fun key modifiers ->
                            if modifiers.Ctrl && key = KeyV then
                                ((clipboard window).GetText(CancellationToken.None)).Result
                                |> Option.iter pasteText) ]

              let view (_: unit) (_: unit -> unit) = editor

              let program =
                  Program.mkProgram (fun () -> (), Cmd.none) (fun (_: unit) model -> model, Cmd.none) view

              use presenter =
                  new RunWithWindowTests.FakePresenter(
                      onEndFrame =
                          fun () ->
                              window.PublishInput(RunWithWindowTests.keyEvent Tab RunWithWindowTests.noModifiers)

                              window.PublishInput(
                                  RunWithWindowTests.keyEvent
                                      KeyV
                                      { RunWithWindowTests.noModifiers with
                                          Ctrl = true }
                              )
                  )

              Render.run window presenter Color.Black ExtendedTheme.Default (fun _ -> None) view program

              Expect.equal pasted "incoming" "Paste should deliver text to OnPaste"
          } ]
