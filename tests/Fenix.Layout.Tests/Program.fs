module Fenix.Layout.Tests.Program

open Expecto

[<EntryPoint>]
let main argv =
    runTestsWithCLIArgs
        []
        argv
        (Tests.testList
            "Fenix.Layout"
            [ TypesTests.tests
              RowTests.tests
              ColumnTests.tests
              GrowTests.tests
              DebugTests.tests
              JustifyContentTests.tests
              AlignItemsTests.tests
              GapTests.tests
              MarginPaddingTests.tests
              OverflowTests.tests
              NestedTests.tests
              StressTests.tests
              PropertyTests.tests
              EdgeCaseTests.tests
              MinMaxConstraintTests.tests
              AutoSizeTests.tests
              MarginLayoutTests.tests
              OverlayTests.tests
              FrUnitTests.tests
              MeasureArrangeTests.tests
              IdeShellRegressionTests.tests
              InvalidationTests.tests
              TextLayoutTests.tests
              PlacementTests.tests ])
