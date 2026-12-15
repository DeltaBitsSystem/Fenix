module Fenix.Controls.Tests.Program

open Expecto

[<EntryPoint>]
let main argv =
    runTestsWithCLIArgs
        []
        argv
        (Tests.testList
            "Fenix.Controls"
            [ AccessibilityTests.tests
              CheckboxTests.tests
              IndicatorTests.tests
              FlagTests.tests
              NewControlsTests.tests
              ComboBoxTests.tests
              RadioButtonTests.tests
              SliderTests.tests
              TextInputTests.tests
              ControlStateTests.tests
              EditingTests.tests
              TreeViewTests.tests
              ListViewTests.tests
              DataGridTests.tests
              MenuTests.tests
              TabControlTests.tests
              DialogTests.tests
              ScrollContainerTests.tests
              SplitterTests.tests
              StudioSurfaceTests.tests
              DocumentTabsTests.tests
              OutputPanelTests.tests
              ToolBarTests.tests
              CodeEditorTests.tests
              SearchPanelTests.tests
              TerminalViewTests.tests ])
