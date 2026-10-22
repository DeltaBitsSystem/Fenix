namespace Fenix.Ai

open System
open System.Collections.Generic
open System.IO
open System.Net.Http
open System.Net.Http.Headers
open System.Text
open System.Text.Json
open System.Text.Json.Nodes
open System.Threading
open System.Threading.Tasks

module ChatGptRequest =
    let unsupportedToolNames =
        set
            [ "file_search"
              "code_interpreter"
              "image_generation"
              "mcp"
              "tool_search"
              "computer"
              "computer_use"
              "computer_use_preview"
              "programmatic_tool_calling"
              "local_shell"
              "shell"
              "apply_patch" ]

    let private validateTools (tools: ToolDefinition list) =
        let names = HashSet<string>(StringComparer.Ordinal)

        tools
        |> List.tryPick (fun tool ->
            if String.IsNullOrWhiteSpace tool.Name then
                Some(InvalidConfiguration "Tool names must not be empty.")
            elif unsupportedToolNames.Contains tool.Name then
                Some(UnsupportedTool tool.Name)
            elif not (names.Add tool.Name) then
                Some(InvalidConfiguration(sprintf "Duplicate tool name '%s'." tool.Name))
            elif String.IsNullOrWhiteSpace tool.ParametersSchema then
                Some(InvalidConfiguration(sprintf "Tool '%s' has no parameters schema." tool.Name))
            else
                None)

    let private inputItem (message: ChatMessage) =
        match message.Role with
        | Role.System -> []
        | Role.User ->
            let item = JsonObject()
            item["role"] <- JsonValue.Create "user"
            item["content"] <- JsonValue.Create(ChatMessage.text message)
            [ item ]
        | Role.Assistant ->
            let text = ChatMessage.text message

            [ if text <> "" then
                  let item = JsonObject()
                  item["role"] <- JsonValue.Create "assistant"
                  item["content"] <- JsonValue.Create text
                  yield item

              for call in ChatMessage.toolCalls message do
                  let item = JsonObject()
                  item["type"] <- JsonValue.Create "function_call"
                  item["call_id"] <- JsonValue.Create call.Id
                  item["name"] <- JsonValue.Create call.Name
                  item["arguments"] <- JsonValue.Create call.Arguments
                  yield item ]
        | Role.Tool ->
            ChatMessage.toolResults message
            |> List.map (fun result ->
                let item = JsonObject()
                item["type"] <- JsonValue.Create "function_call_output"
                item["call_id"] <- JsonValue.Create result.ToolCallId

                item["output"] <-
                    JsonValue.Create(
                        if result.IsError then
                            "Error: " + result.Content
                        else
                            result.Content
                    )

                item)

    let build (request: ChatRequest) : Result<string, ChatGptError> =
        match validateTools request.Tools with
        | Some error -> Error error
        | None ->
            try
                let instructions =
                    request.Messages
                    |> List.filter (fun message -> message.Role = Role.System)
                    |> List.map ChatMessage.text
                    |> List.filter (fun text -> text <> "")
                    |> String.concat "\n\n"

                let body = JsonObject()
                body["model"] <- JsonValue.Create request.Model

                if instructions <> "" then
                    body["instructions"] <- JsonValue.Create instructions

                let input = JsonArray()

                for message in request.Messages do
                    for item in inputItem message do
                        input.Add item

                body["input"] <- input
                body["store"] <- JsonValue.Create false
                body["stream"] <- JsonValue.Create true

                if not request.Tools.IsEmpty then
                    let functions = JsonArray()

                    for tool in request.Tools do
                        let parameters = JsonNode.Parse tool.ParametersSchema

                        if isNull parameters then
                            raise (JsonException(sprintf "Tool '%s' has an empty parameters schema." tool.Name))

                        let functionObject = JsonObject()
                        functionObject["type"] <- JsonValue.Create "function"
                        functionObject["name"] <- JsonValue.Create tool.Name
                        functionObject["description"] <- JsonValue.Create tool.Description
                        functionObject["parameters"] <- parameters
                        functions.Add functionObject

                    let namespaceObject = JsonObject()
                    namespaceObject["type"] <- JsonValue.Create "namespace"
                    namespaceObject["name"] <- JsonValue.Create "fenix"
                    namespaceObject["description"] <- JsonValue.Create "Fenix local tools."
                    namespaceObject["tools"] <- functions

                    let tools = JsonArray()
                    tools.Add namespaceObject
                    body["tools"] <- tools
                    body["tool_choice"] <- JsonValue.Create "auto"

                Ok(body.ToJsonString())
            with :? JsonException as error ->
                Error(InvalidConfiguration(sprintf "Invalid tool parameters schema: %s" error.Message))

module ChatGptStream =
    type ToolCallState =
        { Id: string
          Name: string
          Arguments: string
          Started: bool
          Completed: bool }

    let private tryProperty (name: string) (element: JsonElement) =
        if element.ValueKind = JsonValueKind.Object then
            match element.TryGetProperty name with
            | true, value -> Some value
            | _ -> None
        else
            None

    let private tryString (name: string) (element: JsonElement) =
        match tryProperty name element with
        | Some value when value.ValueKind = JsonValueKind.String -> Some(value.GetString())
        | _ -> None

    let private tryInt (name: string) (element: JsonElement) =
        match tryProperty name element with
        | Some value when value.ValueKind = JsonValueKind.Number ->
            match value.TryGetInt32() with
            | true, number -> Some number
            | _ -> None
        | _ -> None

    let private usageOf (response: JsonElement) =
        match tryProperty "usage" response with
        | Some usage when usage.ValueKind = JsonValueKind.Object ->
            Some
                { InputTokens = defaultArg (tryInt "input_tokens" usage) 0
                  OutputTokens = defaultArg (tryInt "output_tokens" usage) 0 }
        | _ -> None

    let private errorOf (element: JsonElement) =
        match tryProperty "error" element with
        | Some error when error.ValueKind = JsonValueKind.Object ->
            Some(tryString "code" error, tryString "message" error)
        | Some error when error.ValueKind = JsonValueKind.String -> Some(None, Some(error.GetString()))
        | _ ->
            let code = tryString "code" element
            let message = tryString "message" element

            if code.IsSome || message.IsSome then
                Some(code, message)
            else
                None

    let private finishReason (response: JsonElement) (incomplete: bool) =
        if not incomplete then
            FinishReason.Stop
        else
            match tryProperty "incomplete_details" response with
            | Some details ->
                match tryString "reason" details with
                | Some "max_output_tokens" -> FinishReason.Length
                | Some "content_filter" -> FinishReason.ContentFilter
                | Some value -> FinishReason.Other value
                | None -> FinishReason.Other "incomplete"
            | None -> FinishReason.Other "incomplete"

    let private toolState
        (index: int)
        (item: JsonElement)
        (calls: Dictionary<int, ToolCallState>)
        (onEvent: StreamEvent -> unit)
        =
        let itemId =
            match tryString "call_id" item with
            | Some value -> value
            | None ->
                match tryString "id" item with
                | Some value -> value
                | None -> sprintf "call-%d" index

        let name = defaultArg (tryString "name" item) ""
        let arguments = defaultArg (tryString "arguments" item) ""

        let state =
            match calls.TryGetValue index with
            | true, existing ->
                { existing with
                    Id = if existing.Id = "" then itemId else existing.Id
                    Name = if existing.Name = "" then name else existing.Name
                    Arguments =
                        if arguments <> "" && arguments.Length > existing.Arguments.Length then
                            arguments
                        else
                            existing.Arguments }
            | _ ->
                { Id = itemId
                  Name = name
                  Arguments = arguments
                  Started = false
                  Completed = false }

        calls[index] <- state

        if not state.Started then
            onEvent (ToolCallStarted { Id = state.Id; Name = state.Name })

            calls[index] <- { state with Started = true }

        calls[index]

    let private findTool
        (index: int)
        (itemId: string option)
        (calls: Dictionary<int, ToolCallState>)
        (onEvent: StreamEvent -> unit)
        =
        match calls.TryGetValue index with
        | true, state -> state
        | _ ->
            let id = defaultArg itemId (sprintf "call-%d" index)

            let state =
                { Id = id
                  Name = ""
                  Arguments = ""
                  Started = false
                  Completed = false }

            calls[index] <- state

            onEvent (ToolCallStarted { Id = state.Id; Name = state.Name })

            calls[index] <- { state with Started = true }
            calls[index]

    let private flushToolCalls (calls: Dictionary<int, ToolCallState>) (onEvent: StreamEvent -> unit) =
        for index in calls.Keys |> Seq.sort |> Seq.toList do
            let state = calls[index]

            if not state.Completed then
                onEvent (
                    ToolCallCompleted
                        { Id = state.Id
                          Name = state.Name
                          Arguments = state.Arguments }
                )

                calls[index] <- { state with Completed = true }

    let apply
        (calls: Dictionary<int, ToolCallState>)
        (onEvent: StreamEvent -> unit)
        (data: string)
        : Result<bool, ChatGptError> =
        try
            use document = JsonDocument.Parse data
            let root = document.RootElement

            match tryString "type" root with
            | Some "response.output_text.delta" ->
                match tryString "delta" root with
                | Some delta when delta <> "" -> onEvent (TextDelta delta)
                | _ -> ()

                Ok false
            | Some "response.refusal.delta" ->
                match tryString "delta" root with
                | Some delta when delta <> "" -> onEvent (TextDelta delta)
                | _ -> ()

                Ok false
            | Some "response.output_item.added" ->
                match tryProperty "item" root with
                | Some item when tryString "type" item = Some "function_call" ->
                    let index = defaultArg (tryInt "output_index" root) 0
                    let state = toolState index item calls onEvent

                    if state.Arguments <> "" then
                        onEvent (
                            ToolCallArgumentsDelta
                                { Id = state.Id
                                  ArgumentsDelta = state.Arguments }
                        )
                | _ -> ()

                Ok false
            | Some "response.function_call_arguments.delta" ->
                let index = defaultArg (tryInt "output_index" root) 0
                let itemId = tryString "item_id" root
                let state = findTool index itemId calls onEvent
                let delta = defaultArg (tryString "delta" root) ""

                let updated =
                    { state with
                        Arguments = state.Arguments + delta }

                calls[index] <- updated

                if delta <> "" then
                    onEvent (
                        ToolCallArgumentsDelta
                            { Id = updated.Id
                              ArgumentsDelta = delta }
                    )

                Ok false
            | Some "response.function_call_arguments.done" ->
                let index = defaultArg (tryInt "output_index" root) 0
                let itemId = tryString "item_id" root
                let state = findTool index itemId calls onEvent

                let arguments =
                    match tryString "arguments" root with
                    | Some value -> value
                    | None -> state.Arguments

                calls[index] <- { state with Arguments = arguments }
                Ok false
            | Some "response.output_item.done" ->
                match tryProperty "item" root with
                | Some item when tryString "type" item = Some "function_call" ->
                    let index = defaultArg (tryInt "output_index" root) 0
                    let state = toolState index item calls onEvent

                    let arguments =
                        match tryString "arguments" item with
                        | Some value -> value
                        | None -> state.Arguments

                    let updated = { state with Arguments = arguments }
                    calls[index] <- updated

                    if not updated.Completed then
                        onEvent (
                            ToolCallCompleted
                                { Id = updated.Id
                                  Name = updated.Name
                                  Arguments = updated.Arguments }
                        )

                        calls[index] <- { updated with Completed = true }
                | _ -> ()

                Ok false
            | Some "response.completed" ->
                let response =
                    match tryProperty "response" root with
                    | Some value -> value
                    | None -> root

                let hadCalls = calls.Count > 0
                flushToolCalls calls onEvent

                match usageOf response with
                | Some usage -> onEvent (UsageReported usage)
                | None -> ()

                onEvent (
                    MessageCompleted(
                        if hadCalls then
                            FinishReason.ToolCalls
                        else
                            FinishReason.Stop
                    )
                )

                Ok true
            | Some "response.incomplete" ->
                let response =
                    match tryProperty "response" root with
                    | Some value -> value
                    | None -> root

                flushToolCalls calls onEvent

                match usageOf response with
                | Some usage -> onEvent (UsageReported usage)
                | None -> ()

                onEvent (MessageCompleted(finishReason response true))
                Ok true
            | Some "response.failed" ->
                let response =
                    match tryProperty "response" root with
                    | Some value -> value
                    | None -> root

                match errorOf response with
                | Some(code, description) -> Error(ChatGptError.ofCodeValue code description)
                | None -> Error(ProtocolFailure "The response failed without an error object.")
            | Some "error" ->
                match errorOf root with
                | Some(code, description) -> Error(ChatGptError.ofCodeValue code description)
                | None -> Error(ProtocolFailure "The stream reported an error without details.")
            | _ -> Ok false
        with :? JsonException as error ->
            Error(ProtocolFailure(sprintf "Invalid stream chunk: %s" error.Message))

type ChatGptProviderConfig =
    { Session: ChatGptSession
      Auth: ChatGptAuthClient
      MaxAttempts: int
      RetryDelay: TimeSpan
      OnSessionChanged: ChatGptSession -> unit }

module ChatGptProviderConfig =
    let create (auth: ChatGptAuthClient) (session: ChatGptSession) =
        { Session = session
          Auth = auth
          MaxAttempts = 3
          RetryDelay = TimeSpan.FromMilliseconds 500.0
          OnSessionChanged = ignore }

type ChatGptProvider(config: ChatGptProviderConfig) =
    do
        if config.MaxAttempts < 1 then
            invalidArg "config" "MaxAttempts must be at least 1."

    do
        if config.RetryDelay < TimeSpan.Zero then
            invalidArg "config" "RetryDelay must not be negative."

    let http = new HttpClient()
    let gate = obj ()
    let mutable session = config.Session

    let currentSession () = lock gate (fun () -> session)

    let updateSession (value: ChatGptSession) =
        lock gate (fun () -> session <- value)
        config.OnSessionChanged value

    let endpoint = config.Auth.Configuration.ResponsesEndpoint

    let backoffDelay (attempt: int) =
        TimeSpan.FromMilliseconds(config.RetryDelay.TotalMilliseconds * pown 2.0 (attempt - 1))

    let rec sendWithRetry
        (body: string)
        (activeSession: ChatGptSession)
        (attempt: int)
        (ct: CancellationToken)
        : Task<Result<HttpResponseMessage, ChatGptError>> =
        task {
            try
                use request = new HttpRequestMessage(HttpMethod.Post, endpoint)

                request.Headers.Authorization <- AuthenticationHeaderValue("Bearer", activeSession.Tokens.AccessToken)

                request.Content <- new StringContent(body, Encoding.UTF8, "application/json")
                let! response = http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct)

                if response.IsSuccessStatusCode then
                    return Ok response
                else
                    let status = int response.StatusCode
                    let! errorBody = response.Content.ReadAsStringAsync ct
                    response.Dispose()
                    let error = ChatGptError.ofResponse status errorBody

                    if ChatGptError.isTransient error && attempt < config.MaxAttempts then
                        do! Task.Delay(backoffDelay attempt, ct)
                        return! sendWithRetry body activeSession (attempt + 1) ct
                    else
                        return Error error
            with
            | :? OperationCanceledException when not ct.IsCancellationRequested ->
                if attempt < config.MaxAttempts then
                    do! Task.Delay(backoffDelay attempt, ct)
                    return! sendWithRetry body activeSession (attempt + 1) ct
                else
                    return Error(NetworkFailure "The request timed out.")
            | :? HttpRequestException as error ->
                if attempt < config.MaxAttempts then
                    do! Task.Delay(backoffDelay attempt, ct)
                    return! sendWithRetry body activeSession (attempt + 1) ct
                else
                    return Error(NetworkFailure error.Message)
        }

    let streamResponse (message: HttpResponseMessage) (onEvent: StreamEvent -> unit) (ct: CancellationToken) =
        task {
            use response = message
            let! stream = response.Content.ReadAsStreamAsync ct
            use reader = new StreamReader(stream)
            let calls = Dictionary<int, ChatGptStream.ToolCallState>()
            let mutable sseState = Sse.initial
            let mutable reading = true
            let mutable failure: ChatGptError option = None
            let mutable terminal = false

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
                        match ChatGptStream.apply calls onEvent event.Data with
                        | Ok sawTerminal ->
                            terminal <- terminal || sawTerminal

                            if sawTerminal then
                                reading <- false
                        | Error error -> failure <- Some error

            match failure with
            | Some error -> onEvent (Failed(ChatGptError.toAiError error))
            | None when terminal -> ()
            | None -> onEvent (Failed(ProtocolError "The stream ended without a response.completed event."))
        }

    let prepareSession (ct: CancellationToken) =
        task {
            let active = currentSession ()
            let! result = config.Auth.EnsureFreshAsync(active, ct)

            match result with
            | Error error -> return Error error
            | Ok refreshed ->
                updateSession refreshed
                return Ok refreshed
        }

    interface IAiProvider with
        member _.Info =
            { Id = "chatgpt-plan"
              DisplayName = "ChatGPT plan"
              BaseUrl = Some(endpoint.GetLeftPart(UriPartial.Authority))
              SupportsStreaming = true
              SupportsTools = true }

        member _.StreamChat(request, onEvent, ct) =
            task {
                match ChatGptRequest.build request with
                | Error error -> onEvent (Failed(ChatGptError.toAiError error))
                | Ok body ->
                    let! prepared = prepareSession ct

                    match prepared with
                    | Error error -> onEvent (Failed(ChatGptError.toAiError error))
                    | Ok activeSession ->
                        let! result = sendWithRetry body activeSession 1 ct

                        match result with
                        | Error error -> onEvent (Failed(ChatGptError.toAiError error))
                        | Ok response ->
                            try
                                do! streamResponse response onEvent ct
                            with
                            | :? OperationCanceledException when ct.IsCancellationRequested ->
                                return raise (OperationCanceledException ct)
                            | :? IOException as error -> onEvent (Failed(NetworkError error.Message))
                            | :? HttpRequestException as error -> onEvent (Failed(NetworkError error.Message))
            }
