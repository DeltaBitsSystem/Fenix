namespace Fenix.Elmish

open Fenix.Dsl

module KeyboardNavigation =
    let collectFocusable (element: Element) : Element list =
        let mutable result = []
        let rec walk (el: Element) =
            if el.OnFocus.IsSome then
                result <- result @ [el]
            el.Children |> List.iter walk
        walk element
        result

    let findNextFocusable (focusable: Element list) (currentKey: string option) (forward: bool) : Element option =
        if focusable.IsEmpty then None
        else
            let currentIndex =
                currentKey |> Option.bind (fun fk ->
                    focusable |> List.tryFindIndex (fun el -> el.Key = Some fk))
            let nextIndex =
                if forward then
                    match currentIndex with
                    | Some i -> (i + 1) % focusable.Length
                    | None -> 0
                else
                    match currentIndex with
                    | Some i -> (i - 1 + focusable.Length) % focusable.Length
                    | None -> focusable.Length - 1
            Some focusable.[nextIndex]
