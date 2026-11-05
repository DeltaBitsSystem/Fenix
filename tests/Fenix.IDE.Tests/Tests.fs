module Fenix.IDE.Tests.Tests

open Expecto

[<EntryPoint>]
let main args =
    runTestsWithCLIArgs
        []
        args
        (testList
            "Fenix IDE"
            [ ProgramTests.tests
              CommandTests.tests
              ProjectSystemTests.tests
              ProcessRunnerTests.tests ])
