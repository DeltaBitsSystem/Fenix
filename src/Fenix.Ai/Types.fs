namespace Fenix.Ai

type Role =
    | System
    | User
    | Assistant
    | Tool

type ToolCall =
    { Id: string
      Name: string
      Arguments: string }

type ToolResult =
    { ToolCallId: string
      Content: string
      IsError: bool }

type ContentPart =
    | TextContent of string
    | ToolCallContent of ToolCall
    | ToolResultContent of ToolResult

type ChatMessage =
    { Role: Role
      Content: ContentPart list }

module ChatMessage =
    let system text =
        { Role = Role.System
          Content = [ TextContent text ] }

    let user text =
        { Role = Role.User
          Content = [ TextContent text ] }

    let assistant text =
        { Role = Role.Assistant
          Content = [ TextContent text ] }

    let assistantToolCalls toolCalls =
        { Role = Role.Assistant
          Content = toolCalls |> List.map ToolCallContent }

    let toolResult callId content isError =
        { Role = Role.Tool
          Content =
            [ ToolResultContent
                  { ToolCallId = callId
                    Content = content
                    IsError = isError } ] }

    let text (message: ChatMessage) =
        message.Content
        |> List.choose (function
            | TextContent value -> Some value
            | _ -> None)
        |> String.concat "\n"

    let toolCalls (message: ChatMessage) =
        message.Content
        |> List.choose (function
            | ToolCallContent call -> Some call
            | _ -> None)

    let toolResults (message: ChatMessage) =
        message.Content
        |> List.choose (function
            | ToolResultContent result -> Some result
            | _ -> None)

type ToolDefinition =
    { Name: string
      Description: string
      ParametersSchema: string }

type Usage = { InputTokens: int; OutputTokens: int }

type FinishReason =
    | Stop
    | Length
    | ToolCalls
    | ContentFilter
    | Other of string

type AiError =
    | AuthenticationFailure of string
    | RateLimited of string
    | InvalidRequest of string
    | ServerError of string
    | NetworkError of string
    | ProtocolError of string
    | ProviderFailure of provider: string * code: string * message: string

module AiError =
    let message error =
        match error with
        | AuthenticationFailure value -> value
        | RateLimited value -> value
        | InvalidRequest value -> value
        | ServerError value -> value
        | NetworkError value -> value
        | ProtocolError value -> value
        | ProviderFailure(_, _, value) -> value

    let isTransient error =
        match error with
        | RateLimited _
        | ServerError _
        | NetworkError _ -> true
        | ProviderFailure(_, code, _) ->
            code = "subscription_sharing_usage_unavailable"
            || code = "subscription_sharing_user_unavailable"
        | AuthenticationFailure _
        | InvalidRequest _
        | ProtocolError _ -> false

type ToolCallStart = { Id: string; Name: string }

type ToolCallDelta = { Id: string; ArgumentsDelta: string }

type StreamEvent =
    | TextDelta of string
    | ToolCallStarted of ToolCallStart
    | ToolCallArgumentsDelta of ToolCallDelta
    | ToolCallCompleted of ToolCall
    | UsageReported of Usage
    | MessageCompleted of FinishReason
    | Failed of AiError

type ProviderInfo =
    { Id: string
      DisplayName: string
      BaseUrl: string option
      SupportsStreaming: bool
      SupportsTools: bool }

type ChatRequest =
    { Model: string
      Messages: ChatMessage list
      Tools: ToolDefinition list
      Temperature: float option
      MaxTokens: int option }

module ChatRequest =
    let create model messages =
        { Model = model
          Messages = messages
          Tools = []
          Temperature = None
          MaxTokens = None }
