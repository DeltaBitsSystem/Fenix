module Fenix.Ai.Tests.Program

open Expecto

[<EntryPoint>]
let main argv =
    runTestsWithCLIArgs
        []
        argv
        (Tests.testList
            "Fenix.Ai"
            [ ContractsTests.tests
              SseTests.tests
              OpenAiCompatibleTests.tests
              AnthropicTests.tests
              AgentAdapterTests.tests
              ChatGptAuthTests.tests
              ChatGptProviderTests.tests
              CredentialsTests.tests
              ModelCatalogTests.tests ])
