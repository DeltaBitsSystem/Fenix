module Fenix.Platform.Web.Tests.FileTests

open System.IO
open Expecto
open Fenix.Platform.Web

let tests =
    testList
        "files"
        [ test "a file is told of once it stays still, and again when it changes" {
              let folder = Directory.CreateTempSubdirectory "fenix-watch"

              try
                  let path = Path.Combine(folder.FullName, "a.txt")
                  let events = ResizeArray<string>()

                  let watch =
                      FileWatch(
                          (fun () -> Directory.EnumerateFiles folder.FullName),
                          (fun path -> events.Add("changed " + Path.GetFileName path)),
                          (fun path -> events.Add("removed " + Path.GetFileName path))
                      )

                  watch.Look()
                  File.WriteAllText(path, "1")
                  watch.Look()
                  Expect.isEmpty events "It may still be being written."
                  File.WriteAllText(path, "12")
                  watch.Look()
                  Expect.isEmpty events "It was."
                  watch.Look()
                  watch.Look()
                  Expect.sequenceEqual events [ "changed a.txt" ] "Once."
                  File.WriteAllText(path, "123")
                  watch.Look()
                  watch.Look()
                  File.Delete path
                  watch.Look()
                  Expect.sequenceEqual events [ "changed a.txt"; "changed a.txt"; "removed a.txt" ] "And so on."
              finally
                  folder.Delete true
          }

          test "a file brought back from another visit is not news" {
              let folder = Directory.CreateTempSubdirectory "fenix-watch"

              try
                  let path = Path.Combine(folder.FullName, "a.txt")
                  File.WriteAllText(path, "1")

                  let watch =
                      FileWatch((fun () -> [ path ]), (fun _ -> failtest "It changed."), ignore)

                  watch.Know path
                  watch.Look()
                  watch.Look()
              finally
                  folder.Delete true
          } ]
