module Fenix.IDE.Tests.Tests

open Expecto

[<EntryPoint>]
let main args =
    runTestsWithCLIArgs
        []
        args
        (testSequenced (
            testList
                "Fenix IDE"
                [ ProgramTests.tests
                  CommandTests.tests
                  ProjectSystemTests.tests
                  ProcessRunnerTests.tests
                  LocalStudioTests.tests
                  StudioAiTests.tests
                  AiRuntimeTests.tests
                  InteractionSimulationTests.tests
                  TaskTests.tests
                  TerminalShortcutsTests.tests
                  TerminalRuntimeTests.tests
                  TerminalIntegrationTests.tests
                  LocTests.tests ]
        ))
