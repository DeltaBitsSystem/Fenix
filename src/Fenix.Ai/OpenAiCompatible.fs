namespace Fenix.Ai

open System
open System.Collections.Generic
open System.IO
open System.Net
open System.Net.Http
open System.Net.Http.Headers
open System.Text
open System.Text.Json
open System.Text.Json.Nodes
open System.Threading
open System.Threading.Tasks

module private OpenAiPayload =
    let private roleName role =
        match role with
        | Role.System -> "system"
        | Role.User -> "user"
        | Role.Assistant -> "assistant"
        | Role.Tool -> "tool"

    let private toolCallObject (call: ToolCall) =
        let functionObject = JsonObject()
        functionObject["name"] <- JsonValue.Create call.Name
        functionObject["arguments"] <- JsonValue.Create call.Arguments

        let entry = JsonObject()
        entry["id"] <- JsonValue.Create call.Id
        entry["type"] <- JsonValue.Create "function"
        entry["function"] <- functionObject
        entry

    let private messageObjects (message: ChatMessage) =
        match message.Role with
        | Role.Tool ->
            message
            |> ChatMessage.toolResults
            |> List.map (fun result ->
                let entry = JsonObject()
                entry["role"] <- JsonValue.Create "tool"
                entry["tool_call_id"] <- JsonValue.Create result.ToolCallId
                entry["content"] <- JsonValue.Create result.Content
                entry)
        | role ->
            let entry = JsonObject()
            entry["role"] <- JsonValue.Create(roleName role)
            entry["content"] <- JsonValue.Create(ChatMessage.text message)
            let calls = ChatMessage.toolCalls message

            if not calls.IsEmpty then
                let callsArray = JsonArray()

                for call in calls do
                    callsArray.Add(toolCallObject call)

                entry["tool_calls"] <- callsArray

            [ entry ]

    let requestBody (request: ChatRequest) : Result<string, AiError> =
        try
            let body = JsonObject()
            body["model"] <- JsonValue.Create request.Model
            body["stream"] <- JsonValue.Create true

            let streamOptions = JsonObject()
            streamOptions["include_usage"] <- JsonValue.Create true
            body["stream_options"] <- streamOptions

            let messages = JsonArray()

            for message in request.Messages do
                for entry in messageObjects message do
                    messages.Add entry

            body["messages"] <- messages

            if not request.Tools.IsEmpty then
                let tools = JsonArray()

                for tool in request.Tools do
                    let functionObject = JsonObject()
                    functionObject["name"] <- JsonValue.Create tool.Name
                    functionObject["description"] <- JsonValue.Create tool.Description
                    functionObject["parameters"] <- JsonNode.Parse tool.ParametersSchema

                    let entry = JsonObject()
                    entry["type"] <- JsonValue.Create "function"
                    entry["function"] <- functionObject
                    tools.Add entry

                body["tools"] <- tools
                body["tool_choice"] <- JsonValue.Create "auto"

            match request.Temperature with
            | Some value -> body["temperature"] <- JsonValue.Create value
            | None -> ()

            match request.MaxTokens with
            | Some value -> body["max_tokens"] <- JsonValue.Create value
            | None -> ()

            Ok(body.ToJsonString())
        with :? JsonException as ex ->
            Error(InvalidRequest(sprintf "Invalid tool parameters schema: %s" ex.Message))

module internal OpenAiErrors =
    let private truncate (limit: int) (value: string) =
        if value.Length <= limit then
            value
        else
            value.Substring(0, limit)

    let private messageFrom (body: string) =
        let trimmed = body.Trim()

        if trimmed = "" then
            None
        else
            try
                use document = JsonDocument.Parse trimmed
                let root = document.RootElement

                let message =
                    match root.TryGetProperty "error" with
                    | true, error when error.ValueKind = JsonValueKind.String -> Some(error.GetString())
                    | true, error when error.ValueKind = JsonValueKind.Object ->
                        match error.TryGetProperty "message" with
                        | true, value when value.ValueKind = JsonValueKind.String -> Some(value.GetString())
                        | _ -> None
                    | _ -> None

                Some(defaultArg message (truncate 500 trimmed))
            with :? JsonException ->
                Some(truncate 500 trimmed)

    let ofStatus (status: HttpStatusCode) (body: string) =
        let message =
            defaultArg (messageFrom body) (sprintf "HTTP %d %O" (int status) status)

        match int status with
        | 401
        | 403 -> AuthenticationFailure message
        | 429 -> RateLimited message
        | code when code >= 500 -> ServerError message
        | code when code >= 400 -> InvalidRequest message
        | _ -> ProtocolError message

module private OpenAiStream =
    type ToolCallAccumulator =
        { Id: string
          Name: string
          Arguments: string }

    let private tryProperty (name: string) (element: JsonElement) =
        match element.TryGetProperty name with
        | true, value -> Some value
        | _ -> None

    let private tryStringValue (element: JsonElement) =
        if element.ValueKind = JsonValueKind.String then
            Some(element.GetString())
        else
            None

    let private tryString (name: string) (element: JsonElement) =
        tryProperty name element |> Option.bind tryStringValue

    let private tryInt (name: string) (element: JsonElement) =
        tryProperty name element
        |> Option.bind (fun value ->
            if value.ValueKind = JsonValueKind.Number then
                Some(value.GetInt32())
            else
                None)

    let private finishReasonOf (value: string) =
        match value with
        | "stop" -> FinishReason.Stop
        | "length" -> FinishReason.Length
        | "tool_calls" -> FinishReason.ToolCalls
        | "content_filter" -> FinishReason.ContentFilter
        | other -> FinishReason.Other other

    let private flushToolCalls (accumulators: Dictionary<int, ToolCallAccumulator>) (onEvent: StreamEvent -> unit) =
        for index in accumulators.Keys |> Seq.sort do
            let accumulator = accumulators[index]

            onEvent (
                ToolCallCompleted
                    { Id = accumulator.Id
                      Name = accumulator.Name
                      Arguments = accumulator.Arguments }
            )

        accumulators.Clear()

    let private applyToolCall
        (accumulators: Dictionary<int, ToolCallAccumulator>)
        (onEvent: StreamEvent -> unit)
        (call: JsonElement)
        =
        let index = defaultArg (tryInt "index" call) 0

        let existing =
            match accumulators.TryGetValue index with
            | true, value -> Some value
            | _ -> None

        let orExisting (pick: ToolCallAccumulator -> string) incoming =
            match incoming with
            | Some value -> value
            | None -> defaultArg (Option.map pick existing) ""

        let functionPart = tryProperty "function" call
        let id = orExisting (fun value -> value.Id) (tryString "id" call)

        let name =
            orExisting (fun value -> value.Name) (functionPart |> Option.bind (tryString "name"))

        let argumentsDelta = functionPart |> Option.bind (tryString "arguments")

        let arguments =
            (defaultArg (Option.map (fun value -> value.Arguments) existing) "")
            + defaultArg argumentsDelta ""

        let accumulator =
            { Id = id
              Name = name
              Arguments = arguments }

        accumulators[index] <- accumulator

        match existing with
        | None ->
            onEvent (
                ToolCallStarted
                    { Id = accumulator.Id
                      Name = accumulator.Name }
            )
        | Some _ -> ()

        match argumentsDelta with
        | Some delta when delta <> "" ->
            onEvent (
                ToolCallArgumentsDelta
                    { Id = accumulator.Id
                      ArgumentsDelta = delta }
            )
        | _ -> ()

    let apply
        (accumulators: Dictionary<int, ToolCallAccumulator>)
        (onEvent: StreamEvent -> unit)
        (data: string)
        : Result<bool, AiError> =
        try
            use document = JsonDocument.Parse data
            let root = document.RootElement

            let errorMessage =
                match tryProperty "error" root with
                | Some error when error.ValueKind = JsonValueKind.String -> Some(error.GetString())
                | Some error when error.ValueKind = JsonValueKind.Object -> tryString "message" error
                | _ -> None

            match errorMessage with
            | Some message -> Error(ServerError message)
            | None ->
                match tryProperty "usage" root with
                | Some usage when usage.ValueKind = JsonValueKind.Object ->
                    onEvent (
                        UsageReported
                            { InputTokens = defaultArg (tryInt "prompt_tokens" usage) 0
                              OutputTokens = defaultArg (tryInt "completion_tokens" usage) 0 }
                    )
                | _ -> ()

                let mutable completed = false

                match tryProperty "choices" root with
                | Some choices when choices.ValueKind = JsonValueKind.Array ->
                    for choice in choices.EnumerateArray() do
                        if defaultArg (tryInt "index" choice) 0 = 0 then
                            let delta = tryProperty "delta" choice

                            match delta |> Option.bind (tryString "content") with
                            | Some text when text <> "" -> onEvent (TextDelta text)
                            | _ -> ()

                            match delta |> Option.bind (tryProperty "tool_calls") with
                            | Some calls when calls.ValueKind = JsonValueKind.Array ->
                                for call in calls.EnumerateArray() do
                                    applyToolCall accumulators onEvent call
                            | _ -> ()

                            match tryProperty "finish_reason" choice |> Option.bind tryStringValue with
                            | Some reason ->
                                flushToolCalls accumulators onEvent
                                onEvent (MessageCompleted(finishReasonOf reason))
                                completed <- true
                            | None -> ()
                | _ -> ()

                Ok completed
        with :? JsonException as ex ->
            Error(ProtocolError(sprintf "Invalid stream chunk: %s" ex.Message))

type OpenAiCompatibleConfig =
    { BaseUrl: string
      ApiKey: string option
      MaxAttempts: int
      RetryDelay: TimeSpan
      ThinkingEnabled: bool option }

module OpenAiCompatibleConfig =
    let defaults =
        { BaseUrl = "https://api.openai.com/v1"
          ApiKey = None
          MaxAttempts = 3
          RetryDelay = TimeSpan.FromMilliseconds 500.0
          ThinkingEnabled = None }

type OpenAiCompatibleProvider(config: OpenAiCompatibleConfig) =
    let endpoint =
        match Uri.TryCreate(sprintf "%s/chat/completions" (config.BaseUrl.TrimEnd '/'), UriKind.Absolute) with
        | true, uri when uri.Scheme = Uri.UriSchemeHttp || uri.Scheme = Uri.UriSchemeHttps -> uri
        | _ -> invalidArg "config" (sprintf "BaseUrl must be an absolute http(s) URL: '%s'." config.BaseUrl)

    do
        if config.MaxAttempts < 1 then
            invalidArg "config" "MaxAttempts must be at least 1."

    do
        if config.RetryDelay < TimeSpan.Zero then
            invalidArg "config" "RetryDelay must not be negative."

    let http = new HttpClient()

    let backoffDelay (attempt: int) =
        TimeSpan.FromMilliseconds(config.RetryDelay.TotalMilliseconds * pown 2.0 (attempt - 1))

    let rec sendWithRetry
        (body: string)
        (attempt: int)
        (ct: CancellationToken)
        : Task<Result<HttpResponseMessage, AiError>> =
        task {
            try
                use httpRequest = new HttpRequestMessage(HttpMethod.Post, endpoint)
                httpRequest.Content <- new StringContent(body, Encoding.UTF8, "application/json")

                match config.ApiKey with
                | Some key when key <> "" ->
                    httpRequest.Headers.Authorization <- AuthenticationHeaderValue("Bearer", key)
                | _ -> ()

                let! response = http.SendAsync(httpRequest, HttpCompletionOption.ResponseHeadersRead, ct)

                if response.IsSuccessStatusCode then
                    return Ok response
                else
                    let status = response.StatusCode
                    let! errorBody = response.Content.ReadAsStringAsync ct
                    response.Dispose()
                    let error = OpenAiErrors.ofStatus status errorBody

                    if AiError.isTransient error && attempt < config.MaxAttempts then
                        do! Task.Delay(backoffDelay attempt, ct)
                        return! sendWithRetry body (attempt + 1) ct
                    else
                        return Error error
            with
            | :? OperationCanceledException when not ct.IsCancellationRequested ->
                if attempt < config.MaxAttempts then
                    do! Task.Delay(backoffDelay attempt, ct)
                    return! sendWithRetry body (attempt + 1) ct
                else
                    return Error(NetworkError "The request timed out.")
            | :? HttpRequestException as ex ->
                if attempt < config.MaxAttempts then
                    do! Task.Delay(backoffDelay attempt, ct)
                    return! sendWithRetry body (attempt + 1) ct
                else
                    return Error(NetworkError ex.Message)
        }

    let streamResponse (message: HttpResponseMessage) (onEvent: StreamEvent -> unit) (ct: CancellationToken) =
        task {
            use response = message
            let! stream = response.Content.ReadAsStreamAsync ct
            use reader = new StreamReader(stream)
            let accumulators = Dictionary<int, OpenAiStream.ToolCallAccumulator>()
            let mutable sseState = Sse.initial
            let mutable reading = true
            let mutable failure: AiError option = None
            let mutable completed = false

            while reading && failure.IsNone do
                let! line = reader.ReadLineAsync ct

                if isNull line then
                    reading <- false
                else
                    let nextState, sseEvent = Sse.feed line sseState
                    sseState <- nextState

                    match sseEvent with
                    | None -> ()
                    | Some event when event.Data = "[DONE]" -> reading <- false
                    | Some event ->
                        match OpenAiStream.apply accumulators onEvent event.Data with
                        | Ok sawCompletion -> completed <- completed || sawCompletion
                        | Error error -> failure <- Some error

            match failure with
            | Some error -> onEvent (Failed error)
            | None when completed -> ()
            | None -> onEvent (Failed(ProtocolError "The stream ended without a finish reason."))
        }

    interface IAiProvider with
        member _.Info =
            { Id = "openai-compatible"
              DisplayName = "OpenAI-compatible"
              BaseUrl = Some config.BaseUrl
              SupportsStreaming = true
              SupportsTools = true }

        member _.StreamChat(request, onEvent, ct) =
            task {
                try
                    match OpenAiPayload.requestBody request with
                    | Error error -> onEvent (Failed error)
                    | Ok body ->
                        let body =
                            match config.ThinkingEnabled with
                            | None -> body
                            | Some enabled ->
                                let node = JsonNode.Parse body
                                let thinking = JsonObject()
                                thinking["type"] <- JsonValue.Create(if enabled then "enabled" else "disabled")
                                node["thinking"] <- thinking
                                node.ToJsonString()

                        let! result = sendWithRetry body 1 ct

                        match result with
                        | Ok response -> do! streamResponse response onEvent ct
                        | Error error -> onEvent (Failed error)
                with
                | :? IOException as ex -> onEvent (Failed(NetworkError ex.Message))
                | :? HttpRequestException as ex -> onEvent (Failed(NetworkError ex.Message))
            }

    interface IDisposable with
        member _.Dispose() = http.Dispose()
