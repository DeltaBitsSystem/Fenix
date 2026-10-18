module Fenix.Elmish.Tests.CmdTests

open Expecto
open Fenix.Elmish

let tests =
    testList
        "Cmd"
        [ test "Cmd.none is empty" { Expect.isEmpty (Cmd.none: Cmd<int>) "Cmd.none should be empty list" }
          test "Cmd.ofMsg dispatches the message" {
              let mutable received = None
              let dispatch msg = received <- Some msg
              let cmd = Cmd.ofMsg 42
              List.iter (fun f -> f dispatch) cmd
              Expect.equal received (Some 42) "Should dispatch the message"
          }
          test "Cmd.batch concatenates in order" {
              let mutable received = []
              let dispatch msg = received <- received @ [ msg ]
              let cmd = Cmd.batch [ Cmd.ofMsg 1; Cmd.ofMsg 2; Cmd.ofMsg 3 ]
              List.iter (fun f -> f dispatch) cmd
              Expect.equal received [ 1; 2; 3 ] "Should preserve order"
          } ]
