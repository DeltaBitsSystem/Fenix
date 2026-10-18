module Fenix.Elmish.Tests.ProgramTests

open Expecto
open Fenix.Elmish

let tests =
    testList
        "Program"
        [ test "mkProgram creates correct record" {
              let init () = 0, Cmd.none
              let update msg model = model + msg, Cmd.none
              let view model _dispatch = model
              let p = Program.mkProgram init update view
              Expect.equal (p.Init() |> fst) 0 "Init should return 0"
              let model, _ = p.Update 5 3
              Expect.equal model 8 "Update should add"
          }
          test "step applies update correctly" {
              let init () = 0, Cmd.none
              let update msg model = model + msg, Cmd.none
              let view model _dispatch = model
              let p = Program.mkProgram init update view
              let model, _ = Program.step p 10 5
              Expect.equal model 15 "Step should apply update"
          } ]
