module Fenix.Platform.Web.Tests.Program

open Expecto

[<EntryPoint>]
let main argv =
    runTestsWithCLIArgs
        []
        argv
        (testList "Fenix.Platform.Web.Tests" [ InputTests.tests; CanvasTests.tests; FileTests.tests ])
