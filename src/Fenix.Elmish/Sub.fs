namespace Fenix.Elmish

open System
open System.Collections.Generic
open System.Threading
open Fenix.Core

/// A subscription is identified by a path of strings. The runtime starts a
/// subscription the first time its id appears and disposes it when the id
/// disappears from the model's subscription list; an id that stays keeps
/// running untouched.
type SubId = string list

type Subscribe<'msg> = ('msg -> unit) -> IDisposable

type Sub<'msg> = (SubId * Subscribe<'msg>) list

module Sub =
    let none: Sub<'msg> = []

    let batch (subs: Sub<'msg> list) : Sub<'msg> = List.concat subs

    let map (prefix: string) (f: 'a -> 'msg) (sub: Sub<'a>) : Sub<'msg> =
        sub
        |> List.map (fun (id, subscribe) -> prefix :: id, (fun dispatch -> subscribe (f >> dispatch)))

    let create (id: string) (subscribe: Subscribe<'msg>) : Sub<'msg> = [ [ id ], subscribe ]

    /// Dispatches `msg ()` every `interval`. Dispatch is thread-safe in the
    /// Fenix runtime, so the timer thread never touches the model directly.
    let every (id: string) (interval: TimeSpan) (msg: unit -> 'msg) : Sub<'msg> =
        create id (fun dispatch -> new Timer((fun _ -> dispatch (msg ())), null, interval, interval) :> IDisposable)

    /// Starts an async loop and cancels it when the subscription stops.
    let ofAsync (id: string) (work: ('msg -> unit) -> CancellationToken -> Async<unit>) : Sub<'msg> =
        create id (fun dispatch ->
            let cancellation = new CancellationTokenSource()

            Async.Start(
                async {
                    try
                        do! work dispatch cancellation.Token
                    with
                    | :? OperationCanceledException -> ()
                    | error -> Logger.warn LogArea.Elmish (obj ()) (sprintf "Subscription %s failed: %O" id error)
                },
                cancellation.Token
            )

            { new IDisposable with
                member _.Dispose() =
                    cancellation.Cancel()
                    cancellation.Dispose() })

/// Diffs subscription lists by id and owns the running ones.
type SubscriptionManager<'msg>(dispatch: 'msg -> unit) =
    let running = Dictionary<SubId, IDisposable>(HashIdentity.Structural)

    let mutable updating = false
    let mutable pending: Sub<'msg> option = None

    let apply (subs: Sub<'msg>) =
        let wanted = Dictionary<SubId, Subscribe<'msg>>(HashIdentity.Structural)

        for id, subscribe in subs do
            if not (wanted.ContainsKey id) then
                wanted.[id] <- subscribe

        for id in running.Keys |> Seq.toArray do
            if not (wanted.ContainsKey id) then
                try
                    running.[id].Dispose()
                with error ->
                    Logger.warn LogArea.Elmish (obj ()) (sprintf "Stopping subscription %A failed: %O" id error)

                running.Remove id |> ignore

        for KeyValue(id, subscribe) in wanted do
            if not (running.ContainsKey id) then
                try
                    running.[id] <- subscribe dispatch
                with error ->
                    Logger.warn LogArea.Elmish (obj ()) (sprintf "Starting subscription %A failed: %O" id error)

    member _.Running = running.Keys |> Seq.toList

    /// Re-entrant calls (a subscription that dispatches while starting) are
    /// queued and applied after the current diff, newest list wins.
    member _.Update(subs: Sub<'msg>) =
        if updating then
            pending <- Some subs
        else
            updating <- true

            try
                apply subs

                while pending.IsSome do
                    let next = pending.Value
                    pending <- None
                    apply next
            finally
                updating <- false

    member this.Dispose() = this.Update []

    interface IDisposable with
        member this.Dispose() = this.Dispose()
