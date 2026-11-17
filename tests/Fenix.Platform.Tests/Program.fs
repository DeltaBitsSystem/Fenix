module Fenix.Platform.Tests.Program

open Expecto

[<EntryPoint>]
let main argv =
    runTestsWithCLIArgs
        []
        argv
        (testList
            "Fenix.Platform"
            [ SdlInputTests.tests
              ServiceTests.tests
              PtyProtocolTests.tests
              PtyIntegrationTests.tests ])
