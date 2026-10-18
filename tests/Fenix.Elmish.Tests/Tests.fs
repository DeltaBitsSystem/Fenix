module Fenix.Elmish.Tests.Tests

open Expecto

[<EntryPoint>]
let main argv =
    runTestsWithCLIArgs
        []
        argv
        (Tests.testList
            "Fenix.Elmish"
            [ CmdTests.tests
              KeyboardNavigationTests.tests
              ProgramTests.tests
              RunWithWindowTests.tests
              ClipboardTests.tests ])
