module Fenix.Platform.Tests.TrayTests

open System
open Expecto
open Fenix.Core
open Fenix.Platform
open Fenix.Platform.Sdl
open Fenix.Desktop

let private tray activated : Tray<string> =
    { Tooltip = "Fenix"
      Items = [ TrayAction("Open", "open"); TrayDivider; TrayAction("Quit", "quit") ]
      Activated = activated }

let private icon: ImageData =
    { Width = 16
      Height = 16
      Pixels = Array.create (16 * 16 * 4) 255uy }

let tests =
    testList
        "Fenix.Platform.Tray"
        [ test "the menu keeps the order of its lines" {
              Expect.equal
                  (Tray.content (tray None))
                  { Tooltip = "Fenix"
                    Entries = [ TrayCommand "Open"; TraySeparator; TrayCommand "Quit" ] }
                  "separators keep their place"
          }

          test "a chosen command sends its own message" {
              let message = Tray.message (tray None)
              Expect.equal (message (TrayCommandChosen 0)) (Some "open") "the first"
              Expect.equal (message (TrayCommandChosen 2)) (Some "quit") "separators count"
              Expect.isNone (message (TrayCommandChosen 1)) "a separator says nothing"
              Expect.isNone (message (TrayCommandChosen 9)) "neither does a line that is gone"
          }

          test "a click on the icon sends a message only when the program wants one" {
              Expect.equal (Tray.message (tray (Some "show")) TrayActivated) (Some "show") "wanted"
              Expect.isNone (Tray.message (tray None) TrayActivated) "not wanted"
          }

          test "the system takes the icon, its changes and its removal" {
              if OperatingSystem.IsWindows() then
                  use host = new SdlApplicationHost() :> IApplicationHost

                  match (host :?> ITrayHost).CreateTray(Some icon, Tray.content (tray None)) with
                  | None -> failtest "Windows always has a notification area"
                  | Some shown ->
                      shown.Update
                          { Tooltip = "Ñandú"
                            Entries = [ TrayCommand "Salir" ] }

                      shown.Update { Tooltip = "Ñandú"; Entries = [] }
                      shown.Dispose()
                      shown.Dispose()
                      shown.Update(Tray.content (tray None))
              else
                  skiptest "only Windows always has a notification area"
          } ]
