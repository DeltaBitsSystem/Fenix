module Fenix.Terminal.Tests.Program

open Expecto

[<EntryPoint>]
let main argv =
    runTestsWithCLIArgs
        []
        argv
        (Tests.testList
            "Fenix.Terminal"
            [ WidthTests.tests
              ScreenTests.tests
              ParserTests.tests
              KeysTests.tests
              PropertyTests.tests ])
