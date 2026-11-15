module Fenix.IDE.Tests.AiRuntimeTests

open Expecto
open Fenix.Ai
open Fenix.IDE

let tests =
    testList
        "AI runtime"
        [ testCase "the provider factory resolves the configured DeepSeek model without leaking keys"
          <| fun () ->
              let settings =
                  { AiSettings.empty with
                      ActiveProviderId = Some "deepseek"
                      Providers = [ AiRuntime.deepseek ] }

              match AiRuntime.resolveWith settings (fun _ -> Ok "sk-test") (Some "deepseek-reasoner") with
              | Error message -> failtest message
              | Ok resolved ->
                  try
                      Expect.equal resolved.ProviderId "deepseek" "Provider id is preserved"
                      Expect.equal resolved.Model "deepseek-reasoner" "The task model wins"
                      Expect.equal resolved.BaseUrl "https://api.deepseek.com" "Base URL comes from settings"
                      Expect.equal resolved.Provider.Info.SupportsTools true "The provider advertises tool support"
                  finally
                      resolved.Dispose()

          testCase "missing credentials fail before any network call"
          <| fun () ->
              let settings =
                  { AiSettings.empty with
                      Providers = [ AiRuntime.deepseek ] }

              match AiRuntime.resolveWith settings (fun _ -> Error "sin clave") None with
              | Ok _ -> failtest "A missing key must not produce a provider"
              | Error message -> Expect.stringContains message "sin clave" "The key error is returned" ]
