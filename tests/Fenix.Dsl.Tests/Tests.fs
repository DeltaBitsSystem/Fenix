module Fenix.Dsl.Tests.Tests

open Expecto

[<EntryPoint>]
let main argv =
    runTestsWithCLIArgs
        []
        argv
        (Tests.testList
            "Fenix.Dsl"
            [ ElementTests.tests
              BuilderTests.tests
              PropsTests.tests
              TextPropsTests.tests
              ToLayoutTests.tests
              HitTestTests.tests
              PaintTests.tests
              SemanticsTests.tests
              ThemeTests.tests
              TooltipTests.tests ])
