module Fenix.Elmish.Tests.Tests

open Expecto

[<EntryPoint>]
let main argv =
    runTestsWithCLIArgs
        []
        argv
        (Tests.testList
            "Fenix.Elmish"
            [ CmdTests.tests
              KeyboardNavigationTests.tests
              KeyboardAuditTests.tests
              FocusTests.tests
              ProgramTests.tests
              RuntimeTests.tests
              ClipboardTests.tests
              FileDialogTests.tests
              InteractionTests.tests
              ShortcutTests.tests
              ThemeTests.tests
              SubTests.tests
              ProfilerTests.tests
              AllocationTests.tests
              TouchScrollTests.tests ])
