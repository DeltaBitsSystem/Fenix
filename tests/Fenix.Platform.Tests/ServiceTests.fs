module Fenix.Platform.Tests.ServiceTests

open System
open System.Runtime.InteropServices
open System.Threading
open Expecto
open Fenix.Core
open Fenix.Platform
open Fenix.Platform.Headless
open Fenix.Platform.Sdl

let private createWindow (app: HeadlessApplicationHost) =
    (app :> IApplicationHost).CreateWindow("services", { Width = 320f; Height = 200f }) :?> HeadlessWindow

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

          test "the clipboard gives the first form it has of the ones wanted" {
              use app = new HeadlessApplicationHost()
              let clipboard = (createWindow app :> IWindow).Clipboard

              let items =
                  [ ClipboardItem.ofText ClipboardKind.Html "<b>ñandú</b>"
                    ClipboardItem.ofText ClipboardKind.Text "ñandú" ]

              clipboard.SetData(items, CancellationToken.None).AsTask().Wait()

              let get kinds =
                  clipboard.GetData(kinds, CancellationToken.None).Result

              Expect.equal (get [ ClipboardKind.Png; ClipboardKind.Html; ClipboardKind.Text ]) (Some items[0]) "HTML"
              Expect.equal (get [ ClipboardKind.Png ]) None "There is no image"
              Expect.equal (clipboard.GetText(CancellationToken.None).Result) (Some "ñandú") "And plain text"
          }

          test "text of other programs is read in the encoding they say" {
              let item data =
                  { Kind = ClipboardKind.Html
                    Data = data }

              for encoding in [ Text.Encoding.Unicode; Text.Encoding.BigEndianUnicode; Text.Encoding.UTF8 ] do
                  let data = Array.append (encoding.GetPreamble()) (encoding.GetBytes "ñandú")
                  Expect.equal (ClipboardItem.text (item data)) "ñandú" encoding.WebName
          }

          test "HTML goes in and out of the envelope of Windows" {
              let data = HtmlFormat.write "<b>ñandú</b>"
              let text = Text.Encoding.UTF8.GetString data

              let place (name: string) =
                  int (text.Substring(text.IndexOf(name + ":") + name.Length + 1, 10))

              Expect.equal
                  (Text.Encoding.UTF8.GetString(data[place "StartFragment" .. place "EndFragment" - 1]))
                  "<b>ñandú</b>"
                  "Counted in bytes"

              Expect.equal
                  (Text.Encoding.UTF8.GetString(data[place "StartHTML" .. place "StartHTML" + 5]))
                  "<html>"
                  "The page"

              Expect.equal (place "EndHTML") data.Length "To the end"
              Expect.equal (HtmlFormat.read data) "<b>ñandú</b>" "And back"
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
          }

          test "SDL dialog answers become results" {
              let read paths =
                  let texts = paths |> List.map Marshal.StringToCoTaskMemUTF8
                  let list = Marshal.AllocCoTaskMem((texts.Length + 1) * IntPtr.Size)

                  texts @ [ nativeint 0 ]
                  |> List.iteri (fun index text -> Marshal.WriteIntPtr(list, index * IntPtr.Size, text))

                  let result = SdlDialogAnswer.read list (fun () -> "unused")
                  texts |> List.iter Marshal.FreeCoTaskMem
                  Marshal.FreeCoTaskMem list
                  result

              Expect.equal (read [ "/a/año.txt"; "/b" ]) (Chosen [ "/a/año.txt"; "/b" ]) "paths"
              Expect.equal (read []) Cancelled "an empty list is a cancelled dialog"

              Expect.equal
                  (SdlDialogAnswer.read (nativeint 0) (fun () -> "why"))
                  (Unavailable "why")
                  "no list is a failure"
          }

          test "SDL dialog filters are written as name and pattern pairs" {
              let call =
                  SdlDialogCall
                      [ { Name = "Sheets"
                          Extensions = [ "xlsx"; "csv" ] }
                        { Name = "All"; Extensions = [] } ]

              let at index =
                  Marshal.PtrToStringUTF8(Marshal.ReadIntPtr(call.Filters, index * IntPtr.Size))

              Expect.equal [ at 0; at 1; at 2; at 3 ] [ "Sheets"; "xlsx;csv"; "All"; "*" ] "filters"
              call.Finish Cancelled
              Expect.equal call.Task.Result Cancelled "finished"
          } ]
