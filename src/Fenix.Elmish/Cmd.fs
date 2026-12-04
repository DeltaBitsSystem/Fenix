namespace Fenix.Elmish

open System
open System.Collections.Generic
open System.Threading
open System.Threading.Tasks
open Fenix.Core
open Fenix.Platform

type Cmd<'msg> = (('msg -> unit) -> unit) list

type CancellationRegistry() =
    let gate = obj ()
    let sources = Dictionary<string, CancellationTokenSource>()

    member _.Start(key: string) : CancellationToken =
        lock gate (fun () ->
            match sources.TryGetValue key with
            | true, previous -> previous.Cancel()
            | _ -> ()

            let source = new CancellationTokenSource()
            sources.[key] <- source
            source.Token)

    member _.Cancel(key: string) =
        lock gate (fun () ->
            match sources.TryGetValue key with
            | true, source -> source.Cancel()
            | _ -> ())

    member _.CancelAll() =
        lock gate (fun () ->
            let snapshot = sources.Values |> Seq.toArray

            for source in snapshot do
                source.Cancel())

    member _.Complete(key: string, token: CancellationToken) =
        lock gate (fun () ->
            match sources.TryGetValue key with
            | true, source when source.Token = token ->
                sources.Remove key |> ignore
                source.Dispose()
            | _ -> ())

    interface IDisposable with
        member _.Dispose() =
            lock gate (fun () ->
                let snapshot = sources.Values |> Seq.toArray
                sources.Clear()

                for source in snapshot do
                    source.Cancel()
                    source.Dispose())

module Cmd =
    let none: Cmd<'msg> = []
    let ofMsg (msg: 'msg) : Cmd<'msg> = [ fun dispatch -> dispatch msg ]
    let batch (cmds: Cmd<'msg> list) : Cmd<'msg> = List.concat cmds

    let createCancellationRegistry () = new CancellationRegistry()

    let private logFailure (error: exn) =
        Logger.warn LogArea.Elmish (obj ()) (sprintf "Async command failed: %O" error)

    let ofAsync (dispatcher: IDispatcher) (work: Async<'msg>) : Cmd<'msg> =
        [ fun dispatch ->
              Async.Start(
                  async {
                      try
                          let! msg = work
                          dispatcher.Post(fun () -> dispatch msg)
                      with
                      | :? OperationCanceledException -> ()
                      | error -> logFailure error
                  }
              ) ]

    /// Runs `work` in the background and dispatches its result. The Fenix
    /// runtime marshals dispatch to the UI thread, so no dispatcher is needed.
    let perform (work: Async<'a>) (ofOk: 'a -> 'msg) (ofError: exn -> 'msg) : Cmd<'msg> =
        [ fun dispatch ->
              Async.Start(
                  async {
                      let! result = Async.Catch work

                      match result with
                      | Choice1Of2 value -> dispatch (ofOk value)
                      | Choice2Of2(:? OperationCanceledException) -> ()
                      | Choice2Of2 error -> dispatch (ofError error)
                  }
              ) ]

    let performTask (work: unit -> Task<'a>) (ofOk: 'a -> 'msg) (ofError: exn -> 'msg) : Cmd<'msg> =
        perform (async { return! work () |> Async.AwaitTask }) ofOk ofError

    let ofTask (dispatcher: IDispatcher) (work: unit -> Task<'msg>) : Cmd<'msg> =
        ofAsync
            dispatcher
            (async {
                let! msg = work () |> Async.AwaitTask
                return msg
            })

    let ofAsyncKeyed
        (registry: CancellationRegistry)
        (key: string)
        (dispatcher: IDispatcher)
        (work: CancellationToken -> Async<'msg>)
        : Cmd<'msg> =
        [ fun dispatch ->
              let token = registry.Start key

              Async.Start(
                  async {
                      try
                          try
                              let! msg = work token

                              if not token.IsCancellationRequested then
                                  dispatcher.Post(fun () ->
                                      if not token.IsCancellationRequested then
                                          dispatch msg)
                          with
                          | :? OperationCanceledException -> ()
                          | error -> logFailure error
                      finally
                          registry.Complete(key, token)
                  },
                  token
              ) ]

    let ofTaskKeyed
        (registry: CancellationRegistry)
        (key: string)
        (dispatcher: IDispatcher)
        (work: CancellationToken -> Task<'msg>)
        : Cmd<'msg> =
        ofAsyncKeyed registry key dispatcher (fun token -> work token |> Async.AwaitTask)

    let cancelKey (registry: CancellationRegistry) (key: string) : Cmd<'msg> = [ fun _ -> registry.Cancel key ]

    let cancelAll (registry: CancellationRegistry) : Cmd<'msg> = [ fun _ -> registry.CancelAll() ]

    /// Runs `effect` with the dispatch function (Elmish `Cmd.ofEffect`).
    let ofEffect (effect: ('msg -> unit) -> unit) : Cmd<'msg> = [ effect ]

    let map (f: 'a -> 'msg) (cmd: Cmd<'a>) : Cmd<'msg> =
        cmd |> List.map (fun effect -> fun dispatch -> effect (f >> dispatch))

    /// Elmish-compatible async commands, so update functions written for
    /// Elmish/Fable/FuncUI port unchanged. Dispatch is marshalled to the UI
    /// thread by the Fenix runtime.
    module OfAsync =
        let either (task: 'a -> Async<'b>) (arg: 'a) (ofSuccess: 'b -> 'msg) (ofError: exn -> 'msg) : Cmd<'msg> =
            perform (async { return! task arg }) ofSuccess ofError

        /// Dispatches on success; failures are logged.
        let perform (task: 'a -> Async<'b>) (arg: 'a) (ofSuccess: 'b -> 'msg) : Cmd<'msg> =
            [ fun dispatch ->
                  Async.Start(
                      async {
                          match! Async.Catch(task arg) with
                          | Choice1Of2 value -> dispatch (ofSuccess value)
                          | Choice2Of2(:? OperationCanceledException) -> ()
                          | Choice2Of2 error -> logFailure error
                      }
                  ) ]

        /// Dispatches only on failure.
        let attempt (task: 'a -> Async<unit>) (arg: 'a) (ofError: exn -> 'msg) : Cmd<'msg> =
            [ fun dispatch ->
                  Async.Start(
                      async {
                          match! Async.Catch(task arg) with
                          | Choice2Of2(:? OperationCanceledException)
                          | Choice1Of2 _ -> ()
                          | Choice2Of2 error -> dispatch (ofError error)
                      }
                  ) ]

    module OfTask =
        let private wrap (task: 'a -> Task<'b>) (arg: 'a) =
            async { return! task arg |> Async.AwaitTask }

        let either (task: 'a -> Task<'b>) (arg: 'a) (ofSuccess: 'b -> 'msg) (ofError: exn -> 'msg) : Cmd<'msg> =
            OfAsync.either (wrap task) arg ofSuccess ofError

        let perform (task: 'a -> Task<'b>) (arg: 'a) (ofSuccess: 'b -> 'msg) : Cmd<'msg> =
            OfAsync.perform (wrap task) arg ofSuccess

        let attempt (task: 'a -> Task<unit>) (arg: 'a) (ofError: exn -> 'msg) : Cmd<'msg> =
            OfAsync.attempt (wrap task) arg ofError
