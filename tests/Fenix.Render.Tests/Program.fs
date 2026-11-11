module Fenix.Render.Tests.Program

open Expecto

[<EntryPoint>]
let main argv =
    runTestsWithCLIArgs
        []
        argv
        (testList
            "Fenix.Render.Tests"
            [ UnitTests.tests
              RenderTests.tests
              GpuRendererTests.tests
              GoldenTests.tests ])
