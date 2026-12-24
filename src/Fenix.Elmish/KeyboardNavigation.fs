namespace Fenix.Elmish

open Fenix.Dsl

module KeyboardNavigation =
    let private disabledKey = "controls.isEnabled"

    let isEnabled (element: Element) =
        match element.Extra.TryFind disabledKey with
        | Some(:? bool as enabled) -> enabled
        | _ -> true

    let withKeysIn (store: ControlStateStore) element = ControlState.resolve store element

    let collectFocusable (element: Element) : Element list =
        let result = ResizeArray<Element>()

        let rec walk (el: Element) =
            if el.OnFocus.IsSome && isEnabled el then
                result.Add el

            el.Children |> List.iter walk

        walk element
        List.ofSeq result

    let isTextField (element: Element) =
        element.OnTextChanged.IsSome || element.OnTextCommitted.IsSome

    /// The first enabled element in the tree that answers to the chord.
    let rec findShortcut (chord: KeyChord) (element: Element) : Element option =
        if element.Semantics.Hidden then
            None
        elif
            ElementExtra.tryGet<KeyChord> ElementKeys.Shortcut element = Some chord
            && isEnabled element
        then
            Some element
        else
            element.Children |> List.tryPick (findShortcut chord)

    let findNextFocusable (focusable: Element list) (currentKey: string option) (forward: bool) : Element option =
        if focusable.IsEmpty then
            None
        else
            let currentIndex =
                currentKey
                |> Option.bind (fun fk -> focusable |> List.tryFindIndex (fun el -> el.Key = Some fk))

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
