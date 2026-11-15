module FailingTest.Program

open Expecto

[<EntryPoint>]
let main args =
    runTestsWithCLIArgs [] args (testCase "arithmetic" (fun () -> Expect.equal (2 + 2) 5 "two plus two"))
