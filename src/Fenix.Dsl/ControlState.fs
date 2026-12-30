namespace Fenix.Dsl

open System.Collections.Generic
open Fenix.Core

/// Rewrites children without copying what stays the same, so a pass over the tree that changes
/// nothing allocates nothing and returns the tree it was given.
[<RequireQualifiedAccess>]
module ElementChildren =
    let private copyUntil (index: int) (children: Element list) =
        let copy = ResizeArray<Element>()
        let mutable rest = children

        for _ in 1..index do
            copy.Add rest.Head
            rest <- rest.Tail

        copy

    let inline private rewrite ([<InlineIfLambda>] change: int -> Element -> Element) (children: Element list) =
        let mutable changed: ResizeArray<Element> | null = null
        let mutable rest = children
        let mutable index = 0

        while not rest.IsEmpty do
            let next = change index rest.Head

            match changed with
            | null ->
                if not (obj.ReferenceEquals(rest.Head, next)) then
                    let copy = copyUntil index children
                    copy.Add next
                    changed <- copy
            | copy -> copy.Add next

            rest <- rest.Tail
            index <- index + 1

        match changed with
        | null -> children
        | copy -> List.ofSeq copy

    let mapi (change: int -> Element -> Element) (children: Element list) : Element list =
        rewrite (fun index child -> change index child) children

    let map (change: Element -> Element) (children: Element list) : Element list =
        rewrite (fun _ child -> change child) children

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

    /// Counts the changes that make every measured text wrong, such as a new scale of the window.
    member val MeasureGeneration = 0 with get, set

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

/// What the runtime keeps between frames of a subtree built by `View.memo`: the finished form of
/// each stage, valid while the stage before it gives the same object.
[<Sealed>]
type MemoizedTree(store: ControlStateStore) =
    let mutable resolved: Element voption = ValueNone
    let mutable path = ""
    let mutable themeSource: Element voption = ValueNone
    let mutable theme: Theme voption = ValueNone
    let mutable themed = Element.Default
    let mutable layoutSource: Element voption = ValueNone
    let mutable layoutGeneration = 0
    let mutable layout: LayoutNode voption = ValueNone

    let same (known: 'T voption when 'T: not struct) (value: 'T) =
        known.IsSome && obj.ReferenceEquals(known.Value, value)

    static member TryOf(element: Element) =
        if element.Extra.IsEmpty then
            ValueNone
        else
            match element.Extra.TryFind ElementKeys.Memoized with
            | Some(:? MemoizedTree as memoized) -> ValueSome memoized
            | _ -> ValueNone

    member _.TryResolved(at: string) =
        if resolved.IsSome && path = at then resolved else ValueNone

    member _.KeepResolved(at: string, element: Element voption) =
        path <- at
        resolved <- element

    member _.Themed(current: Theme, element: Element, apply: Theme -> Element -> Element) =
        if not (same themeSource element && same theme current) then
            themed <- apply current element
            themeSource <- ValueSome element
            theme <- ValueSome current

        themed

    member _.Layout(element: Element, build: Element -> LayoutNode) =
        if not (same layoutSource element) || layoutGeneration <> store.MeasureGeneration then
            layout <- ValueSome(build element)
            layoutSource <- ValueSome element
            layoutGeneration <- store.MeasureGeneration

        layout.Value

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
        let mutable deferredCount = 0

        // `path` runs from the element up to the root.
        let suffixOf (path: int list) =
            path |> List.rev |> List.map string |> String.concat "."

        let rec assign path (element: Element) =
            let key =
                match element.Key with
                | Some _ -> element.Key
                | None when element.OnFocus.IsSome -> Some("focus." + suffixOf path)
                | None when needsIdentity element -> Some("node." + suffixOf path)
                | None -> None

            match element.Extra.TryFind ElementKeys.Deferred with
            | Some(:? DeferredBuilder as deferred) ->
                // The built element takes the deferred one's place and path; the state stays under
                // the deferred key, so it survives while the element stays in the tree.
                let suffix = suffixOf path
                let stateKey = element.Key |> Option.defaultValue ("state." + suffix)
                live.Add stateKey |> ignore
                deferredCount <- deferredCount + 1
                let built = deferred.Build store stateKey

                match MemoizedTree.TryOf built with
                | ValueNone -> assign path built
                | ValueSome memoized ->
                    let before = deferredCount

                    let result =
                        assign path (memoized.TryResolved suffix |> ValueOption.defaultValue built)

                    // Resolving replaces the deferred elements inside, which must build again next time.
                    memoized.KeepResolved(
                        suffix,
                        (if deferredCount = before then
                             ValueSome result
                         else
                             ValueNone)
                    )

                    result
            | _ ->

                match element.Extra.TryFind ElementKeys.StateBinder, key with
                | Some(:? StateBinder as binder), Some resolved ->
                    live.Add resolved |> ignore
                    binder.Bind store resolved
                | _ -> ()

                let children =
                    element.Children
                    |> ElementChildren.mapi (fun index child -> assign (index :: path) child)

                if key = element.Key && obj.ReferenceEquals(children, element.Children) then
                    element
                else
                    { element with
                        Key = key
                        Children = children }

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

/// The input and the result of the last `View.memo` under one key.
[<Sealed>]
type private MemoSlot<'T>(store: ControlStateStore) =
    let mutable built: struct ('T * Element) voption = ValueNone

    member _.Build(input: 'T, view: 'T -> Element) =
        match built with
        | ValueSome(struct (last, element)) when Unchecked.equals last input -> element
        | _ ->
            let element = view input

            let element =
                { element with
                    Extra = element.Extra.Add(ElementKeys.Memoized, box (MemoizedTree store)) }

            built <- ValueSome(struct (input, element))
            element

[<RequireQualifiedAccess>]
module Memo =
    let create (key: string) (input: 'T) (view: 'T -> Element) : Element =
        let deferred =
            { Build = fun store stateKey -> store.GetOrCreate(stateKey, fun () -> MemoSlot<'T> store).Build(input, view) }

        { Element.Default with
            Key = Some key
            Extra = Element.Default.Extra.Add(ElementKeys.Deferred, box deferred) }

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
