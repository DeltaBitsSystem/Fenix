namespace Fenix.Ai

open System
open System.Collections.Concurrent
open System.IO
open System.Net.Http
open System.Net.Http.Headers
open System.Text.Json
open System.Threading
open System.Threading.Tasks

type CatalogModel =
    { Id: string
      DisplayName: string option
      OwnedBy: string option }

type CatalogResult =
    | Models of CatalogModel list
    | Unsupported of string

type ModelCatalogCredentials =
    | ApiKey of string option
    | PlanSession of ChatGptAuthClient * ChatGptSession
    | NoCredentials

type ModelCatalogOptions = { Timeout: TimeSpan }

module ModelCatalogOptions =
    let defaults = { Timeout = TimeSpan.FromSeconds 10.0 }

type CatalogProviderKind =
    | OpenAiCompatible
    | Anthropic
    | ChatGptPlan

module CatalogProviderKind =
    let ofProviderId (providerId: string) =
        match providerId.Trim().ToLowerInvariant() with
        | "anthropic" -> Anthropic
        | "chatgpt-plan" -> ChatGptPlan
        | _ -> OpenAiCompatible

module ModelCatalog =
    let manualModel (modelId: string) =
        if String.IsNullOrWhiteSpace modelId then
            Error "The model id must not be empty."
        else
            Ok
                { Id = modelId.Trim()
                  DisplayName = None
                  OwnedBy = None }

    let private tryString (name: string) (element: JsonElement) =
        match element.TryGetProperty name with
        | true, value when value.ValueKind = JsonValueKind.String -> Some(value.GetString())
        | _ -> None

    let parseModels (body: string) : Result<CatalogModel list, AiError> =
        try
            use document = JsonDocument.Parse body
            let root = document.RootElement

            let entries =
                if root.ValueKind <> JsonValueKind.Object then
                    []
                else
                    match root.TryGetProperty "data" with
                    | true, value when value.ValueKind = JsonValueKind.Array -> value.EnumerateArray() |> Seq.toList
                    | _ -> []

            let models =
                entries
                |> List.choose (fun entry ->
                    if entry.ValueKind <> JsonValueKind.Object then
                        None
                    else
                        match tryString "id" entry with
                        | Some id when not (String.IsNullOrWhiteSpace id) ->
                            Some
                                { Id = id.Trim()
                                  DisplayName =
                                    match tryString "display_name" entry with
                                    | Some value -> Some value
                                    | None -> tryString "name" entry
                                  OwnedBy = tryString "owned_by" entry }
                        | _ -> None)
                |> List.distinctBy (fun model -> model.Id)

            Ok models
        with :? JsonException as error ->
            Error(ProtocolError(sprintf "The model list response was invalid: %s" error.Message))

    let private resolveEndpoint (provider: ProviderSettings) =
        match provider.BaseUrl with
        | None -> Error "The provider has no base URL."
        | Some baseUrl ->
            let value =
                match provider.ModelsEndpoint with
                | Some hint when Uri.IsWellFormedUriString(hint, UriKind.Absolute) -> hint
                | Some hint -> sprintf "%s/%s" (baseUrl.TrimEnd '/') (hint.TrimStart '/')
                | None -> sprintf "%s/models" (baseUrl.TrimEnd '/')

            match Uri.TryCreate(value, UriKind.Absolute) with
            | true, uri when uri.Scheme = Uri.UriSchemeHttp || uri.Scheme = Uri.UriSchemeHttps -> Ok uri
            | _ -> Error "The models endpoint must be an absolute http(s) URL."

    let fetchOpenAiAsync
        (http: HttpClient)
        (options: ModelCatalogOptions)
        (provider: ProviderSettings)
        (apiKey: string option)
        (ct: CancellationToken)
        : Task<Result<CatalogModel list, AiError>> =
        task {
            match resolveEndpoint provider with
            | Error message -> return Error(InvalidRequest message)
            | Ok endpoint ->
                use linked = CancellationTokenSource.CreateLinkedTokenSource ct
                linked.CancelAfter options.Timeout

                try
                    use request = new HttpRequestMessage(HttpMethod.Get, endpoint)

                    match apiKey with
                    | Some key when key <> "" ->
                        request.Headers.Authorization <- AuthenticationHeaderValue("Bearer", key)
                    | _ -> ()

                    request.Headers.Accept.Add(MediaTypeWithQualityHeaderValue "application/json")
                    let! response = http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, linked.Token)
                    use response = response
                    let! body = response.Content.ReadAsStringAsync linked.Token

                    if response.IsSuccessStatusCode then
                        return parseModels body
                    else
                        return Error(OpenAiErrors.ofStatus response.StatusCode body)
                with
                | :? OperationCanceledException when not ct.IsCancellationRequested ->
                    return Error(NetworkError "The model list request timed out.")
                | :? HttpRequestException as error -> return Error(NetworkError error.Message)
                | :? IOException as error -> return Error(NetworkError error.Message)
        }

    let fetchChatGptPlanAsync
        (options: ModelCatalogOptions)
        (auth: ChatGptAuthClient)
        (session: ChatGptSession)
        (ct: CancellationToken)
        : Task<Result<CatalogModel list, AiError>> =
        task {
            use linked = CancellationTokenSource.CreateLinkedTokenSource ct
            linked.CancelAfter options.Timeout

            try
                let! result = auth.DiscoverModelsAsync(session, linked.Token)

                match result with
                | Ok models ->
                    return
                        Ok(
                            models
                            |> List.map (fun model ->
                                { Id = model.Slug
                                  DisplayName = Some model.DisplayName
                                  OwnedBy = None })
                        )
                | Error error -> return Error(ChatGptError.toAiError error)
            with :? OperationCanceledException when not ct.IsCancellationRequested ->
                return Error(NetworkError "The model list request timed out.")
        }

type ModelCatalog(httpClient: HttpClient, ?options: ModelCatalogOptions) =
    let options = defaultArg options ModelCatalogOptions.defaults
    let cache = ConcurrentDictionary<string, CatalogModel list>(StringComparer.Ordinal)

    let cacheKey (provider: ProviderSettings) =
        provider.ProviderId.Trim().ToLowerInvariant()
        + "|"
        + defaultArg provider.BaseUrl ""
        + "|"
        + defaultArg provider.ModelsEndpoint ""

    member _.Cached(provider: ProviderSettings) =
        match cache.TryGetValue(cacheKey provider) with
        | true, models -> Some models
        | _ -> None

    member _.Clear() = cache.Clear()

    member private _.FetchCached
        (
            provider: ProviderSettings,
            refresh: bool,
            fetch: unit -> Task<Result<CatalogModel list, AiError>>
        ) =
        task {
            let key = cacheKey provider

            let cached =
                if refresh then
                    None
                else
                    match cache.TryGetValue key with
                    | true, models -> Some models
                    | _ -> None

            match cached with
            | Some models -> return Ok(Models models)
            | None ->
                let! result = fetch ()

                match result with
                | Ok models ->
                    cache[key] <- models
                    return Ok(Models models)
                | Error error -> return Error error
        }

    member this.FetchOpenAiAsync
        (
            provider: ProviderSettings,
            apiKey: string option,
            refresh: bool,
            ct: CancellationToken
        ) =
        this.FetchCached(
            provider,
            refresh,
            (fun () -> ModelCatalog.fetchOpenAiAsync httpClient options provider apiKey ct)
        )

    member this.FetchChatGptPlanAsync
        (
            provider: ProviderSettings,
            auth: ChatGptAuthClient,
            session: ChatGptSession,
            refresh: bool,
            ct: CancellationToken
        ) =
        this.FetchCached(provider, refresh, (fun () -> ModelCatalog.fetchChatGptPlanAsync options auth session ct))

    member this.FetchAsync
        (
            provider: ProviderSettings,
            credentials: ModelCatalogCredentials,
            refresh: bool,
            ct: CancellationToken
        ) : Task<Result<CatalogResult, AiError>> =
        match CatalogProviderKind.ofProviderId provider.ProviderId with
        | Anthropic ->
            Task.FromResult(
                Ok(Unsupported "Anthropic does not publish a model list endpoint; enter the model id manually.")
            )
        | ChatGptPlan ->
            match credentials with
            | PlanSession(auth, session) -> this.FetchChatGptPlanAsync(provider, auth, session, refresh, ct)
            | _ ->
                Task.FromResult(
                    Ok(Unsupported "Sign in with ChatGPT to discover plan models, or enter the model id manually.")
                )
        | OpenAiCompatible ->
            match credentials with
            | ApiKey key -> this.FetchOpenAiAsync(provider, key, refresh, ct)
            | _ -> this.FetchOpenAiAsync(provider, None, refresh, ct)
