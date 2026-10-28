module Fenix.Ai.Tests.CredentialsTests

open System
open System.IO
open System.Text.Json
open Expecto
open Fenix.Ai

let private tempDirectory () =
    Path.Combine(Path.GetTempPath(), "fenix-ai-credentials-" + Guid.NewGuid().ToString("N"))

let private withDirectory (work: string -> unit) =
    let directory = tempDirectory ()

    try
        work directory
    finally
        if Directory.Exists directory then
            Directory.Delete(directory, true)

let private isUnder (parent: string) (child: string) =
    let comparison =
        if OperatingSystem.IsWindows() then
            StringComparison.OrdinalIgnoreCase
        else
            StringComparison.Ordinal

    let parent = Path.GetFullPath(parent).TrimEnd(Path.DirectorySeparatorChar)
    let child = Path.GetFullPath child

    child = parent
    || child.StartsWith(parent + string Path.DirectorySeparatorChar, comparison)

let private sampleProvider =
    { ProviderSettings.create "openai" "OpenAI" with
        BaseUrl = Some "https://api.openai.com/v1"
        ModelId = Some "gpt-4o-mini"
        KeySource = KeySource.Environment
        EnvironmentVariable = Some "FENIX_TEST_OPENAI_KEY"
        ModelsEndpoint = Some "/models"
        ModelHints = [ "gpt-4o-mini"; "gpt-4o" ] }

let private sampleSettings =
    { AiSettings.empty with
        ActiveProviderId = Some "openai"
        Providers = [ sampleProvider ] }

let tests =
    testList
        "Credentials"
        [ test "settings round-trip through the versioned schema" {
              withDirectory (fun directory ->
                  let path = Path.Combine(directory, "settings.json")

                  let settings =
                      { sampleSettings with
                          AllowFileFallback = true
                          Providers =
                              [ sampleProvider
                                { ProviderSettings.create "local" "Local" with
                                    BaseUrl = Some "http://localhost:11434/v1"
                                    ModelId = Some "llama3.2"
                                    KeySource = KeySource.NoKey } ] }

                  Expect.equal (AiSettings.save path settings) (Ok()) "saving should succeed"
                  Expect.equal (AiSettings.load path) settings "loading should return the saved settings"

                  let text = File.ReadAllText path
                  use document = JsonDocument.Parse text
                  let root = document.RootElement

                  Expect.equal
                      (root.GetProperty("version").GetInt32())
                      AiSettings.currentVersion
                      "the schema version should be written"

                  Expect.equal
                      (root.GetProperty("allow_file_fallback").GetBoolean())
                      true
                      "the explicit fallback approval should be written"

                  Expect.equal (root.GetProperty("providers").GetArrayLength()) 2 "both providers should be written"

                  Expect.isFalse (text.Contains "api_key") "settings must not have a secret field"
                  Expect.isFalse (text.Contains "Bearer") "settings must not have a bearer token"

                  if not (OperatingSystem.IsWindows()) then
                      Expect.equal
                          (File.GetUnixFileMode path)
                          (UnixFileMode.UserRead ||| UnixFileMode.UserWrite)
                          "the settings file should be owner read/write only")
          }

          test "corrupt and unsupported settings fall back to empty" {
              withDirectory (fun directory ->
                  Directory.CreateDirectory directory |> ignore
                  let path = Path.Combine(directory, "settings.json")
                  File.WriteAllText(path, "{ this is not json")

                  match AiSettings.tryLoad path with
                  | Error message ->
                      Expect.stringContains message "not valid JSON" "the parse error should be reported"
                  | Ok settings -> failtestf "expected a parse error but got %A" settings

                  Expect.equal (AiSettings.load path) AiSettings.empty "a corrupt file should load as empty"

                  File.WriteAllText(path, """{"version":99,"providers":[]}""")

                  match AiSettings.tryLoad path with
                  | Error message -> Expect.stringContains message "newer" "the version should be reported"
                  | Ok settings -> failtestf "expected a version error but got %A" settings

                  Expect.equal (AiSettings.load path) AiSettings.empty "a newer schema should load as empty")
          }

          test "settings and error messages never contain keys or project paths" {
              let variable = "FENIX_AI_TEST_KEY_" + Guid.NewGuid().ToString("N")
              let secret = "sk-test-secret-1234567890"
              Environment.SetEnvironmentVariable(variable, secret)

              try
                  withDirectory (fun directory ->
                      let path = Path.Combine(directory, "settings.json")

                      let provider =
                          { sampleProvider with
                              KeySource = KeySource.Environment
                              EnvironmentVariable = Some variable }

                      let settings =
                          { AiSettings.empty with
                              Providers = [ provider ] }

                      Expect.equal (AiSettings.save path settings) (Ok()) "saving should succeed"

                      let text = File.ReadAllText path
                      Expect.isFalse (text.Contains secret) "the settings file must not contain the key"
                      Expect.isFalse (text.Contains "sk-") "the settings file must not contain a key prefix"
                      Expect.isFalse (text.Contains "Bearer") "the settings file must not contain a bearer token"

                      let defaultPath = AiSettings.defaultPath ()
                      let profile = Environment.GetFolderPath Environment.SpecialFolder.UserProfile
                      let workingDirectory = Path.GetFullPath Environment.CurrentDirectory

                      Expect.isTrue
                          (isUnder profile defaultPath)
                          "the default settings path should be under the user profile"

                      Expect.isFalse
                          (isUnder workingDirectory defaultPath)
                          "the default settings path must not be under the project directory"

                      let store = InMemoryTokenStore()

                      let invalidUrl =
                          { provider with
                              BaseUrl = Some "http://user:pass@example.com/v1" }

                      match ProviderSettings.validate invalidUrl with
                      | Error message ->
                          Expect.isFalse (message.Contains "user:pass") "the error must not echo the credentials"
                      | Ok() -> failtest "expected the credential-bearing URL to be rejected"

                      Expect.equal
                          (ProviderSettings.readKey (store :> ITokenStore) provider)
                          (Ok(Some secret))
                          "the environment key should be read at call time"

                      Expect.equal store.Count 0 "the environment key must not be persisted")
              finally
                  Environment.SetEnvironmentVariable(variable, null)
          }

          test "environment keys are read at call time and never persisted" {
              let variable = "FENIX_AI_TEST_KEY_" + Guid.NewGuid().ToString("N")

              try
                  withDirectory (fun directory ->
                      let provider =
                          { sampleProvider with
                              KeySource = KeySource.Environment
                              EnvironmentVariable = Some variable }

                      let store = InMemoryTokenStore()
                      Environment.SetEnvironmentVariable(variable, "first-key")

                      Expect.equal
                          (ProviderSettings.readKey (store :> ITokenStore) provider)
                          (Ok(Some "first-key"))
                          "the first environment value should be read"

                      let path = Path.Combine(directory, "settings.json")

                      Expect.equal
                          (AiSettings.save
                              path
                              { AiSettings.empty with
                                  Providers = [ provider ] })
                          (Ok())
                          "saving should succeed"

                      let saved = File.ReadAllText path

                      Expect.isFalse (saved.Contains "first-key") "the environment value must not be written"

                      Environment.SetEnvironmentVariable(variable, "second-key")

                      Expect.equal
                          (ProviderSettings.readKey (store :> ITokenStore) provider)
                          (Ok(Some "second-key"))
                          "the new environment value should be read on the next call"

                      Expect.equal store.Count 0 "nothing should be stored for an environment key")
              finally
                  Environment.SetEnvironmentVariable(variable, null)
          }

          test "base URL validation rejects credentials and non-http schemes" {
              Expect.equal
                  (ProviderSettings.validateBaseUrl "https://api.example.com/v1")
                  (Ok())
                  "https should be accepted"

              Expect.equal
                  (ProviderSettings.validateBaseUrl "http://localhost:11434/v1")
                  (Ok())
                  "http should be accepted for local providers"

              match ProviderSettings.validateBaseUrl "http://user:pass@example.com/v1" with
              | Error message ->
                  Expect.stringContains message "credentials" "the userinfo should be rejected"
                  Expect.isFalse (message.Contains "user:pass") "the error must not echo the credentials"
              | Ok() -> failtest "a URL with credentials should be rejected"

              Expect.isTrue
                  (ProviderSettings.validateBaseUrl "ftp://example.com/v1" |> Result.isError)
                  "non-http schemes should be rejected"

              Expect.isTrue
                  (ProviderSettings.validateBaseUrl "/relative/path" |> Result.isError)
                  "relative URLs should be rejected"

              Expect.isTrue
                  (ProviderSettings.validateBaseUrl "https://example.com/v1?key=value"
                   |> Result.isError)
                  "query strings should be rejected"
          }

          test "settings validation enforces provider ids, model ids and fallback approval" {
              let invalidId =
                  { sampleProvider with
                      ProviderId = "not a provider" }

              match
                  AiSettings.validate
                      { AiSettings.empty with
                          Providers = [ invalidId ] }
              with
              | Error message -> Expect.stringContains message "provider id" "the provider id should be validated"
              | Ok() -> failtest "an invalid provider id should be rejected"

              let invalidModel =
                  { sampleProvider with
                      ModelId = Some " " }

              match
                  AiSettings.validate
                      { AiSettings.empty with
                          Providers = [ invalidModel ] }
              with
              | Error message -> Expect.stringContains message "model id" "an empty model id should be rejected"
              | Ok() -> failtest "an empty model id should be rejected"

              let localFile =
                  { sampleProvider with
                      KeySource = KeySource.LocalFile
                      EnvironmentVariable = None }

              match
                  AiSettings.validate
                      { AiSettings.empty with
                          Providers = [ localFile ] }
              with
              | Error message ->
                  Expect.stringContains message "allow_file_fallback" "the file key source should need approval"
              | Ok() -> failtest "the local file key source should require explicit approval"

              Expect.equal
                  (AiSettings.validate
                      { AiSettings.empty with
                          AllowFileFallback = true
                          Providers = [ localFile ] })
                  (Ok())
                  "approving the fallback should accept the local file key source"
          }

          test "file fallback is refused unless explicitly approved" {
              withDirectory (fun directory ->
                  let store =
                      TokenStore.create
                          { TokenStore.Options.defaults with
                              Directory = Some directory
                              AllowKeyring = false
                              AllowFileFallback = false }

                  match store.Save("client", "secret") with
                  | Error message -> Expect.stringContains message "fallback" "the error should explain how to opt in"
                  | Ok() -> failtest "saving should be refused without approval"

                  Expect.isFalse (Directory.Exists directory) "no file or directory should be created"

                  match store.Load "client" with
                  | Error message -> Expect.stringContains message "fallback" "loading should be refused"
                  | Ok _ -> failtest "loading should be refused without approval")
          }

          test "approved file fallback writes owner-only credentials" {
              withDirectory (fun directory ->
                  let policy =
                      { CredentialPolicy.defaults with
                          AllowKeyring = false
                          AllowFileFallback = true
                          Directory = Some directory }

                  match CredentialPolicy.createStore "dev.fenix.ai" policy with
                  | Error message -> failtestf "the store should be created: %s" message
                  | Ok store ->
                      Expect.equal (store.Save("client", "payload")) (Ok()) "saving should succeed"
                      Expect.equal (store.Load "client") (Ok(Some "payload")) "loading should return the value"
                      Expect.hasLength (Directory.GetFiles directory) 1 "one credential file should exist"

                      if not (OperatingSystem.IsWindows()) then
                          let file = Directory.GetFiles directory |> Array.exactlyOne

                          Expect.equal
                              (File.GetUnixFileMode file)
                              (UnixFileMode.UserRead ||| UnixFileMode.UserWrite)
                              "the credential file should be owner read/write only")
          }

          test "credential directories under a project are refused" {
              withDirectory (fun directory ->
                  Directory.CreateDirectory(Path.Combine(directory, ".git")) |> ignore

                  let policy =
                      { CredentialPolicy.defaults with
                          Directory = Some directory
                          AllowKeyring = false
                          AllowFileFallback = true }

                  match CredentialPolicy.validate policy with
                  | Error message -> Expect.stringContains message "project" "the project path should be refused"
                  | Ok() -> failtest "a project directory should be refused"

                  match CredentialPolicy.createStore "dev.fenix.ai" policy with
                  | Error message -> Expect.stringContains message "project" "the store should be refused"
                  | Ok _ -> failtest "a store under a project should be refused"

                  Expect.throws
                      (fun () ->
                          TokenStore.create (CredentialPolicy.toTokenStoreOptions "dev.fenix.ai" policy)
                          |> ignore)
                      "TokenStore.create should also refuse a project directory"

                  match AiSettings.save (Path.Combine(directory, "settings.json")) AiSettings.empty with
                  | Error message ->
                      Expect.stringContains message "project" "settings should not be written in a project"
                  | Ok() -> failtest "settings should be refused inside a project")
          }

          test "credential policy follows the explicit fallback approval" {
              let policy =
                  CredentialPolicy.fromSettings
                      { AiSettings.empty with
                          AllowFileFallback = true }

              Expect.isTrue policy.AllowKeyring "the keyring should be preferred"
              Expect.isTrue policy.AllowFileFallback "the approval should be carried over"

              Expect.equal
                  (CredentialPolicy.toTokenStoreOptions "dev.fenix.ai" policy)
                  { ServiceName = "dev.fenix.ai"
                    Directory = None
                    AllowKeyring = true
                    AllowFileFallback = true }
                  "the token store options should reflect the policy"

              Expect.isFalse
                  (CredentialPolicy.fromSettings AiSettings.empty).AllowFileFallback
                  "the default policy should not approve the file fallback"
          } ]
