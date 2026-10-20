namespace Fenix.Elmish

open Fenix.Dsl

module Focus =
    type State = { FocusedKey: string option }

    type Action =
        | Left of Element
        | Entered of Element

    let initial = { FocusedKey = None }

    let apply action =
        match action with
        | Left element -> element.OnBlur |> Option.iter (fun handler -> handler ())
        | Entered element -> element.OnFocus |> Option.iter (fun handler -> handler ())

    let blur (find: string -> Element option) (state: State) : State * Action list =
        match state.FocusedKey with
        | Some key ->
            let actions =
                find key
                |> Option.map (fun element -> [ Left element ])
                |> Option.defaultValue []

            { FocusedKey = None }, actions
        | None -> state, []

    let focus (find: string -> Element option) (target: Element) (state: State) : State * Action list =
        let alreadyFocused =
            match target.Key, state.FocusedKey with
            | Some targetKey, Some focusedKey -> targetKey = focusedKey
            | _ -> false

        if alreadyFocused then
            state, []
        else
            let cleared, actions = blur find state
            { cleared with FocusedKey = target.Key }, actions @ [ Entered target ]
