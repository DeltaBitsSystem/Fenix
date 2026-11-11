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

type StateBinder =
    { Bind: ControlStateStore -> string -> unit }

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
