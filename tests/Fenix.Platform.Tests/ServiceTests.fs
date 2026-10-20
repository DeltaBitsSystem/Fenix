module Fenix.Platform.Tests.ServiceTests

open System.Threading
open Expecto
open Fenix.Core
open Fenix.Platform
open Fenix.Platform.Headless
open Fenix.Platform.Sdl

let private createWindow (app: HeadlessApplicationHost) =
    (app :> IApplicationHost)
        .CreateWindow("services", { Width = 320f; Height = 200f })
    :?> HeadlessWindow

let tests =
    testList
        "Services"
        [ test "headless clipboard round-trips text" {
              use app = new HeadlessApplicationHost()
              let window = createWindow app
              let clipboard = (window :> IWindow).Clipboard

              Expect.equal (clipboard.GetText(CancellationToken.None).Result) None "Clipboard starts empty"

              clipboard.SetText("copied", CancellationToken.None).AsTask().Wait()

              Expect.equal (clipboard.GetText(CancellationToken.None).Result) (Some "copied") "Written text is readable"
          }

          test "headless cursor service records every cursor" {
              use app = new HeadlessApplicationHost()
              let window = createWindow app
              let cursor = (window :> IWindow).Cursor

              for value in
                  [ Cursor.Text
                    Cursor.Hand
                    Cursor.ResizeHorizontal
                    Cursor.ResizeVertical
                    Cursor.Hidden ] do
                  cursor.SetCursor value
                  Expect.equal window.CursorService.Cursor value "Cursor should be recorded"

              cursor.SetCursor Cursor.Default
              Expect.equal window.CursorService.Cursor Cursor.Default "Cursor should return to default"
          }

          test "headless text input service tracks start, composition and stop" {
              use app = new HeadlessApplicationHost()
              let window = createWindow app
              let textInput = (window :> IWindow).TextInput

              textInput.Start "text"
              Expect.isTrue window.TextInputService.IsStarted "Text input should start"
              Expect.equal window.TextInputService.StartHint (Some "text") "Start hint should be recorded"

              textInput.Update
                  { Text = "に"
                    SelectionStart = 0
                    SelectionLength = 1
                    ReplacementStart = 0
                    ReplacementLength = 1 }

              Expect.hasLength window.TextInputService.Updates 1 "Composition update should be recorded"

              textInput.Stop()
              Expect.isFalse window.TextInputService.IsStarted "Text input should stop"
          }

          test "SDL cursor mapping covers every cursor case" {
              Expect.equal (SdlInput.mapCursor Cursor.Default) (Some 0) "Default"
              Expect.equal (SdlInput.mapCursor Cursor.Text) (Some 1) "Text"
              Expect.equal (SdlInput.mapCursor Cursor.Hand) (Some 11) "Hand"
              Expect.equal (SdlInput.mapCursor Cursor.ResizeHorizontal) (Some 7) "Horizontal resize"
              Expect.equal (SdlInput.mapCursor Cursor.ResizeVertical) (Some 8) "Vertical resize"
              Expect.equal (SdlInput.mapCursor Cursor.Hidden) None "Hidden needs explicit hide"
          } ]
