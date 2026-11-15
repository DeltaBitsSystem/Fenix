namespace Fenix.IDE

open System
open Fenix.Ai

type ResolvedProvider =
    { Provider: IAiProvider
      ProviderId: string
      Model: string
      BaseUrl: string
      Dispose: unit -> unit }

module AiRuntime =
    let deepseek =
        { ProviderSettings.create "deepseek" "DeepSeek" with
            BaseUrl = Some "https://api.deepseek.com"
            ModelId = Some "deepseek-chat"
            KeySource = Keyring
            EnvironmentVariable = Some "DEEPSEEK_API_KEY"
            ModelHints = [ "deepseek-chat"; "deepseek-reasoner" ] }

    let private settings () =
        let loaded = AiSettings.load (AiSettings.defaultPath ())

        if loaded.Providers.IsEmpty then
            { loaded with
                ActiveProviderId = Some deepseek.ProviderId
                Providers = [ deepseek ] }
        else
            loaded

    let private activeProvider (settings: AiSettings) =
        let byActive =
            settings.ActiveProviderId
            |> Option.bind (fun id ->
                settings.Providers
                |> List.tryFind (fun provider -> provider.ProviderId.Equals(id, StringComparison.OrdinalIgnoreCase)))

        byActive
        |> Option.orElse (settings.Providers |> List.tryHead)
        |> Option.defaultValue deepseek

    let private keyFor (settings: ProviderSettings) =
        let environmentKey =
            match settings.EnvironmentVariable with
            | Some name when not (String.IsNullOrWhiteSpace name) ->
                Environment.GetEnvironmentVariable(name.Trim()) |> Option.ofObj
            | _ -> None

        match environmentKey with
        | Some value when not (String.IsNullOrWhiteSpace value) -> Ok value
        | _ ->
            let store = TokenStore.createDefault ()

            match store.Load(ProviderSettings.credentialKey settings) with
            | Ok(Some value) when not (String.IsNullOrWhiteSpace value) -> Ok value
            | Ok _ -> Error "Falta la API key de DeepSeek. Guardala en el panel IA o configurá DEEPSEEK_API_KEY."
            | Error error -> Error error

    let resolveWith
        (settings: AiSettings)
        (readKey: ProviderSettings -> Result<string, string>)
        (modelOverride: string option)
        : Result<ResolvedProvider, string> =
        try
            let settings = activeProvider settings
            let providerId = settings.ProviderId.Trim().ToLowerInvariant()

            let model =
                modelOverride
                |> Option.filter (fun value -> not (String.IsNullOrWhiteSpace value))
                |> Option.orElse settings.ModelId
                |> Option.defaultValue deepseek.ModelId.Value

            match providerId with
            | "deepseek"
            | "openai"
            | "openai-compatible" ->
                let baseUrl =
                    settings.BaseUrl
                    |> Option.filter (fun value -> not (String.IsNullOrWhiteSpace value))
                    |> Option.defaultValue deepseek.BaseUrl.Value

                readKey settings
                |> Result.map (fun key ->
                    let provider =
                        new OpenAiCompatibleProvider(
                            { OpenAiCompatibleConfig.defaults with
                                BaseUrl = baseUrl
                                ApiKey = Some key
                                ThinkingEnabled = Some false
                                MaxAttempts = 2 }
                        )

                    { Provider = provider :> IAiProvider
                      ProviderId = settings.ProviderId
                      Model = model
                      BaseUrl = baseUrl
                      Dispose = fun () -> (provider :> IDisposable).Dispose() })
            | "anthropic" ->
                let baseUrl = settings.BaseUrl |> Option.defaultValue "https://api.anthropic.com"

                readKey settings
                |> Result.map (fun key ->
                    let provider =
                        new AnthropicProvider(
                            { AnthropicConfig.defaults with
                                BaseUrl = baseUrl
                                ApiKey = Some key }
                        )

                    { Provider = provider :> IAiProvider
                      ProviderId = settings.ProviderId
                      Model = model
                      BaseUrl = baseUrl
                      Dispose = fun () -> (provider :> IDisposable).Dispose() })
            | "chatgpt" ->
                Error "El proveedor ChatGPT plan se configura desde el flujo de autenticación, no desde una API key."
            | other -> Error(sprintf "Proveedor de IA no soportado por el agente: %s." other)
        with error ->
            Error error.Message

    let resolve (modelOverride: string option) =
        resolveWith (settings ()) keyFor modelOverride
