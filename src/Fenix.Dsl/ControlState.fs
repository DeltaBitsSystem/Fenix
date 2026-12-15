namespace Fenix.Dsl

open System.Collections.Generic

[<Sealed>]
type ControlStateStore() =
    let entries = Dictionary<string, obj>()
    let gate = obj ()

    member _.Count = lock gate (fun () -> entries.Count)

    member _.Contains(key: string) =
        lock gate (fun () -> entries.ContainsKey key)

    member _.GetOrCreate<'T when 'T: not struct>(key: string, factory: unit -> 'T) : 'T =
        lock gate (fun () ->
            match entries.TryGetValue key with
            | true, (:? 'T as existing) -> existing
            | _ ->
                let created = factory ()
                entries.[key] <- box created
                created)

    member _.TryGet<'T when 'T: not struct>(key: string) : 'T option =
        lock gate (fun () ->
            match entries.TryGetValue key with
            | true, (:? 'T as existing) -> Some existing
            | _ -> None)

    /// Called after view state in the store changed, so the runtime rebuilds the view. The Elmish
    /// runtime sets it; a store outside a running app leaves it a no-op.
    member val Changed: unit -> unit = ignore with get, set

    member _.Remove(key: string) =
        lock gate (fun () -> entries.Remove key |> ignore)

    member _.Retain(live: HashSet<string>) =
        lock gate (fun () ->
            let stale =
                entries.Keys |> Seq.filter (fun key -> not (live.Contains key)) |> Seq.toArray

            for key in stale do
                entries.Remove key |> ignore)

[<Sealed>]
type StateCell(fallbackKey: string) =
    let mutable store = ControlStateStore()
    let mutable key = fallbackKey

    member _.Key = key

    member _.Bind(owner: ControlStateStore, resolvedKey: string) =
        store <- owner
        key <- resolvedKey

    member _.GetOrCreate<'T when 'T: not struct>(factory: unit -> 'T) : 'T = store.GetOrCreate(key, factory)

    /// Asks the runtime to rebuild the view after this cell's state changed.
    member _.NotifyChanged() = store.Changed()

type StateBinder =
    { Bind: ControlStateStore -> string -> unit }

/// Builds an element from the state store when keys are resolved, before layout. This is how a
/// view keeps state of its own (an expander's open flag) without a message in the app model.
type DeferredBuilder =
    { Build: ControlStateStore -> string -> Element }

module ControlState =
    let bindOf (cell: StateCell) =
        box { Bind = fun store key -> cell.Bind(store, key) }

    let attach (cell: StateCell) (element: Element) =
        { element with
            Extra = element.Extra.Add(ElementKeys.StateBinder, bindOf cell) }

    let private needsIdentity (element: Element) =
        element.OnFocus.IsSome || element.Extra.ContainsKey ElementKeys.StateBinder

    let resolve (store: ControlStateStore) (root: Element) : Element =
        let live = HashSet<string>()

        let rec assign path (element: Element) =
            let suffix = String.concat "." (List.map string path)

            let key =
                match element.Key with
                | Some _ -> element.Key
                | None when element.OnFocus.IsSome -> Some("focus." + suffix)
                | None when needsIdentity element -> Some("node." + suffix)
                | None -> None

            match element.Extra.TryFind ElementKeys.Deferred with
            | Some(:? DeferredBuilder as deferred) ->
                // The built element takes the deferred one's place and path; the state stays under
                // the deferred key, so it survives while the element stays in the tree.
                let stateKey = element.Key |> Option.defaultValue ("state." + suffix)
                live.Add stateKey |> ignore
                assign path (deferred.Build store stateKey)
            | _ ->

                match element.Extra.TryFind ElementKeys.StateBinder, key with
                | Some(:? StateBinder as binder), Some resolved ->
                    live.Add resolved |> ignore
                    binder.Bind store resolved
                | _ -> ()

                { element with
                    Key = key
                    Children =
                        element.Children
                        |> List.mapi (fun index child -> assign (path @ [ index ]) child) }

        let resolved = assign [] root
        store.Retain live
        resolved

/// A value the view keeps for itself between renders, such as whether a panel is open or which
/// tab of a card is shown. It lives in the runtime's state store under the element's key (or its
/// position in the tree), is dropped when the element leaves the tree, and never passes through
/// the app's update: use the model for anything another part of the app must see.
[<Sealed>]
type ViewState<'T>(initial: 'T) =
    member val Value = initial with get, set

module Stateful =
    let private build (key: string option) (initial: 'T) (view: 'T -> ('T -> unit) -> Element) : Element =
        let deferred =
            { Build =
                fun store stateKey ->
                    let slot = store.GetOrCreate(stateKey, fun () -> ViewState<'T>(initial))

                    let set value =
                        if not (Unchecked.equals slot.Value value) then
                            slot.Value <- value
                            store.Changed()

                    view slot.Value set }

        { Element.Default with
            Key = key
            Extra = Element.Default.Extra.Add(ElementKeys.Deferred, box deferred) }

    /// View state keyed by the element's position in the tree. Moving the element to another
    /// position starts it again from `initial`; use `keyed` when siblings are added or reordered.
    let create (initial: 'T) (view: 'T -> ('T -> unit) -> Element) : Element = build None initial view

    /// View state under an explicit key, stable when the element moves.
    let keyed (key: string) (initial: 'T) (view: 'T -> ('T -> unit) -> Element) : Element =
        build (Some key) initial view
