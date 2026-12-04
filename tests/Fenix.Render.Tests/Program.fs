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
              SvgPathTests.tests
              RenderTests.tests
              GpuRendererTests.tests
              RendererDefectTests.tests
              GoldenTests.tests ])
