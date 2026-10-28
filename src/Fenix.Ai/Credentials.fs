namespace Fenix.Ai

open System
open System.IO
open System.Text
open System.Text.Json
open System.Text.Json.Nodes

type KeySource =
    | Keyring
    | LocalFile
    | Environment
    | NoKey

module KeySource =
    let toJson source =
        match source with
        | Keyring -> "keyring"
        | LocalFile -> "local_file"
        | Environment -> "environment"
        | NoKey -> "none"

    let ofJson (value: string) =
        match value.Trim().ToLowerInvariant() with
        | "keyring" -> Keyring
        | "local_file" -> LocalFile
        | "environment" -> Environment
        | _ -> NoKey

type ProviderSettings =
    { ProviderId: string
      DisplayName: string
      BaseUrl: string option
      ModelId: string option
      KeySource: KeySource
      EnvironmentVariable: string option
      ChatEndpoint: string option
      ModelsEndpoint: string option
      ModelHints: string list }

module ProviderSettings =
    let create (providerId: string) (displayName: string) =
        { ProviderId = providerId
          DisplayName = displayName
          BaseUrl = None
          ModelId = None
          KeySource = NoKey
          EnvironmentVariable = None
          ChatEndpoint = None
          ModelsEndpoint = None
          ModelHints = [] }

    let validateBaseUrl (value: string) =
        let trimmed = value.Trim()

        if trimmed = "" then
            Error "The base URL must not be empty."
        else
            match Uri.TryCreate(trimmed, UriKind.Absolute) with
            | true, uri when uri.Scheme = Uri.UriSchemeHttp || uri.Scheme = Uri.UriSchemeHttps ->
                if uri.UserInfo <> "" then
                    Error "The base URL must not include credentials."
                elif uri.Query <> "" || uri.Fragment <> "" then
                    Error "The base URL must not include a query or a fragment."
                else
                    Ok()
            | _ -> Error "The base URL must be an absolute http(s) URL."

    let validate (settings: ProviderSettings) =
        let providerId = settings.ProviderId.Trim()

        let validProviderId =
            providerId <> ""
            && providerId.Length <= 64
            && providerId
               |> Seq.forall (fun character ->
                   Char.IsAsciiLetterOrDigit character
                   || character = '-'
                   || character = '_'
                   || character = '.')

        if not validProviderId then
            Error "The provider id must be 1-64 letters, digits, '-', '_' or '.'."
        else
            let baseUrl =
                match settings.BaseUrl with
                | Some value -> validateBaseUrl value
                | None -> Ok()

            baseUrl
            |> Result.bind (fun () ->
                match settings.ModelId with
                | Some value when String.IsNullOrWhiteSpace value -> Error "The model id must not be empty."
                | _ -> Ok())
            |> Result.bind (fun () ->
                match settings.KeySource with
                | Environment ->
                    match settings.EnvironmentVariable with
                    | Some value when not (String.IsNullOrWhiteSpace value) -> Ok()
                    | _ -> Error "The environment key source requires an environment variable name."
                | Keyring
                | LocalFile
                | NoKey -> Ok())

    let credentialKey (settings: ProviderSettings) =
        "provider:" + settings.ProviderId.Trim()

    let environmentKey (settings: ProviderSettings) =
        match settings.KeySource, settings.EnvironmentVariable with
        | Environment, Some name when not (String.IsNullOrWhiteSpace name) ->
            match Environment.GetEnvironmentVariable(name.Trim()) with
            | null
            | "" -> None
            | value -> Some value
        | _ -> None

    let readKey (store: ITokenStore) (settings: ProviderSettings) =
        match settings.KeySource with
        | Environment -> Ok(environmentKey settings)
        | NoKey -> Ok None
        | Keyring
        | LocalFile -> store.Load(credentialKey settings)

type AiSettings =
    { Version: int
      ActiveProviderId: string option
      AllowFileFallback: bool
      Providers: ProviderSettings list }

module AiSettings =
    let currentVersion = 1

    let empty =
        { Version = currentVersion
          ActiveProviderId = None
          AllowFileFallback = false
          Providers = [] }

    let defaultPath () =
        Path.Combine(TokenStore.defaultDirectory (), "settings.json")

    let private jsonOptions = JsonSerializerOptions(WriteIndented = true)

    let private documentOptions =
        JsonDocumentOptions(AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip)

    let private optionValue (value: string option) : JsonNode =
        match value with
        | Some text -> JsonValue.Create text
        | None -> null

    let private stringArray (values: string list) =
        let array = JsonArray()

        for value in values do
            array.Add(JsonValue.Create value)

        array

    let toJson (settings: AiSettings) =
        let root = JsonObject()
        root["version"] <- JsonValue.Create currentVersion
        root["active_provider"] <- optionValue settings.ActiveProviderId
        root["allow_file_fallback"] <- JsonValue.Create settings.AllowFileFallback
        let providers = JsonArray()

        for provider in settings.Providers do
            let entry = JsonObject()
            entry["id"] <- JsonValue.Create provider.ProviderId
            entry["display_name"] <- JsonValue.Create provider.DisplayName
            entry["base_url"] <- optionValue provider.BaseUrl
            entry["model_id"] <- optionValue provider.ModelId
            entry["key_source"] <- JsonValue.Create(KeySource.toJson provider.KeySource)
            entry["environment_variable"] <- optionValue provider.EnvironmentVariable
            entry["chat_endpoint"] <- optionValue provider.ChatEndpoint
            entry["models_endpoint"] <- optionValue provider.ModelsEndpoint
            entry["model_hints"] <- stringArray provider.ModelHints
            providers.Add entry

        root["providers"] <- providers
        root.ToJsonString(jsonOptions)

    let private tryString (name: string) (element: JsonElement) =
        match element.TryGetProperty name with
        | true, value when value.ValueKind = JsonValueKind.String -> Some(value.GetString())
        | _ -> None

    let private tryInt (name: string) (element: JsonElement) =
        match element.TryGetProperty name with
        | true, value when value.ValueKind = JsonValueKind.Number ->
            match value.TryGetInt32() with
            | true, number -> Some number
            | _ -> None
        | _ -> None

    let private tryBool (name: string) (element: JsonElement) =
        match element.TryGetProperty name with
        | true, value when value.ValueKind = JsonValueKind.True -> Some true
        | true, value when value.ValueKind = JsonValueKind.False -> Some false
        | _ -> None

    let private tryStrings (name: string) (element: JsonElement) =
        match element.TryGetProperty name with
        | true, value when value.ValueKind = JsonValueKind.Array ->
            value.EnumerateArray()
            |> Seq.choose (fun item ->
                if item.ValueKind = JsonValueKind.String then
                    Some(item.GetString())
                else
                    None)
            |> Seq.toList
        | _ -> []

    let private parseProvider (element: JsonElement) =
        match tryString "id" element with
        | Some providerId when not (String.IsNullOrWhiteSpace providerId) ->
            let providerId = providerId.Trim()

            let provider =
                { ProviderId = providerId
                  DisplayName = tryString "display_name" element |> Option.defaultValue providerId
                  BaseUrl = tryString "base_url" element |> Option.filter (fun value -> value <> "")
                  ModelId = tryString "model_id" element |> Option.filter (fun value -> value <> "")
                  KeySource =
                    tryString "key_source" element
                    |> Option.map KeySource.ofJson
                    |> Option.defaultValue NoKey
                  EnvironmentVariable =
                    tryString "environment_variable" element
                    |> Option.filter (fun value -> value <> "")
                  ChatEndpoint = tryString "chat_endpoint" element |> Option.filter (fun value -> value <> "")
                  ModelsEndpoint = tryString "models_endpoint" element |> Option.filter (fun value -> value <> "")
                  ModelHints = tryStrings "model_hints" element }

            match ProviderSettings.validate provider with
            | Ok() -> Some provider
            | Error _ -> None
        | _ -> None

    let tryLoad (path: string) =
        try
            if not (File.Exists path) then
                Ok empty
            else
                use document = JsonDocument.Parse(File.ReadAllText path, documentOptions)
                let root = document.RootElement
                let version = tryInt "version" root |> Option.defaultValue currentVersion

                if version > currentVersion then
                    Error(
                        sprintf
                            "The AI settings schema version %d is newer than the supported version %d."
                            version
                            currentVersion
                    )
                elif version < 1 then
                    Error(sprintf "The AI settings schema version %d is not supported." version)
                else
                    let providers =
                        match root.TryGetProperty "providers" with
                        | true, value when value.ValueKind = JsonValueKind.Array ->
                            value.EnumerateArray()
                            |> Seq.choose parseProvider
                            |> Seq.distinctBy (fun provider -> provider.ProviderId.ToLowerInvariant())
                            |> Seq.toList
                        | _ -> []

                    Ok
                        { Version = currentVersion
                          ActiveProviderId =
                            tryString "active_provider" root |> Option.filter (fun value -> value <> "")
                          AllowFileFallback = tryBool "allow_file_fallback" root |> Option.defaultValue false
                          Providers = providers }
        with
        | :? JsonException as error -> Error(sprintf "The AI settings file is not valid JSON: %s" error.Message)
        | :? InvalidOperationException as error ->
            Error(sprintf "The AI settings file does not have the expected shape: %s" error.Message)
        | :? IOException as error -> Error(sprintf "The AI settings file could not be read: %s" error.Message)
        | :? UnauthorizedAccessException as error ->
            Error(sprintf "The AI settings file could not be read: %s" error.Message)

    let load (path: string) =
        match tryLoad path with
        | Ok settings -> settings
        | Error _ -> empty

    let validate (settings: AiSettings) =
        let providers = settings.Providers

        let duplicateIds =
            providers
            |> List.map (fun provider -> provider.ProviderId.Trim().ToLowerInvariant())
            |> List.distinct
            |> List.length
            <> providers.Length

        providers
        |> List.tryPick (fun provider ->
            match ProviderSettings.validate provider with
            | Error message -> Some message
            | Ok() -> None)
        |> function
            | Some message -> Error message
            | None when duplicateIds -> Error "Provider ids must be unique."
            | None when
                providers |> List.exists (fun provider -> provider.KeySource = LocalFile)
                && not settings.AllowFileFallback
                ->
                Error "The local file key source requires allow_file_fallback in the AI settings."
            | None ->
                match settings.ActiveProviderId with
                | Some activeId when
                    providers
                    |> List.exists (fun provider ->
                        String.Equals(provider.ProviderId, activeId, StringComparison.OrdinalIgnoreCase))
                    |> not
                    ->
                    Error "The active provider id does not match a configured provider."
                | _ -> Ok()

    let save (path: string) (settings: AiSettings) =
        try
            if TokenStore.isProjectPath path then
                Error "AI settings must not be stored under a project directory."
            else
                match validate settings with
                | Error message -> Error message
                | Ok() ->
                    SecureFile.writeAtomic path (settings |> toJson |> Encoding.UTF8.GetBytes)
                    Ok()
        with error ->
            Error error.Message

type CredentialPolicy =
    { AllowKeyring: bool
      AllowFileFallback: bool
      Directory: string option }

module CredentialPolicy =
    let defaults =
        { AllowKeyring = true
          AllowFileFallback = false
          Directory = None }

    let fromSettings (settings: AiSettings) =
        { AllowKeyring = true
          AllowFileFallback = settings.AllowFileFallback
          Directory = None }

    let toTokenStoreOptions (serviceName: string) (policy: CredentialPolicy) : TokenStore.Options =
        { ServiceName = serviceName
          Directory = policy.Directory
          AllowKeyring = policy.AllowKeyring
          AllowFileFallback = policy.AllowFileFallback }

    let validate (policy: CredentialPolicy) =
        match policy.Directory with
        | Some directory when TokenStore.isProjectPath directory ->
            Error "Credential storage must not be under a project directory."
        | _ -> Ok()

    let createStore (serviceName: string) (policy: CredentialPolicy) : Result<ITokenStore, string> =
        match validate policy with
        | Error message -> Error message
        | Ok() -> Ok(TokenStore.create (toTokenStoreOptions serviceName policy))
