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
              DeviceInputTests.tests
              ServiceTests.tests
              ScaledWindowTests.tests
              AudioTests.tests
              TrayTests.tests ])
