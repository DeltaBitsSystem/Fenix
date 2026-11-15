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

module private AnthropicPayload =
    let private textBlock (text: string) =
        let block = JsonObject()
        block["type"] <- JsonValue.Create "text"
        block["text"] <- JsonValue.Create text
        block

    let private inputNode (arguments: string) =
        if String.IsNullOrWhiteSpace arguments then
            JsonObject() :> JsonNode
        else
            match JsonNode.Parse arguments with
            | null -> JsonObject() :> JsonNode
            | node -> node

    let private toolUseBlock (call: ToolCall) =
        let block = JsonObject()
        block["type"] <- JsonValue.Create "tool_use"
        block["id"] <- JsonValue.Create call.Id
        block["name"] <- JsonValue.Create call.Name
        block["input"] <- inputNode call.Arguments
        block

    let private toolResultBlock (result: ToolResult) =
        let block = JsonObject()
        block["type"] <- JsonValue.Create "tool_result"
        block["tool_use_id"] <- JsonValue.Create result.ToolCallId
        block["content"] <- JsonValue.Create result.Content
        block["is_error"] <- JsonValue.Create result.IsError
        block

    let private contentBlock part =
        match part with
        | TextContent text -> textBlock text
        | ToolCallContent call -> toolUseBlock call
        | ToolResultContent result -> toolResultBlock result

    let private roleName role =
        match role with
        | Role.Assistant -> "assistant"
        | Role.System
        | Role.User
        | Role.Tool -> "user"

    let requestBody (maxTokens: int) (request: ChatRequest) : Result<string, AiError> =
        try
            let body = JsonObject()
            body["model"] <- JsonValue.Create request.Model
            body["max_tokens"] <- JsonValue.Create(defaultArg request.MaxTokens maxTokens)
            body["stream"] <- JsonValue.Create true

            let systemText =
                request.Messages
                |> List.choose (fun message ->
                    if message.Role = Role.System then
                        Some(ChatMessage.text message)
                    else
                        None)
                |> String.concat "\n\n"

            if systemText <> "" then
                body["system"] <- JsonValue.Create systemText

            let messages = JsonArray()

            for message in request.Messages do
                if message.Role <> Role.System then
                    let blocks = JsonArray()

                    for part in message.Content do
                        blocks.Add(contentBlock part)

                    if blocks.Count > 0 then
                        let entry = JsonObject()
                        entry["role"] <- JsonValue.Create(roleName message.Role)
                        entry["content"] <- blocks
                        messages.Add entry

            body["messages"] <- messages

            if not request.Tools.IsEmpty then
                let tools = JsonArray()

                for tool in request.Tools do
                    match JsonNode.Parse tool.ParametersSchema with
                    | null -> raise (JsonException "A tool parameters schema must be a JSON value.")
                    | schema ->
                        let entry = JsonObject()
                        entry["name"] <- JsonValue.Create tool.Name
                        entry["description"] <- JsonValue.Create tool.Description
                        entry["input_schema"] <- schema
                        tools.Add entry

                body["tools"] <- tools

            match request.Temperature with
            | Some value -> body["temperature"] <- JsonValue.Create value
            | None -> ()

            Ok(body.ToJsonString())
        with :? JsonException as ex ->
            Error(InvalidRequest(sprintf "Invalid JSON payload: %s" ex.Message))

module private AnthropicErrors =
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

module private AnthropicStream =
    type ToolBlock =
        { Id: string
          Name: string
          Arguments: string }

    type State =
        { ToolBlocks: Dictionary<int, ToolBlock>
          mutable InputTokens: int }

    type Step = { Completed: bool; Stop: bool }

    let private idle = { Completed = false; Stop = false }
    let private completed = { Completed = true; Stop = false }
    let private stopped = { Completed = false; Stop = true }

    let createState () =
        { ToolBlocks = Dictionary<int, ToolBlock>()
          InputTokens = 0 }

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
        | "end_turn"
        | "stop_sequence" -> FinishReason.Stop
        | "max_tokens" -> FinishReason.Length
        | "tool_use" -> FinishReason.ToolCalls
        | "refusal" -> FinishReason.ContentFilter
        | other -> FinishReason.Other other

    let private errorOf (errorType: string) (message: string) =
        match errorType with
        | "authentication_error"
        | "permission_error" -> AuthenticationFailure message
        | "rate_limit_error" -> RateLimited message
        | "invalid_request_error"
        | "not_found_error"
        | "request_too_large" -> InvalidRequest message
        | "api_error"
        | "overloaded_error" -> ServerError message
        | _ -> ServerError message

    let private applyMessageStart state (root: JsonElement) =
        match tryProperty "message" root with
        | Some message ->
            match tryProperty "usage" message with
            | Some usage -> state.InputTokens <- defaultArg (tryInt "input_tokens" usage) 0
            | None -> ()

            Ok idle
        | None -> Error(ProtocolError "A message_start event is missing the message.")

    let private applyContentBlockStart state (onEvent: StreamEvent -> unit) (root: JsonElement) =
        match tryInt "index" root, tryProperty "content_block" root with
        | Some index, Some contentBlock ->
            match tryString "type" contentBlock with
            | Some "tool_use" ->
                match tryString "id" contentBlock, tryString "name" contentBlock with
                | Some id, Some name ->
                    state.ToolBlocks[index] <- { Id = id; Name = name; Arguments = "" }
                    onEvent (ToolCallStarted { Id = id; Name = name })
                    Ok idle
                | _ -> Error(ProtocolError "A tool_use block is missing an id or name.")
            | Some "text" ->
                match tryString "text" contentBlock with
                | Some text when text <> "" -> onEvent (TextDelta text)
                | _ -> ()

                Ok idle
            | _ -> Ok idle
        | _ -> Error(ProtocolError "A content_block_start event is missing an index or block.")

    let private applyContentBlockDelta state (onEvent: StreamEvent -> unit) (root: JsonElement) =
        match tryInt "index" root, tryProperty "delta" root with
        | Some index, Some delta ->
            match tryString "type" delta with
            | Some "text_delta" ->
                match tryString "text" delta with
                | Some text when text <> "" -> onEvent (TextDelta text)
                | _ -> ()

                Ok idle
            | Some "input_json_delta" ->
                match tryString "partial_json" delta, state.ToolBlocks.TryGetValue index with
                | Some partialJson, (true, block) ->
                    state.ToolBlocks[index] <-
                        { block with
                            Arguments = block.Arguments + partialJson }

                    if partialJson <> "" then
                        onEvent (
                            ToolCallArgumentsDelta
                                { Id = block.Id
                                  ArgumentsDelta = partialJson }
                        )

                    Ok idle
                | _ -> Ok idle
            | _ -> Ok idle
        | _ -> Error(ProtocolError "A content_block_delta event is missing an index or delta.")

    let private applyContentBlockStop state (onEvent: StreamEvent -> unit) (root: JsonElement) =
        match tryInt "index" root with
        | Some index ->
            match state.ToolBlocks.TryGetValue index with
            | true, block ->
                let arguments = if block.Arguments = "" then "{}" else block.Arguments

                state.ToolBlocks.Remove index |> ignore

                onEvent (
                    ToolCallCompleted
                        { Id = block.Id
                          Name = block.Name
                          Arguments = arguments }
                )
            | _ -> ()

            Ok idle
        | None -> Error(ProtocolError "A content_block_stop event is missing an index.")

    let private applyMessageDelta state (onEvent: StreamEvent -> unit) (root: JsonElement) =
        match tryProperty "delta" root with
        | Some delta ->
            match tryString "stop_reason" delta with
            | Some stopReason ->
                let outputTokens =
                    match tryProperty "usage" root with
                    | Some usage -> defaultArg (tryInt "output_tokens" usage) 0
                    | None -> 0

                onEvent (
                    UsageReported
                        { InputTokens = state.InputTokens
                          OutputTokens = outputTokens }
                )

                onEvent (MessageCompleted(finishReasonOf stopReason))
                Ok completed
            | None -> Error(ProtocolError "A message_delta event is missing a stop reason.")
        | None -> Error(ProtocolError "A message_delta event is missing the delta.")

    let private applyError (root: JsonElement) =
        match tryProperty "error" root with
        | Some error ->
            let message = defaultArg (tryString "message" error) "Anthropic returned an error."

            let errorType = defaultArg (tryString "type" error) ""
            Error(errorOf errorType message)
        | None -> Error(ProtocolError "An error event is missing the error object.")

    let apply state (onEvent: StreamEvent -> unit) (data: string) : Result<Step, AiError> =
        try
            use document = JsonDocument.Parse data
            let root = document.RootElement

            match tryString "type" root with
            | Some "message_start" -> applyMessageStart state root
            | Some "content_block_start" -> applyContentBlockStart state onEvent root
            | Some "content_block_delta" -> applyContentBlockDelta state onEvent root
            | Some "content_block_stop" -> applyContentBlockStop state onEvent root
            | Some "message_delta" -> applyMessageDelta state onEvent root
            | Some "message_stop" -> Ok stopped
            | Some "ping" -> Ok idle
            | Some "error" -> applyError root
            | Some _ -> Ok idle
            | None -> Error(ProtocolError "A stream event is missing a type.")
        with :? JsonException as ex ->
            Error(ProtocolError(sprintf "Invalid stream chunk: %s" ex.Message))

type AnthropicConfig =
    { BaseUrl: string
      ApiKey: string option
      MaxTokens: int
      MaxAttempts: int
      RetryDelay: TimeSpan }

module AnthropicConfig =
    let defaults =
        { BaseUrl = "https://api.anthropic.com"
          ApiKey = None
          MaxTokens = 4096
          MaxAttempts = 3
          RetryDelay = TimeSpan.FromMilliseconds 500.0 }

type AnthropicProvider(config: AnthropicConfig) =
    let endpoint =
        match Uri.TryCreate(sprintf "%s/v1/messages" (config.BaseUrl.TrimEnd '/'), UriKind.Absolute) with
        | true, uri when uri.Scheme = Uri.UriSchemeHttp || uri.Scheme = Uri.UriSchemeHttps -> uri
        | _ -> invalidArg "config" (sprintf "BaseUrl must be an absolute http(s) URL: '%s'." config.BaseUrl)

    do
        if config.MaxAttempts < 1 then
            invalidArg "config" "MaxAttempts must be at least 1."

    do
        if config.RetryDelay < TimeSpan.Zero then
            invalidArg "config" "RetryDelay must not be negative."

    do
        if config.MaxTokens < 1 then
            invalidArg "config" "MaxTokens must be at least 1."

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
                let content = new StringContent(body, Encoding.UTF8)
                content.Headers.ContentType <- MediaTypeHeaderValue("application/json")
                httpRequest.Content <- content

                match config.ApiKey with
                | Some key when key <> "" -> httpRequest.Headers.Add("x-api-key", key)
                | _ -> ()

                httpRequest.Headers.Add("anthropic-version", "2023-06-01")

                let! response = http.SendAsync(httpRequest, HttpCompletionOption.ResponseHeadersRead, ct)

                if response.IsSuccessStatusCode then
                    return Ok response
                else
                    let status = response.StatusCode
                    let! errorBody = response.Content.ReadAsStringAsync ct
                    response.Dispose()
                    let error = AnthropicErrors.ofStatus status errorBody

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
            let state = AnthropicStream.createState ()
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
                    | Some event ->
                        match AnthropicStream.apply state onEvent event.Data with
                        | Ok step ->
                            completed <- completed || step.Completed

                            if step.Stop then
                                reading <- false
                        | Error error -> failure <- Some error

            match failure with
            | Some error -> onEvent (Failed error)
            | None when completed -> ()
            | None -> onEvent (Failed(ProtocolError "The stream ended without a finish reason."))
        }

    interface IAiProvider with
        member _.Info =
            { Id = "anthropic"
              DisplayName = "Anthropic"
              BaseUrl = Some config.BaseUrl
              SupportsStreaming = true
              SupportsTools = true }

        member _.StreamChat(request, onEvent, ct) =
            task {
                try
                    match AnthropicPayload.requestBody config.MaxTokens request with
                    | Error error -> onEvent (Failed error)
                    | Ok body ->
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
