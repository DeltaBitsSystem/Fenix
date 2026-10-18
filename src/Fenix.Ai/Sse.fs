module Fenix.Ai.Sse

open System.Collections.Generic

type Event = { Event: string option; Data: string }

type State =
    { EventName: string option
      DataLines: string list }

let initial = { EventName = None; DataLines = [] }

let private parseField (line: string) =
    let colon = line.IndexOf ':'

    if colon < 0 then
        line, ""
    else
        let field = line.Substring(0, colon)
        let value = line.Substring(colon + 1)

        let value =
            if value.StartsWith(" ", System.StringComparison.Ordinal) then
                value.Substring 1
            else
                value

        field, value

let feed (line: string) (state: State) : State * Event option =
    match line with
    | "" ->
        match state.DataLines with
        | [] -> initial, None
        | dataLines ->
            { EventName = None; DataLines = [] },
            Some
                { Event = state.EventName
                  Data = String.concat "\n" (List.rev dataLines) }
    | value when value.StartsWith(":", System.StringComparison.Ordinal) -> state, None
    | value ->
        match parseField value with
        | "event", eventName ->
            { state with
                EventName = Some eventName },
            None
        | "data", data ->
            { state with
                DataLines = data :: state.DataLines },
            None
        | _ -> state, None

let parse (lines: seq<string>) : Event list =
    let mutable state = initial
    let events = ResizeArray<Event>()

    for line in lines do
        let nextState, event = feed line state
        state <- nextState

        match event with
        | Some value -> events.Add value
        | None -> ()

    List.ofSeq events
