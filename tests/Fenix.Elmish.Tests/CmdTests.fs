module Fenix.Elmish.Tests.CmdTests

open System
open System.Threading
open System.Threading.Tasks
open Expecto
open Fenix.Elmish
open Fenix.Platform

type private RecordingDispatcher() =
    let gate = obj ()
    let posts = ResizeArray<unit -> unit>()
    let posted = new ManualResetEventSlim(false)

    member _.Count = lock gate (fun () -> posts.Count)

    member _.Posted = posted

    member _.Drain() =
        let actions =
            lock gate (fun () ->
                let values = List.ofSeq posts
                posts.Clear()
                values)

        for action in actions do
            action ()

    interface IDispatcher with
        member _.CheckAccess() = false

        member _.Post action =
            lock gate (fun () -> posts.Add action)
            posted.Set()

let tests =
    testList
        "Cmd"
        [ test "Cmd.none is empty" { Expect.isEmpty (Cmd.none: Cmd<int>) "Cmd.none should be empty list" }
          testList
              "Elmish compatibility"
              [ let run (cmd: Cmd<string>) =
                    let received = new Collections.Concurrent.BlockingCollection<string>()

                    for effect in cmd do
                        effect received.Add

                    let mutable value = null

                    if received.TryTake(&value, TimeSpan.FromSeconds 5.0) then
                        Some value
                    else
                        None

                test "ofEffect runs with dispatch" {
                    Expect.equal (run (Cmd.ofEffect (fun dispatch -> dispatch "hi"))) (Some "hi") "effect"
                }

                test "map transforms dispatched messages" {
                    Expect.equal (run (Cmd.ofMsg 2 |> Cmd.map (fun n -> string (n * 2)))) (Some "4") "mapped"
                }

                test "OfAsync.either dispatches success and failure" {
                    Expect.equal
                        (run (Cmd.OfAsync.either (fun x -> async { return x + 1 }) 1 string (fun e -> e.Message)))
                        (Some "2")
                        "success"

                    Expect.equal
                        (run (
                            Cmd.OfAsync.either (fun () -> async { return failwith "boom" }) () string (fun e ->
                                e.Message)
                        ))
                        (Some "boom")
                        "failure"
                }

                test "OfAsync.attempt dispatches only failures" {
                    Expect.equal
                        (run (Cmd.OfAsync.attempt (fun () -> async { failwith "bad" }) () (fun e -> e.Message)))
                        (Some "bad")
                        "failure"
                }

                test "OfTask.perform dispatches the result" {
                    Expect.equal (run (Cmd.OfTask.perform (fun x -> Task.FromResult(x * 3)) 3 string)) (Some "9") "task"
                } ]
          test "Cmd.ofMsg dispatches the message" {
              let mutable received = None
              let dispatch msg = received <- Some msg
              let cmd = Cmd.ofMsg 42
              List.iter (fun f -> f dispatch) cmd
              Expect.equal received (Some 42) "Should dispatch the message"
          }
          test "Cmd.batch concatenates in order" {
              let mutable received = []
              let dispatch msg = received <- received @ [ msg ]
              let cmd = Cmd.batch [ Cmd.ofMsg 1; Cmd.ofMsg 2; Cmd.ofMsg 3 ]
              List.iter (fun f -> f dispatch) cmd
              Expect.equal received [ 1; 2; 3 ] "Should preserve order"
          }
          test "Cmd.ofAsync posts the result through the dispatcher" {
              let dispatcher = RecordingDispatcher()
              let mutable received = []
              let cmd = Cmd.ofAsync dispatcher (async { return 7 })
              List.iter (fun run -> run (fun msg -> received <- msg :: received)) cmd
              Expect.isTrue (dispatcher.Posted.Wait 2000) "The async result is posted to the dispatcher"
              Expect.isEmpty received "Nothing dispatches before the posted action runs"
              dispatcher.Drain()
              Expect.equal received [ 7 ] "The posted action dispatches the result"
          }
          test "Cmd.ofTask posts the task result through the dispatcher" {
              let dispatcher = RecordingDispatcher()
              let mutable received = []
              let cmd = Cmd.ofTask dispatcher (fun () -> Task.FromResult 11)
              List.iter (fun run -> run (fun msg -> received <- msg :: received)) cmd
              Expect.isTrue (dispatcher.Posted.Wait 2000) "The task result is posted"
              dispatcher.Drain()
              Expect.equal received [ 11 ] "The task result dispatches"
          }
          test "Cmd.ofAsyncKeyed cancels previous work for the same key" {
              let dispatcher = RecordingDispatcher()
              use registry = new CancellationRegistry()
              use started = new ManualResetEventSlim(false)
              use cancelled = new ManualResetEventSlim(false)
              let mutable received = []

              let work =
                  Cmd.ofAsyncKeyed registry "fetch" dispatcher (fun token ->
                      async {
                          use _registration = token.Register(fun () -> cancelled.Set())
                          started.Set()
                          do! Async.AwaitTask(Task.Delay(Timeout.Infinite, token))
                          return 1
                      })

              List.iter (fun run -> run (fun msg -> received <- msg :: received)) work
              Expect.isTrue (started.Wait 2000) "The first request starts"

              let replacement =
                  Cmd.ofAsyncKeyed registry "fetch" dispatcher (fun _ -> async { return 2 })

              List.iter (fun run -> run (fun msg -> received <- msg :: received)) replacement
              Expect.isTrue (cancelled.Wait 2000) "The first request is cancelled"
              Expect.isTrue (dispatcher.Posted.Wait 2000) "The replacement result is posted"
              dispatcher.Drain()
              Expect.equal received [ 2 ] "Only the latest request dispatches its result"
          }
          test "Cmd.cancelKey suppresses the in-flight result" {
              let dispatcher = RecordingDispatcher()
              use registry = new CancellationRegistry()
              use started = new ManualResetEventSlim(false)
              use cancelled = new ManualResetEventSlim(false)
              let mutable received = []

              let work =
                  Cmd.ofAsyncKeyed registry "slow" dispatcher (fun token ->
                      async {
                          use _registration = token.Register(fun () -> cancelled.Set())
                          started.Set()
                          do! Async.AwaitTask(Task.Delay(Timeout.Infinite, token))
                          return 1
                      })

              List.iter (fun run -> run (fun msg -> received <- msg :: received)) work
              Expect.isTrue (started.Wait 2000) "The request starts"
              List.iter (fun run -> run (fun msg -> received <- msg :: received)) (Cmd.cancelKey registry "slow")
              Expect.isTrue (cancelled.Wait 2000) "Cancellation reaches the work"
              dispatcher.Drain()
              Expect.isEmpty received "A cancelled request does not dispatch"
          }
          test "Cmd.ofAsync failure does not dispatch or escape" {
              let dispatcher = RecordingDispatcher()

              let cmd =
                  Cmd.ofAsync
                      dispatcher
                      (async {
                          failwith "boom"
                          return 1
                      })

              List.iter (fun run -> run ignore) cmd
              Thread.Sleep 150
              Expect.equal dispatcher.Count 0 "A failed async command posts nothing"
          }
          test "CancellationRegistry.Dispose cancels in-flight work" {
              let dispatcher = RecordingDispatcher()
              use registry = new CancellationRegistry()
              use started = new ManualResetEventSlim(false)
              use cancelled = new ManualResetEventSlim(false)

              let work =
                  Cmd.ofAsyncKeyed registry "dispose" dispatcher (fun token ->
                      async {
                          use _registration = token.Register(fun () -> cancelled.Set())
                          started.Set()
                          do! Async.AwaitTask(Task.Delay(Timeout.Infinite, token))
                          return 1
                      })

              List.iter (fun run -> run ignore) work
              Expect.isTrue (started.Wait 2000) "The request starts"
              (registry :> IDisposable).Dispose()
              Expect.isTrue (cancelled.Wait 2000) "Dispose cancels the request"
          } ]
