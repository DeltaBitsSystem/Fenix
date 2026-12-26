module Fenix.Elmish.Tests.FileDialogTests

open System.Collections.Concurrent
open Expecto
open Fenix.Core
open Fenix.Platform
open Fenix.Platform.Headless
open Fenix.Elmish

let private answerOf (command: Cmd<FileDialogResult>) =
    use results = new BlockingCollection<FileDialogResult>()

    for effect in command do
        effect results.Add

    let mutable result = Cancelled
    Expect.isTrue (results.TryTake(&result, 5000)) "the command answered"
    result

let tests =
    testSequenced
    <| testList
        "File dialogs"
        [ test "commands ask the attached dialogs and dispatch the answer" {
              use window =
                  new HeadlessWindow("files", "files", ({ Width = 10f; Height = 10f }: Size))

              FileDialog.attach (window :> IWindow).FileDialogs

              try
                  let filters =
                      [ { Name = "Text"
                          Extensions = [ "txt" ] } ]

                  window.FileDialogs.Answer(Chosen [ "/tmp/a.txt" ])

                  Expect.equal
                      (answerOf (FileDialog.saveFile filters (Some "/tmp/b.txt") id))
                      (Chosen [ "/tmp/a.txt" ])
                      "chosen"

                  Expect.equal (answerOf (FileDialog.openFile filters None id)) Cancelled "no answer cancels"

                  Expect.equal
                      (window.FileDialogs.Requests
                       |> List.map (fun request -> request.Kind, request.Location))
                      [ SaveFile, Some "/tmp/b.txt"; OpenFile, None ]
                      "requests"
              finally
                  FileDialog.detach ()
          }

          test "without dialogs the answer says so" {
              FileDialog.detach ()

              Expect.equal
                  (answerOf (FileDialog.openFolder None id))
                  (Unavailable "No file dialogs attached.")
                  "unavailable"
          } ]
