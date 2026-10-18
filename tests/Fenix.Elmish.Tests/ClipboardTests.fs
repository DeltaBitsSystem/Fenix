module Fenix.Elmish.Tests.ClipboardTests

open Expecto
open Fenix.Core
open Fenix.Platform
open Fenix.Dsl
open Fenix.Dsl.Props
open Fenix.Elmish

let noMods =
    { Ctrl = false
      Shift = false
      Alt = false
      Meta = false }

let private editorView (copyHandler: (unit -> string) option) (pasteHandler: (string -> unit) option) =
    let mutable props = [ key "editor"; onFocus ignore ]
    copyHandler |> Option.iter (fun f -> props <- props @ [ onCopy f ])
    pasteHandler |> Option.iter (fun f -> props <- props @ [ onPaste f ])
    fun _ _ -> text "editor" props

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

          test "Copy event writes focused element's OnCopy result to clipboard" {
              let host = RunWithWindowTests.FakeWindowHost()

              let program =
                  Program.mkProgram
                      (fun () -> (), Cmd.none)
                      (fun _ m -> m, Cmd.none)
                      (editorView (Some(fun () -> "clipboard-text")) None)

              Render.run
                  (host :> IWindowHost)
                  Color.Black
                  ExtendedTheme.Default
                  (fun _ -> None)
                  (editorView (Some(fun () -> "clipboard-text")) None)
                  program

              host.TriggerRender()
              host.EventSubject.OnNext(KeyDown(Tab, noMods))
              host.EventSubject.OnNext(Copy)

              Expect.equal
                  ((host :> IWindowHost).Clipboard.GetText())
                  (Some "clipboard-text")
                  "Copy should write OnCopy result to clipboard"
          }

          test "Paste event delivers clipboard text to focused element's OnPaste" {
              let host = RunWithWindowTests.FakeWindowHost()
              let mutable pasted = ""

              let program =
                  Program.mkProgram
                      (fun () -> (), Cmd.none)
                      (fun _ m -> m, Cmd.none)
                      (editorView None (Some(fun t -> pasted <- t)))

              Render.run
                  (host :> IWindowHost)
                  Color.Black
                  ExtendedTheme.Default
                  (fun _ -> None)
                  (editorView None (Some(fun t -> pasted <- t)))
                  program

              host.TriggerRender()
              host.EventSubject.OnNext(KeyDown(Tab, noMods))
              host.EventSubject.OnNext(Paste "incoming")
              Expect.equal pasted "incoming" "Paste should deliver text to OnPaste"
          } ]
